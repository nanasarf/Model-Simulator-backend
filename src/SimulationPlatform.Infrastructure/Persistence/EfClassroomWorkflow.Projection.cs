using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Infrastructure.Persistence;

public sealed partial class EfClassroomWorkflow
{
    private static WorkflowPermission Permit() => new(true, []);
    private static WorkflowPermission Block(string code, string message) => new(false, [new(code, message)]);

    public async ValueTask<SessionWorkflowView> GetWorkflowAsync(Guid actor, bool instructor, Guid sessionId, CancellationToken ct)
    {
        // One database snapshot, no model execution or changes. Authorization uses the same filtered boundary as recovery.
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var scope = await new SessionReadAccess(db).RequireAsync(actor, instructor, sessionId, ct);
        var session = scope.Session;
        var manifest = await Manifest(sessionId, ct);
        var people = await db.Participants.AsNoTracking().Where(x => x.SessionId == sessionId && x.Status == "Active").ToListAsync(ct);
        var roles = await db.RoleAssignments.AsNoTracking().Where(x => x.SessionId == sessionId && x.RevokedAt == null).ToListAsync(ct);
        var teams = await db.Teams.AsNoTracking().Where(x => x.SessionId == sessionId).Select(x => x.Id).ToListAsync(ct);
        var ready = await db.RoundReadiness.AsNoTracking().Where(x => x.SessionId == sessionId && x.RoundNumber == session.RoundNumber && x.Phase == session.Phase).ToListAsync(ct);
        var executed = await db.Executions.CountAsync(x => x.SessionId == sessionId && x.RoundNumber == session.RoundNumber && x.Status == "Completed", ct);
        var required = (manifest.ReadinessRequiredPhases ?? []).Contains(session.Phase);
        IScenarioGameplayPolicy? policy = null;
        var known = true;
        try { policy = ScenarioGameplayPolicies.Resolve(manifest, gameplayPolicies); }
        catch (DomainException e) when (e.Code == "scenario.gameplay_unavailable") { known = false; }
        var running = session.Status == "Running";
        var readyCount = people.Count(p => ready.Any(r => r.UserId == p.UserId && r.IsReady));
        var statusBlock = Block("session.not_running", "The session must be running.");
        ParticipantWorkflow? participant = null;
        if (!instructor)
        {
            var own = people.Single(x => x.UserId == actor);
            var submitted = await db.ActionSubmissions.AnyAsync(x => x.SessionId == sessionId && x.RoundNumber == session.RoundNumber && x.SubmittedPhase == session.Phase && x.UserId == actor, ct);
            var confirmationRequired = policy?.UsesConfirmationSlots == true;
            var confirmed = confirmationRequired && await db.DecisionSlots.AnyAsync(x => x.SessionId == sessionId && x.Period == session.RoundNumber && x.DesignatedUserId == actor && x.ConfirmationId != null, ct);
            var accepted = running && required;
            var readiness = !running ? statusBlock : !required ? Block("readiness.phase_not_required", "This phase does not accept round readiness.") : Permit();
            var setTrue = !readiness.CanInvoke ? readiness : !submitted ? Block("readiness.submission_required", "Submit work for this phase before becoming ready.")
                : !known ? Block("scenario.gameplay_unavailable", "The frozen gameplay policy is unavailable.")
                : confirmationRequired && !confirmed ? Block("readiness.confirmation_required", "Confirm the current slot before becoming ready.") : Permit();
            var lobby = session.Status != "Draft" ? Block("session.frozen", "Lobby readiness is available only before start.")
                : own.TeamId is null || !roles.Any(r => r.UserId == actor) ? Block("participant.not_configured", "A team and role are required.") : Permit();
            participant = new(own.IsReady, lobby, required, accepted, ready.SingleOrDefault(x => x.UserId == actor)?.IsReady,
                submitted, confirmationRequired, confirmed, accepted && (!submitted || confirmationRequired && !confirmed), setTrue, readiness);
        }
        WorkflowPermission StartPermission()
        {
            if (session.Status != "Draft") return Block("session.frozen", "Only a draft session may start.");
            if (!known) return Block("scenario.gameplay_unavailable", "The frozen gameplay policy is unavailable.");
            if (teams.Count == 0 || people.Count == 0) return Block("session.empty", "At least one configured team is required.");
            if (people.Any(x => x.TeamId is null || !x.IsReady)) return Block("session.not_ready", "Every participant needs a team and lobby readiness.");
            foreach (var team in teams)
            {
                var members = people.Where(x => x.TeamId == team).ToArray();
                if (members.Length == 0 || members.Any(x => !roles.Any(r => r.TeamId == team && r.UserId == x.UserId))) return Block("team.not_ready", "Every team member needs a role.");
                if (manifest.Roles.Any(r => r.MinimumParticipants > roles.Count(a => a.TeamId == team && a.RoleCode == r.Code))) return Block("role.minimum_not_met", "A team does not meet frozen role minimums.");
            }
            return Permit();
        }
        var transitions = new List<WorkflowTransition>();
        foreach (var target in manifest.AllowedTransitions.GetValueOrDefault(session.Phase, []).OrderBy(x => x, StringComparer.Ordinal))
        {
            var execution = target == SessionPhases.Simulation;
            var advancesRound = target == manifest.Phases[0] && target != session.Phase;
            var permission = !instructor ? Block("authorization.instructor_required", "An owning instructor controls progression.")
                : !running ? statusBlock : !known ? Block("scenario.gameplay_unavailable", "The frozen gameplay policy is unavailable.") : Permit();
            if (permission.CanInvoke && execution && session.Phase is not (SessionPhases.Locked or SessionPhases.Simulation))
                permission = Block("round.not_locked", "Execution requires a locked or executing period.");
            // AdvancePhase checks readiness. The separate execution command validates its own inputs.
            if (permission.CanInvoke && !execution && required && (people.Count == 0 || readyCount != people.Count)) permission = Block("round.not_ready", "Every active participant must be ready.");
            if (permission.CanInvoke && advancesRound && manifest.MaximumRounds is int maximum && session.RoundNumber >= maximum) permission = Block("round.maximum_reached", "The configured round maximum has been reached.");
            if (permission.CanInvoke && policy is not null && target == "Results" && executed != teams.Count) permission = Block("round.not_executed", "All team markets must execute before release.");
            if (permission.CanInvoke && policy is not null && (target == "Locked" || execution))
            {
                try
                {
                    foreach (var team in teams)
                    {
                        var inputs = await new EfRuntimeStore(db).GetRoundActionsAsync(sessionId, team, session.RoundNumber, ct);
                        if (policy.UsesConfirmationSlots) inputs = await (decisionSlots ?? throw Error("scenario.gameplay_unavailable", "Confirmation slots unavailable.")).EffectiveInputsAsync(sessionId, team, session.RoundNumber, inputs, ct);
                        policy.ValidateExecution(manifest, inputs);
                    }
                }
                catch (DomainException e) { permission = Block(e.Code, "Current decision inputs are not ready for this operation. Review instructor readiness."); }
            }
            transitions.Add(new(target, execution ? "execute-round" : "advance-phase", advancesRound, permission));
        }
        var teamExecutions = new List<TeamWorkflowExecution>();
        if (instructor)
        {
            foreach (var team in teams.OrderBy(x => x))
            {
                var completed = await db.Executions.AnyAsync(x => x.SessionId == sessionId && x.TeamId == team && x.RoundNumber == session.RoundNumber && x.Status == "Completed", ct);
                var permission = !running ? statusBlock : session.Phase is not (SessionPhases.Locked or SessionPhases.Simulation)
                    ? Block("round.not_locked", "Only a locked or executing period can execute.")
                    : !known ? Block("scenario.gameplay_unavailable", "The frozen gameplay policy is unavailable.")
                    : completed ? Block("round.already_executed", "This team period has already executed.") : Permit();
                if (permission.CanInvoke && session.Phase == SessionPhases.Locked &&
                    !manifest.AllowedTransitions.GetValueOrDefault(SessionPhases.Locked, []).Contains(SessionPhases.Simulation))
                    permission = Block("round.invalid_transition", "The frozen manifest does not permit entering Simulation.");
                if (permission.CanInvoke && executed == teams.Count - 1 &&
                    !manifest.AllowedTransitions.GetValueOrDefault(SessionPhases.Simulation, []).Contains(SessionPhases.Results))
                    permission = Block("round.invalid_transition", "The frozen manifest does not permit automatic result release.");
                if (permission.CanInvoke && !await db.Snapshots.AnyAsync(x => x.SessionId == sessionId && x.TeamId == team, ct))
                    permission = Block("state.not_initialized", "This team has no initialized model state.");
                if (permission.CanInvoke && policy is not null)
                {
                    try
                    {
                        var guard = new EfRuntimeCommandGuard(db, new SessionReadAccess(db), gameplayPolicies ?? [],
                            decisionSlots ?? throw Error("scenario.gameplay_unavailable", "Execution input inspection is unavailable."));
                        var inputs = await new EfRuntimeStore(db).GetRoundActionsAsync(sessionId, team, session.RoundNumber, ct);
                        await guard.InputsAsync(sessionId, team, session.RoundNumber, inputs, ct);
                    }
                    catch (DomainException e) { permission = Block(e.Code, "Current team inputs require instructor review before execution."); }
                }
                teamExecutions.Add(new(team, completed, permission));
            }
        }
        var commands = instructor ? new InstructorWorkflow(StartPermission(), running ? Permit() : Block("session.status_conflict", "Only a running session may pause."),
            session.Status == "Paused" ? Permit() : Block("session.status_conflict", "Only a paused session may resume."), teamExecutions) : null;
        await tx.CommitAsync(ct);
        return new(1, sessionId, session.Status, session.RoundNumber, session.Phase, session.Version, manifest.Gameplay, transitions, participant, commands,
            new(session.Status is "Completed" or "Cancelled", instructor ? people.Count : null, instructor ? readyCount : null, instructor ? teams.Count : null, instructor ? executed : null));
    }
}
