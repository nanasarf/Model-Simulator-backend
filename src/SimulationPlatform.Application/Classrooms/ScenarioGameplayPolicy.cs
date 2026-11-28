using System.Text.Json;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Application.Classrooms;

public sealed record ScenarioGameplayBinding(string Identifier, int Version);

// Optional trusted, compiled scenario policies. They constrain opportunities and disclosure,
// never replace the mathematical runtime or infer individual outcomes.
public interface IScenarioGameplayPolicy
{
    bool UsesConfirmationSlots => false;
    ScenarioGameplayBinding Binding { get; }
    void ValidateManifest(ScenarioManifest manifest);
    void ValidateSubmission(ScenarioManifest manifest, string action, JsonElement payload, int existingCount);
    void ValidateExecution(ScenarioManifest manifest, IReadOnlyList<ActionSubmission> inputs);
    JsonElement FilterVisibleState(JsonElement visible);
    IReadOnlyDictionary<string, decimal> FilterMetrics(IReadOnlyDictionary<string, decimal> metrics);
}

public static class ScenarioGameplayPolicies
{
    public static IScenarioGameplayPolicy? Resolve(ScenarioManifest manifest, IEnumerable<IScenarioGameplayPolicy>? policies)
    {
        if (manifest.Gameplay is null) return null;
        return policies?.SingleOrDefault(p => p.Binding == manifest.Gameplay)
            ?? throw new DomainException("scenario.gameplay_unavailable", "The frozen gameplay policy is unavailable.");
    }
}
