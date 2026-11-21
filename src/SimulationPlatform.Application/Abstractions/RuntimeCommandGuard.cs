using SimulationPlatform.Application.Actions;
using SimulationPlatform.Application.Runtime;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Application.Abstractions;

// Runs inside the existing serializable command transaction.
public interface IRuntimeCommandGuard
{
    ValueTask SubmissionAsync(SubmitActionCommand command, ActionSubmission? replay, CancellationToken ct);
    ValueTask ExecutionAsync(ExecuteRoundCommand command, CancellationToken ct);
    ValueTask InputsAsync(Guid sessionId, IReadOnlyList<ActionSubmission> inputs, CancellationToken ct);
    ValueTask<IReadOnlyDictionary<string, decimal>> MetricsAsync(Guid sessionId, IReadOnlyDictionary<string, decimal> metrics, CancellationToken ct);
}
