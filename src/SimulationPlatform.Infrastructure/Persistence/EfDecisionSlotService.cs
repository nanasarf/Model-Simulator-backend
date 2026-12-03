using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Abstractions;
using SimulationPlatform.Application.Actions;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Infrastructure.Persistence;

public sealed class EfDecisionSlotService(PlatformDbContext db, SessionReadAccess access, ITransactionRunner transactions,
    IClock clock, IEnumerable<IScenarioGameplayPolicy> policies) : IDecisionSlotService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private async Task<ScenarioManifest> Manifest(Guid session, CancellationToken ct) =>
        JsonSerializer.Deserialize<ScenarioManifest>((await db.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == session, ct)).ManifestJson, JsonOptions)!;
    public async ValueTask<bool> EnabledAsync(Guid session, CancellationToken ct) =>
        ScenarioGameplayPolicies.Resolve(await Manifest(session, ct), policies)?.UsesConfirmationSlots == true;
    private async Task<DecisionSlotRow> Slot(Guid session, Guid team, int period, string action, CancellationToken ct) =>
        await db.DecisionSlots.SingleOrDefaultAsync(x => x.SessionId == session && x.TeamId == team && x.Period == period && x.ActionCode == action, ct)
        ?? throw new DomainException("decision.slot_not_found", "The designated decision slot was not found.");
    private async Task<bool> DesignationValid(DecisionSlotRow slot, CancellationToken ct) =>
        await db.Participants.AnyAsync(x => x.SessionId == slot.SessionId && x.TeamId == slot.TeamId && x.UserId == slot.DesignatedUserId && x.Status == "Active", ct) &&
        await db.RoleAssignments.AnyAsync(x => x.Id == slot.AssignmentId && x.SessionId == slot.SessionId && x.TeamId == slot.TeamId &&
            x.UserId == slot.DesignatedUserId && x.RoleCode == slot.RoleCode && x.RevokedAt == null, ct);

    public async ValueTask InitializeAsync(Guid session, Guid team, int period, ScenarioManifest manifest, CancellationToken ct)
    {
        var owners = new HashSet<Guid>();
        foreach (var action in manifest.Actions)
        {
            var role = manifest.Roles.Single(x => x.Capabilities.Contains(action.RequiredCapability));
            var candidates = await db.RoleAssignments.Where(x => x.SessionId == session && x.TeamId == team && x.RoleCode == role.Code && x.RevokedAt == null).ToListAsync(ct);
            if (candidates.Count != 1 || !owners.Add(candidates[0].UserId))
                throw new DomainException("decision.designation_invalid", "Each decision side needs exactly one different designated participant.");
            var owner = candidates[0];
            db.DecisionSlots.Add(new() { SessionId = session, TeamId = team, Period = period, ActionCode = action.Code,
                RoleCode = role.Code, DesignatedUserId = owner.UserId, AssignmentId = owner.Id });
        }
    }

    public async ValueTask ValidateSubmissionAsync(SubmitActionCommand command, ActionSubmission? replay, ScenarioManifest manifest, CancellationToken ct)
    {
        if (replay is not null && (replay.SessionId != command.SessionId || replay.TeamId != command.TeamId || replay.RoleAssignmentId != command.RoleAssignmentId ||
            replay.ActionCode != command.ActionCode || replay.RoundNumber != command.ExpectedRound || replay.SubmittedPhase != command.ExpectedPhase || !JsonElement.DeepEquals(replay.Payload, command.Payload)))
            throw new DomainException("idempotency.conflict", "The key identifies a different confirmation request.");
        var period = command.ExpectedRound ?? throw new DomainException("decision.context_required", "Expected period is required.");
        var slot = await Slot(command.SessionId, command.TeamId, period, command.ActionCode, ct);
        // Do not disclose slot conflicts to a caller lacking the designated side.
        if (slot.DesignatedUserId != command.UserId || slot.AssignmentId != command.RoleAssignmentId)
            throw new DomainException("capability.denied", "This account/assignment is not the designated side.");
        if (replay is not null && slot.ConfirmationId != replay.Id)
            throw new DomainException("decision.confirmation_superseded", "This acknowledgment is historical and no longer eligible for execution. Recover the current slot.");
        if (command.ExpectedSlotGeneration is null)
            throw new DomainException("decision.slot_context_required", "Expected slot generation is required.");
        if (command.ExpectedSlotGeneration != slot.Generation)
            throw new DomainException("decision.slot_stale", "The instructor reopened this slot. Recover its generation before confirming.");
        if (replay is not null) return;
        if (!await DesignationValid(slot, ct)) throw new DomainException("assignment.not_found", "The designated assignment is no longer active.");
        var action = manifest.Actions.Single(x => x.Code == command.ActionCode);
        var assignment = await db.RoleAssignments.AsNoTracking().SingleAsync(x => x.Id == command.RoleAssignmentId, ct);
        if (!JsonSerializer.Deserialize<HashSet<string>>(assignment.CapabilitiesJson)!.Contains(action.RequiredCapability))
            throw new DomainException("capability.denied", "The assigned side lacks the action capability.");
        if (!action.AvailablePhases.Contains(command.ExpectedPhase!)) throw new DomainException("action.phase_denied", "The decision phase is closed.");
        if (slot.ConfirmationId is not null) throw new DomainException("market.quotation_already_confirmed", "The side already has a confirmed quotation. Only an instructor may reopen it.");
    }

    public async ValueTask ConfirmAsync(ActionSubmission submission, long? generation, CancellationToken ct)
    {
        var slot = await Slot(submission.SessionId, submission.TeamId, submission.RoundNumber, submission.ActionCode, ct);
        if (slot.Generation != generation) throw new DomainException("decision.slot_stale", "The slot generation changed.");
        if (slot.ConfirmationId is not null) throw new DomainException("market.quotation_already_confirmed", "The side is already confirmed.");
        slot.ConfirmationId = submission.Id; slot.Version++;
        Event(slot, submission.UserId, "DecisionSlotConfirmed", new { submissionId = submission.Id, slot.Generation });
        Invalidate(slot.SessionId);
    }

    public async ValueTask<IReadOnlyList<ActionSubmission>> EffectiveInputsAsync(Guid session, Guid team, int period, IReadOnlyList<ActionSubmission> inputs, CancellationToken ct)
    {
        var slots = await db.DecisionSlots.Where(x => x.SessionId == session && x.TeamId == team && x.Period == period).ToListAsync(ct);
        if (slots.Count != 2 || slots.Any(x => x.ConfirmationId is null))
            throw new DomainException(slots.Any(x => x.Generation > 0 && x.ConfirmationId is null) ? "decision.correction_pending" : "market.quotes_required",
                "Both designated sides need current confirmations before closure/execution.");
        foreach (var slot in slots)
            if (!await DesignationValid(slot, ct)) throw new DomainException("market.participant_changed", "A designated participant or assignment changed.");
        var selected = inputs.Where(x => slots.Any(s => s.ConfirmationId == x.Id && s.AssignmentId == x.RoleAssignmentId && s.DesignatedUserId == x.UserId && s.ActionCode == x.ActionCode)).ToArray();
        if (selected.Length != 2) throw new DomainException("decision.confirmation_invalid", "A current confirmation is missing from the execution inputs.");
        return selected;
    }

    public async ValueTask<IReadOnlyList<DecisionSlotView>> OwnSlotsAsync(Guid user, Guid session, Guid team, int period, CancellationToken ct)
    {
        var scope = await access.RequireAsync(user, false, session, ct);
        if (scope.TeamId != team) throw SessionReadAccess.NotFound();
        var rows = await db.DecisionSlots.AsNoTracking().Where(x => x.SessionId == session && x.TeamId == team && x.Period == period && x.DesignatedUserId == user).ToListAsync(ct);
        var views = new List<DecisionSlotView>();
        foreach (var row in rows) views.Add(await View(row, scope.Session, ct));
        return views;
    }
    private async Task<DecisionSlotView> View(DecisionSlotRow row, SessionRow session, CancellationToken ct)
    {
        var corrections = await db.DecisionSlotCorrections.AsNoTracking().Where(x => x.SessionId == row.SessionId && x.TeamId == row.TeamId && x.Period == row.Period && x.ActionCode == row.ActionCode)
            .OrderBy(x => x.Generation).ToListAsync(ct);
        return new(row.TeamId, row.Period, row.ActionCode, row.RoleCode, row.DesignatedUserId, row.Generation,
            row.ConfirmationId is not null ? "confirmed" : row.Generation > 0 ? "reopened" : "open", row.ConfirmationId,
            row.Generation > 0 && row.ConfirmationId is null, row.Generation > 0,
            session.Status == "Running" && session.Phase == "Decision" && session.RoundNumber == row.Period && row.ConfirmationId is null && await DesignationValid(row, ct),
            corrections.Select(Receipt).ToArray());
    }

    public ValueTask<DecisionSlotCorrection> ReopenAsync(Guid instructor, Guid sessionId, ReopenDecisionSlotRequest request, string key, CancellationToken ct) =>
        transactions.ExecuteForSessionAsync(sessionId, async token =>
        {
            var scope = await access.RequireAsync(instructor, true, sessionId, token);
            if (string.IsNullOrWhiteSpace(key) || key.Length > 200) throw new DomainException("idempotency.required", "A bounded idempotency key is required.");
            if (request.ExpectedGeneration is null) throw new DomainException("decision.slot_context_required", "An explicit expected generation is required for correction.");
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 2000)
                throw new DomainException("decision.correction_reason_required", "A correction reason of 1–2000 characters is required.");
            var prior = await db.DecisionSlotCorrections.AsNoTracking().SingleOrDefaultAsync(x => x.InstructorUserId == instructor && x.IdempotencyKey == key, token);
            if (prior is not null)
            {
                if (prior.SessionId != sessionId || prior.TeamId != request.TeamId || prior.Period != request.Period || prior.ActionCode != request.ActionCode ||
                    prior.Generation != request.ExpectedGeneration + 1 || prior.Reason != request.Reason.Trim())
                    throw new DomainException("idempotency.conflict", "This correction key identifies a different request.");
                return Receipt(prior); // Historical acknowledgment, never a second mutation.
            }
            if (!await EnabledAsync(sessionId, token)) throw new DomainException("decision.corrections_unavailable", "This policy does not support correction slots.");
            if (scope.Session.Phase != "Decision" || scope.Session.Status is not ("Running" or "Paused") || scope.Session.RoundNumber != request.Period ||
                await db.Executions.AnyAsync(x => x.SessionId == sessionId && x.RoundNumber == request.Period, token))
                throw new DomainException("decision.correction_closed", "Reopening is allowed only in the open decision period before any execution.");
            var slot = await Slot(sessionId, request.TeamId, request.Period, request.ActionCode, token);
            if (!await DesignationValid(slot, token)) throw new DomainException("decision.designation_invalid", "The original designated side is no longer active.");
            if (slot.Generation != request.ExpectedGeneration) throw new DomainException("decision.slot_stale", "The correction targets a stale generation.");
            if (slot.ConfirmationId is not Guid original) throw new DomainException("decision.slot_not_confirmed", "Only a confirmed slot can be reopened.");
            slot.ConfirmationId = null; slot.Generation++; slot.Version++;
            var correction = new DecisionSlotCorrectionRow { Id = Guid.NewGuid(), SessionId = sessionId, TeamId = slot.TeamId, Period = slot.Period,
                ActionCode = slot.ActionCode, Generation = slot.Generation, VoidedSubmissionId = original, InstructorUserId = instructor,
                Reason = request.Reason.Trim(), IdempotencyKey = key, ReopenedAt = clock.UtcNow };
            db.DecisionSlotCorrections.Add(correction);
            var ready = await db.RoundReadiness.SingleOrDefaultAsync(x => x.SessionId == sessionId && x.UserId == slot.DesignatedUserId && x.RoundNumber == slot.Period && x.Phase == "Decision", token);
            if (ready is not null) { ready.IsReady = false; ready.ChangedAt = clock.UtcNow; }
            var session = await db.Sessions.SingleAsync(x => x.Id == sessionId, token); session.Version++;
            Event(slot, instructor, "DecisionSlotReopened", new { correctionId = correction.Id, originalSubmissionId = original, slot.Generation, correction.Reason });
            db.AuditRecords.Add(new() { Id = Guid.NewGuid(), ActorUserId = instructor, Action = "DecisionSlot.Reopened", ResourceType = "Session",
                ResourceId = sessionId.ToString(), TraceId = correction.Id.ToString(), MetadataJson = JsonSerializer.Serialize(Receipt(correction), JsonOptions), OccurredAt = clock.UtcNow });
            Invalidate(sessionId);
            return Receipt(correction);
        }, ct);

    public async ValueTask<InstructorDecisionReadiness> ReadinessAsync(Guid instructor, Guid sessionId, CancellationToken ct)
    {
        await using var read = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var scope = await access.RequireAsync(instructor, true, sessionId, ct);
        if (!await EnabledAsync(sessionId, ct)) throw new DomainException("decision.corrections_unavailable", "This policy does not use confirmation slots.");
        var summaries = new List<TeamDecisionReadiness>();
        foreach (var team in await db.Teams.AsNoTracking().Where(x => x.SessionId == sessionId).Select(x => x.Id).ToListAsync(ct))
        {
            var rows = await db.DecisionSlots.AsNoTracking().Where(x => x.SessionId == sessionId && x.TeamId == team && x.Period == scope.Session.RoundNumber).ToListAsync(ct);
            var slots = new List<DecisionSlotView>(); var blockers = new List<string>();
            foreach (var row in rows)
            {
                slots.Add(await View(row, scope.Session, ct));
                if (!await DesignationValid(row, ct)) blockers.Add(row.RoleCode + ":designation-invalid");
                if (row.ConfirmationId is null) blockers.Add(row.RoleCode + (row.Generation > 0 ? ":correction-pending" : ":confirmation-missing"));
                if (!await db.RoundReadiness.AnyAsync(x => x.SessionId == sessionId && x.UserId == row.DesignatedUserId && x.RoundNumber == row.Period && x.Phase == "Decision" && x.IsReady, ct)) blockers.Add(row.RoleCode + ":not-ready");
            }
            if (rows.Count != 2) blockers.Add("slots-unavailable");
            var execution = await db.Executions.AsNoTracking().SingleOrDefaultAsync(x => x.SessionId == sessionId && x.TeamId == team && x.RoundNumber == scope.Session.RoundNumber, ct);
            var executed = execution?.Status == "Completed";
            if (execution is not null) blockers.Add(executed ? "already-executed" : "execution-started");
            summaries.Add(new(team, scope.Session.RoundNumber, slots, blockers, executed,
                blockers.Count == 0 && scope.Session.Status == "Running" && scope.Session.Phase is "Locked" or "Simulation"));
        }
        return new(2, sessionId, scope.Session.RoundNumber, scope.Session.Phase, scope.Session.Status, summaries);
    }
    private static DecisionSlotCorrection Receipt(DecisionSlotCorrectionRow x) => new(x.Id, x.SessionId, x.TeamId, x.Period, x.ActionCode, x.Generation,
        x.VoidedSubmissionId, x.InstructorUserId, x.Reason, x.ReopenedAt);
    private void Event(DecisionSlotRow slot, Guid actor, string type, object details) => db.Events.Add(new EventRow { Id = Guid.NewGuid(),
        SessionId = slot.SessionId, RoundNumber = slot.Period, ActorId = actor, Type = type, OccurredAt = clock.UtcNow,
        DataJson = JsonSerializer.Serialize(new { teamId = slot.TeamId, actionCode = slot.ActionCode, details }, JsonOptions) });
    private void Invalidate(Guid session) => db.Outbox.Add(new OutboxMessage { Id = Guid.NewGuid(), AggregateId = session, Type = "DecisionSlotChanged",
        PayloadJson = JsonSerializer.Serialize(new { sessionId = session }), OccurredAt = clock.UtcNow, NextAttemptAt = clock.UtcNow });
}
