using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Runtime;
using SimulationPlatform.Simulations.Core.Contracts;

namespace SimulationPlatform.Infrastructure.Persistence;

public sealed class EfGameplaySessionReader(PlatformDbContext db, SessionReadAccess access, ISimulationModelRegistry models,
    IEnumerable<IScenarioGameplayPolicy> policies, IDecisionSlotService slots) : IGameplaySessionReader
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public async ValueTask<GameplaySessionContext> ReadAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var scope = await access.RequireAsync(userId, false, sessionId, ct);
        if (scope.TeamId is not Guid team) throw new DomainException("team.required", "An assigned team is required.");
        var session = scope.Session;
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>((await db.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == sessionId, ct)).ManifestJson, JsonOptions)!;
        var assignments = await db.RoleAssignments.AsNoTracking().Where(x => x.SessionId == sessionId && x.UserId == userId && x.TeamId == team && x.RevokedAt == null).ToListAsync(ct);
        var roles = assignments.Select(x => new RecoveryRoleAssignment(x.Id, team, x.RoleCode,
            JsonSerializer.Deserialize<HashSet<string>>(x.CapabilitiesJson, JsonOptions)!)).ToArray();
        var capabilities = roles.SelectMany(x => x.Capabilities).ToHashSet();
        var snapshot = await ReleasedSnapshotSelector.ReadAsync(db, session, team, manifest, false, ct);
        var model = models.Resolve(session.ModelIdentifier, session.ModelVersion);
        var state = snapshot is null ? await model.InitializeAsync(new(manifest.ModelConfiguration, session.Seed), ct)
            : JsonSerializer.Deserialize<JsonElement>(snapshot.StateJson);
        var visible = await model.GenerateVisibleStateAsync(new(state, capabilities), ct);
        var policy = ScenarioGameplayPolicies.Resolve(manifest, policies);
        if (policy is not null) visible = policy.FilterVisibleState(visible);
        var rows = await db.ActionSubmissions.AsNoTracking().Where(x => x.SessionId == sessionId && x.TeamId == team && x.UserId == userId && x.RoundNumber == session.RoundNumber)
            .OrderBy(x => x.SubmittedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var own = rows.Select(x => new ActionSubmission(x.Id, sessionId, x.RoundNumber, team, userId, x.RoleAssignmentId, x.ActionCode,
            JsonSerializer.Deserialize<JsonElement>(x.PayloadJson), x.IdempotencyKey, x.SubmittedAt, x.SubmittedPhase)).ToArray();
        var executed = await db.Executions.AsNoTracking().AnyAsync(x => x.SessionId == sessionId && x.TeamId == team && x.RoundNumber == session.RoundNumber && x.Status == "Completed", ct);
        return new(sessionId, session.ScenarioVersionId, session.Status, session.Phase, session.RoundNumber, userId, team, manifest,
            roles, own, visible, snapshot is { RoundNumber: > 0 } ? snapshot.RoundNumber : null, executed, session.Version,
            policy?.UsesConfirmationSlots == true ? await slots.OwnSlotsAsync(userId, sessionId, team, session.RoundNumber, ct) : null);
    }
}
