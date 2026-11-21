using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Application.World;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Simulations.Core.Contracts;
using SimulationPlatform.Simulations.Core.World;

namespace SimulationPlatform.Infrastructure.Persistence;

public sealed class EfWorldBootstrapReader(PlatformDbContext db, SessionReadAccess access,
    ISimulationModelRegistry models, IWorldProjectorRegistry projectors, ILogger<EfWorldBootstrapReader> logger,
    IEnumerable<IScenarioGameplayPolicy>? gameplayPolicies = null) : IWorldBootstrapReader
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async ValueTask<WorldBootstrap> ReadAsync(Guid actorUserId, bool instructor, Guid sessionId,
        Guid? teamId, CancellationToken ct)
    {
        // Access, phase, binding and source must come from one consistent read. No writes/SaveChanges.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var scope = await access.RequireAsync(actorUserId, instructor, sessionId, ct);
        if (!instructor && teamId.HasValue) throw SessionReadAccess.NotFound();
        var frozen = await db.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == sessionId, ct);
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(frozen.ManifestJson, JsonOptions)
            ?? throw new DomainException("manifest.invalid", "Frozen session manifest is invalid.");
        if (manifest.World is null) return new(1, "not-bound", null);
        var selectedTeam = instructor ? teamId : scope.TeamId;
        if (selectedTeam is null) return new(1, "team-required", null);
        if (!await db.Teams.AnyAsync(x => x.SessionId == sessionId && x.Id == selectedTeam, ct))
            throw SessionReadAccess.NotFound();
        var projector = projectors.Resolve(scope.Session.ModelIdentifier, scope.Session.ModelVersion, manifest.World);
        if (projector is null) return new(1, "projector-unavailable", null);
        // Shared release evidence keeps current results through Reflection without early disclosure.
        var session = scope.Session;
        var source = await ReleasedSnapshotSelector.ReadAsync(db, session, selectedTeam.Value, manifest, false, ct);
        var model = models.Resolve(session.ModelIdentifier, session.ModelVersion);
        var state = source is null ? await model.InitializeAsync(new(manifest.ModelConfiguration, session.Seed), ct)
            : JsonSerializer.Deserialize<JsonElement>(source.StateJson);
        var visible = await model.GenerateVisibleStateAsync(new(state, new HashSet<string>()), ct);
        if (ScenarioGameplayPolicies.Resolve(manifest, gameplayPolicies) is { } policy)
        {
            visible = policy.FilterVisibleState(visible);
            var view = System.Text.Json.Nodes.JsonNode.Parse(visible.GetRawText())!.AsObject();
            view["decisionPeriod"] = session.RoundNumber;
            view["periodStatus"] = session.Status == "Paused" ? "paused" : session.Phase;
            view["resultPeriod"] = source is { RoundNumber: > 0 } ? source.RoundNumber : null;
            visible = JsonSerializer.SerializeToElement(view);
        }
        var stampBytes = JsonSerializer.SerializeToUtf8Bytes(new { sessionId, teamId = selectedTeam,
            manifestHash = Convert.ToHexStringLower(frozen.ManifestHash), snapshotId = source?.Id,
            session.RoundNumber, session.Phase, session.Status, binding = manifest.World });
        var stamp = Convert.ToHexStringLower(SHA256.HashData(stampBytes));
        try
        {
            ct.ThrowIfCancellationRequested();
            var projection = projector.Project(new(manifest.World, visible));
            return new(1, "ready", WorldSnapshotFactory.Create(sessionId, selectedTeam.Value, stamp, manifest.World, projection));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Isolate optional presentation failures. Do not log private model values or exception payloads.
            logger.LogWarning("World projector {Projector} failed for session {SessionId}: {ErrorType}",
                manifest.World.ProjectorId, sessionId, error.GetType().Name);
            return new(1, "projection-unavailable", null);
        }
    }
}
