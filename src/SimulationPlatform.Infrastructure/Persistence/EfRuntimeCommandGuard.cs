using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Abstractions;
using SimulationPlatform.Application.Actions;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Application.Runtime;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Infrastructure.Persistence;

public sealed class EfRuntimeCommandGuard(PlatformDbContext db, SessionReadAccess access,
    IEnumerable<IScenarioGameplayPolicy> policies, IDecisionSlotService slots) : IRuntimeCommandGuard
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private async Task<ScenarioManifest> Manifest(Guid session, CancellationToken ct) =>
        JsonSerializer.Deserialize<ScenarioManifest>((await db.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == session, ct)).ManifestJson, JsonOptions)!;

    public async ValueTask SubmissionAsync(SubmitActionCommand command, ActionSubmission? replay, CancellationToken ct)
    {
        var scope = await access.RequireAsync(command.UserId, false, command.SessionId, ct);
        if (scope.TeamId != command.TeamId) throw SessionReadAccess.NotFound();
        var manifest = await Manifest(command.SessionId, ct);
        var policy = ScenarioGameplayPolicies.Resolve(manifest, policies);
        if (policy is not null && (command.ExpectedRound is null || command.ExpectedPhase is null))
            throw new DomainException("decision.context_required", "Expected round and phase are required for this scenario.");
        if (policy?.UsesConfirmationSlots == true && replay is not null)
            await slots.ValidateSubmissionAsync(command, replay, manifest, ct);
        if (replay is not null) return; // Handler checks replay's original period/phase as part of key equivalence.
        if (command.ExpectedRound is int round && round != (replay?.RoundNumber ?? scope.Session.RoundNumber) ||
            command.ExpectedPhase is string phase && phase != (replay?.SubmittedPhase ?? scope.Session.Phase))
            throw new DomainException("decision.stale", "The decision period changed. Recover state before submitting.");
        if (scope.Session.Status != "Running") throw new DomainException("session.not_running", "The session is not running.");
        if (policy is not null)
        {
            policy.ValidateManifest(manifest);
            if (policy.UsesConfirmationSlots) await slots.ValidateSubmissionAsync(command, null, manifest, ct);
            var count = await db.ActionSubmissions.CountAsync(x => x.SessionId == command.SessionId && x.TeamId == command.TeamId &&
                x.RoundNumber == scope.Session.RoundNumber && x.ActionCode == command.ActionCode, ct);
            policy.ValidateSubmission(manifest, command.ActionCode, command.Payload, count);
        }
    }
    public async ValueTask ExecutionAsync(ExecuteRoundCommand command, CancellationToken ct)
    {
        var scope = await access.RequireAsync(command.ActorUserId, true, command.SessionId, ct);
        if (scope.Session.Status != "Running") throw new DomainException("session.not_running", "The session is not running.");
        if (!await db.Teams.AnyAsync(x => x.Id == command.TeamId && x.SessionId == command.SessionId, ct)) throw SessionReadAccess.NotFound();
    }
    public async ValueTask<IReadOnlyList<ActionSubmission>> InputsAsync(Guid sessionId, Guid teamId, int period, IReadOnlyList<ActionSubmission> inputs, CancellationToken ct)
    {
        var manifest = await Manifest(sessionId, ct);
        var policy = ScenarioGameplayPolicies.Resolve(manifest, policies);
        if (policy?.UsesConfirmationSlots == true) inputs = await slots.EffectiveInputsAsync(sessionId, teamId, period, inputs, ct);
        policy?.ValidateManifest(manifest);
        policy?.ValidateExecution(manifest, inputs);
        if (policy is not null)
            foreach (var input in inputs)
                if (!await db.Participants.AnyAsync(x => x.SessionId == sessionId && x.UserId == input.UserId && x.TeamId == input.TeamId && x.Status == "Active", ct) ||
                    !await db.RoleAssignments.AnyAsync(x => x.Id == input.RoleAssignmentId && x.SessionId == sessionId && x.UserId == input.UserId && x.TeamId == input.TeamId && x.RevokedAt == null, ct))
                    throw new DomainException("market.participant_changed", "A quoted participant or role is no longer active. Instructor review is required.");
        return inputs;
    }
    public async ValueTask ConfirmationAsync(ActionSubmission submission, long? generation, CancellationToken ct)
    {
        if (ScenarioGameplayPolicies.Resolve(await Manifest(submission.SessionId, ct), policies)?.UsesConfirmationSlots == true)
            await slots.ConfirmAsync(submission, generation, ct);
    }
    public async ValueTask<IReadOnlyDictionary<string, decimal>> MetricsAsync(Guid sessionId, IReadOnlyDictionary<string, decimal> metrics, CancellationToken ct) =>
        ScenarioGameplayPolicies.Resolve(await Manifest(sessionId, ct), policies)?.FilterMetrics(metrics) ?? metrics;
}
