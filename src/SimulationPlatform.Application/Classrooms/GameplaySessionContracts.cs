using System.Text.Json;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Application.Classrooms;

// Server-side evidence context, never returned directly as an HTTP response.
public sealed record GameplaySessionContext(Guid SessionId, Guid ScenarioVersionId, string Status, string Phase,
    int Period, Guid UserId, Guid TeamId, ScenarioManifest Manifest, IReadOnlyList<RecoveryRoleAssignment> Assignments,
    IReadOnlyList<ActionSubmission> OwnSubmissions, JsonElement VisibleState, int? ResultPeriod, bool CurrentPeriodExecuted, long SessionVersion,
    IReadOnlyList<DecisionSlotView>? DecisionSlots = null);
public interface IGameplaySessionReader
{
    ValueTask<GameplaySessionContext> ReadAsync(Guid userId, Guid sessionId, CancellationToken ct);
}
