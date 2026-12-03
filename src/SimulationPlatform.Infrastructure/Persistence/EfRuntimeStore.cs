using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Abstractions;
using SimulationPlatform.Domain.Definitions;
using SimulationPlatform.Domain.Runtime;
using SimulationPlatform.Application.Classrooms;

namespace SimulationPlatform.Infrastructure.Persistence;

public sealed class EfRuntimeStore(PlatformDbContext db) : IRuntimeStore, IScenarioCatalog, IRoundExecutionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public async ValueTask<SimulationSession?> FindSessionAsync(Guid id, CancellationToken ct)
    {
        var row = await db.Sessions.SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? null : SimulationSession.Restore(row.Id, row.ScenarioVersionId, row.ModelIdentifier,
            row.ModelVersion, row.Seed, row.Phase, row.RoundNumber, row.Version);
    }

    public async ValueTask<ScenarioVersion?> FindAsync(Guid id, CancellationToken ct)
    {
        var row = await db.ScenarioVersions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return null;
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(row.ManifestJson, JsonOptions)
            ?? throw new JsonException("Published scenario manifest is invalid.");
        var transitions = manifest.AllowedTransitions.ToDictionary(x => x.Key, x => (IReadOnlySet<string>)x.Value);
        var actions = manifest.Actions.ToDictionary(x => x.Code,
            x => new ActionDefinition(Guid.Empty, x.Code, x.RequiredCapability, x.AvailablePhases));
        return new ScenarioVersion(row.Id, row.Name, row.Version, row.ModelIdentifier, row.ModelVersion,
            manifest.Phases, transitions, actions);
    }

    public async ValueTask<ScenarioVersion?> FindForSessionAsync(Guid sessionId, CancellationToken ct)
    {
        var frozen = await db.SessionManifests.AsNoTracking().Where(x => x.SessionId == sessionId)
            .Select(x => new { x.ManifestJson }).SingleOrDefaultAsync(ct);
        var session = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sessionId, ct);
        if (frozen is null || session is null) return null;
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(frozen.ManifestJson, JsonOptions)
            ?? throw new JsonException("Frozen session manifest is invalid.");
        var transitions = manifest.AllowedTransitions.ToDictionary(x => x.Key, x => (IReadOnlySet<string>)x.Value);
        var actions = manifest.Actions.ToDictionary(x => x.Code,
            x => new ActionDefinition(Guid.Empty, x.Code, x.RequiredCapability, x.AvailablePhases));
        return new ScenarioVersion(session.ScenarioVersionId, "Frozen session scenario", 0, session.ModelIdentifier,
            session.ModelVersion, manifest.Phases, transitions, actions);
    }

    public async ValueTask<RoleAssignment?> FindAssignmentAsync(Guid sessionId, Guid userId, Guid assignmentId, CancellationToken ct)
    {
        var row = await db.RoleAssignments.AsNoTracking().SingleOrDefaultAsync(x => x.SessionId == sessionId && x.UserId == userId && x.Id == assignmentId && x.RevokedAt == null, ct);
        return row is null ? null : new(row.Id, row.SessionId, row.TeamId, row.UserId, row.RoleDefinitionId,
            JsonSerializer.Deserialize<HashSet<string>>(row.CapabilitiesJson) ?? [], row.AssignedAt, row.RevokedAt);
    }

    public async ValueTask<ActionSubmission?> FindSubmissionByIdempotencyKeyAsync(Guid userId, string key, CancellationToken ct)
    {
        var row = await db.ActionSubmissions.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId && x.IdempotencyKey == key, ct);
        return row is null ? null : new(row.Id, row.SessionId, row.RoundNumber, row.TeamId, row.UserId,
            row.RoleAssignmentId, row.ActionCode, JsonDocument.Parse(row.PayloadJson).RootElement.Clone(), row.IdempotencyKey, row.SubmittedAt, row.SubmittedPhase);
    }

    public async ValueTask<SimulationSnapshot?> FindLatestSnapshotAsync(Guid sessionId, Guid teamId, CancellationToken ct)
    {
        var row = await db.Snapshots.AsNoTracking().Where(x => x.SessionId == sessionId && x.TeamId == teamId)
            .OrderByDescending(x => x.RoundNumber).FirstOrDefaultAsync(ct);
        return row is null ? null : new(row.SessionId, row.TeamId, row.RoundNumber, row.ModelIdentifier,
            row.ModelVersion, JsonDocument.Parse(row.StateJson).RootElement.Clone(), row.CreatedAt);
    }

    public ValueTask AddSubmissionAsync(ActionSubmission x, CancellationToken ct)
    {
        db.ActionSubmissions.Add(new ActionSubmissionRow { Id = x.Id, SessionId = x.SessionId, RoundNumber = x.RoundNumber,
            TeamId = x.TeamId, UserId = x.UserId, RoleAssignmentId = x.RoleAssignmentId, ActionCode = x.ActionCode,
            PayloadJson = x.Payload.GetRawText(), IdempotencyKey = x.IdempotencyKey, SubmittedAt = x.SubmittedAt,
            SubmittedPhase = x.SubmittedPhase ?? "Unknown" });
        db.Outbox.Add(new OutboxMessage { Id = Guid.NewGuid(), Type = "ActionSubmissionStatusChanged", AggregateId = x.SessionId,
            PayloadJson = JsonSerializer.Serialize(new { x.Id, x.SessionId, x.TeamId, x.RoundNumber }), OccurredAt = x.SubmittedAt, NextAttemptAt = x.SubmittedAt });
        return ValueTask.CompletedTask;
    }

    public ValueTask<int> CountSubmissionsAsync(Guid sessionId, int round, Guid assignmentId, string actionCode, CancellationToken ct) =>
        new(db.ActionSubmissions.CountAsync(x => x.SessionId == sessionId && x.RoundNumber == round &&
            x.RoleAssignmentId == assignmentId && x.ActionCode == actionCode, ct));

    public async ValueTask SaveSessionAsync(SimulationSession session, CancellationToken ct)
    {
        var row = await db.Sessions.SingleAsync(x => x.Id == session.Id, ct);
        row.Phase = session.Phase; row.RoundNumber = session.RoundNumber; row.Version = session.Version;
        var candidateIds = session.Events.Select(x => x.Id).ToArray();
        var existingIds = await db.Events.Where(x => candidateIds.Contains(x.Id)).Select(x => x.Id).ToHashSetAsync(ct);
        foreach (var item in session.Events.Where(x => !existingIds.Contains(x.Id)))
            db.Events.Add(new EventRow { Id = item.Id, SessionId = item.SessionId, RoundNumber = item.RoundNumber,
                ActorId = item.ActorId, Type = item.Type, DataJson = item.Data.GetRawText(), OccurredAt = item.OccurredAt });
    }

    public async ValueTask<bool> TryClaimAsync(Guid executionId, Guid sessionId, Guid teamId, int round, DateTimeOffset at, CancellationToken ct)
    {
        if (await db.Executions.AnyAsync(x => x.SessionId == sessionId && x.TeamId == teamId && x.RoundNumber == round, ct)) return false;
        db.Executions.Add(new ExecutionRow { Id = executionId, SessionId = sessionId, TeamId = teamId, RoundNumber = round, Status = "Running", StartedAt = at });
        return true;
    }

    public async ValueTask<IReadOnlyList<ActionSubmission>> GetRoundActionsAsync(Guid sessionId, Guid teamId, int round, CancellationToken ct)
    {
        var rows = await db.ActionSubmissions.AsNoTracking().Where(x => x.SessionId == sessionId && x.TeamId == teamId && x.RoundNumber == round).ToListAsync(ct);
        return rows.Select(x => new ActionSubmission(x.Id, x.SessionId, x.RoundNumber, x.TeamId, x.UserId, x.RoleAssignmentId,
            x.ActionCode, JsonDocument.Parse(x.PayloadJson).RootElement.Clone(), x.IdempotencyKey, x.SubmittedAt, x.SubmittedPhase)).ToArray();
    }

    public ValueTask AddSnapshotAsync(SimulationSnapshot x, CancellationToken ct)
    {
        db.Snapshots.Add(new SnapshotRow { Id = Guid.NewGuid(), SessionId = x.SessionId, TeamId = x.TeamId,
            RoundNumber = x.RoundNumber, ModelIdentifier = x.ModelIdentifier, ModelVersion = x.ModelVersion,
            StateJson = x.State.GetRawText(), CreatedAt = x.CreatedAt });
        db.Outbox.Add(new OutboxMessage { Id = Guid.NewGuid(), Type = "ResultsAvailable", AggregateId = x.SessionId,
            PayloadJson = JsonSerializer.Serialize(new { x.SessionId, x.TeamId, x.RoundNumber }), OccurredAt = x.CreatedAt, NextAttemptAt = x.CreatedAt });
        return ValueTask.CompletedTask;
    }

    public async ValueTask CompleteExecutionAsync(Guid executionId, DateTimeOffset at, CancellationToken ct)
    {
        var row = db.Executions.Local.SingleOrDefault(x => x.Id == executionId && x.Status == "Running")
            ?? await db.Executions.SingleAsync(x => x.Id == executionId && x.Status == "Running", ct);
        row.Status = "Completed"; row.CompletedAt = at;
    }

    public async ValueTask<bool> AreAllTeamsCompleteAsync(Guid sessionId, int round, CancellationToken ct)
    {
        var teams = await db.Teams.CountAsync(x => x.SessionId == sessionId, ct);
        var persisted = await db.Executions.CountAsync(x => x.SessionId == sessionId && x.RoundNumber == round && x.Status == "Completed", ct);
        var pending = db.Executions.Local.Count(x => x.SessionId == sessionId && x.RoundNumber == round &&
            x.Status == "Completed" && db.Entry(x).State == EntityState.Added);
        return teams > 0 && persisted + pending == teams;
    }
}
