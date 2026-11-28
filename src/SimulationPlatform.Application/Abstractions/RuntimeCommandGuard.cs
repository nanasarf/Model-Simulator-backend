using SimulationPlatform.Application.Actions;
using SimulationPlatform.Application.Runtime;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Application.Abstractions;

// Runs inside the existing serializable command transaction.
public interface IRuntimeCommandGuard
{
    ValueTask SubmissionAsync(SubmitActionCommand command, ActionSubmission? replay, CancellationToken ct);
    ValueTask ExecutionAsync(ExecuteRoundCommand command, CancellationToken ct);
    ValueTask<IReadOnlyList<ActionSubmission>> InputsAsync(Guid sessionId, Guid teamId, int period, IReadOnlyList<ActionSubmission> inputs, CancellationToken ct);
    ValueTask ConfirmationAsync(ActionSubmission submission, long? generation, CancellationToken ct);
    ValueTask<IReadOnlyDictionary<string, decimal>> MetricsAsync(Guid sessionId, IReadOnlyDictionary<string, decimal> metrics, CancellationToken ct);
}
