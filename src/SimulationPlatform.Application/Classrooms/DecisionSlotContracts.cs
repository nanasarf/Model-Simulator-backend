using SimulationPlatform.Application.Actions;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Application.Classrooms;

public sealed record ReopenDecisionSlotRequest(Guid TeamId, int Period, string ActionCode, long? ExpectedGeneration, string Reason);
public sealed record DecisionSlotCorrection(Guid Id, Guid SessionId, Guid TeamId, int Period, string ActionCode,
    long Generation, Guid VoidedSubmissionId, Guid InstructorUserId, string Reason, DateTimeOffset ReopenedAt);
public sealed record DecisionSlotView(Guid TeamId, int Period, string ActionCode, string RoleCode,
    Guid DesignatedUserId, long Generation, string State, Guid? ConfirmationId, bool CorrectionPending,
    bool WasReopened, bool CanResubmit, IReadOnlyList<DecisionSlotCorrection> Corrections);
public sealed record TeamDecisionReadiness(Guid TeamId, int Period, IReadOnlyList<DecisionSlotView> Slots,
    IReadOnlyList<string> Blockers, bool Executed, bool CanExecute);
public sealed record InstructorDecisionReadiness(int ProtocolVersion, Guid SessionId, int Period, string Phase,
    string SessionStatus, IReadOnlyList<TeamDecisionReadiness> Teams);

public interface IDecisionSlotService
{
    ValueTask InitializeAsync(Guid sessionId, Guid teamId, int period, ScenarioManifest manifest, CancellationToken ct);
    ValueTask ValidateSubmissionAsync(SubmitActionCommand command, ActionSubmission? replay, ScenarioManifest manifest, CancellationToken ct);
    ValueTask ConfirmAsync(ActionSubmission submission, long? generation, CancellationToken ct);
    ValueTask<IReadOnlyList<ActionSubmission>> EffectiveInputsAsync(Guid sessionId, Guid teamId, int period, IReadOnlyList<ActionSubmission> inputs, CancellationToken ct);
    ValueTask<IReadOnlyList<DecisionSlotView>> OwnSlotsAsync(Guid userId, Guid sessionId, Guid teamId, int period, CancellationToken ct);
    ValueTask<DecisionSlotCorrection> ReopenAsync(Guid instructorId, Guid sessionId, ReopenDecisionSlotRequest request, string key, CancellationToken ct);
    ValueTask<InstructorDecisionReadiness> ReadinessAsync(Guid instructorId, Guid sessionId, CancellationToken ct);
    ValueTask<bool> EnabledAsync(Guid sessionId, CancellationToken ct);
}
