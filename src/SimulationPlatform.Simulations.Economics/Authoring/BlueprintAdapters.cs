using System.Text.Json;
using System.Text.Json.Serialization;
using SimulationPlatform.Application.Rules;
using SimulationPlatform.Simulations.Core.Authoring;
using SimulationPlatform.Simulations.Economics.Macroeconomics;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;

namespace SimulationPlatform.Simulations.Economics.Authoring;

public sealed record BlueprintAdaptationIssue(string Code, string Message, string Path, string Severity);
public sealed record BlueprintAdaptationResult<T>(bool IsValid, T? Content, IReadOnlyList<BlueprintAdaptationIssue> Blockers, IReadOnlyList<BlueprintAdaptationIssue> Warnings);
public interface IScenarioBlueprintAdapter
{
    string ModelIdentifier { get; }
    string ModelVersion { get; }
    BlueprintAdaptationResult<object> Adapt(ScenarioBlueprint blueprint, IReadOnlyList<RuleDefinition> rules);
}
public interface IScenarioBlueprintAdapterRegistry
{
    bool TryResolve(string identifier, string version, out IScenarioBlueprintAdapter adapter);
}
public sealed class ScenarioBlueprintAdapterRegistry(IEnumerable<IScenarioBlueprintAdapter> adapters) : IScenarioBlueprintAdapterRegistry
{
    private readonly Dictionary<string, IScenarioBlueprintAdapter> map = adapters.ToDictionary(x => $"{x.ModelIdentifier}:{x.ModelVersion}");
    public bool TryResolve(string i, string v, out IScenarioBlueprintAdapter a) => map.TryGetValue($"{i}:{v}", out a!);
}

internal static class BlueprintAdapterSupport
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static T World<T>(ScenarioBlueprint blueprint, T fallback) => blueprint.StartingWorld is null ? fallback :
        blueprint.StartingWorld.Value.Deserialize<T>(Json) ?? throw new JsonException();
    public static string RuntimeShock(ShockBlueprint shock) => shock.Type switch
    {
        "demand_shock" => Direction(shock) == "decrease" ? "demand_decrease" : "demand_increase",
        "supply_shock" => Direction(shock) == "decrease" ? "supply_decrease" : "supply_increase",
        _ => shock.Type
    };
    private static string Direction(ShockBlueprint shock)
    {
        if (shock.Effects.ValueKind != JsonValueKind.Object || !shock.Effects.TryGetProperty("direction", out var direction) ||
            direction.GetString() is not ("increase" or "decrease")) throw new JsonException();
        return direction.GetString()!;
    }
    public static BlueprintAdaptationIssue Invalid(string message, string path = "startingWorld") => new("scenario_blueprint.adapter_invalid", message, path, "Blocker");
}

public sealed class ShortRunMacroBlueprintAdapter : IScenarioBlueprintAdapter
{
    public string ModelIdentifier => "Economics.ShortRunMacro";
    public string ModelVersion => "1.0.0";
    public BlueprintAdaptationResult<object> Adapt(ScenarioBlueprint b, IReadOnlyList<RuleDefinition> rules)
    {
        try
        {
            if (b.ModelIdentifier != ModelIdentifier || b.ModelVersion != ModelVersion)
                return new(false, null, [BlueprintAdapterSupport.Invalid("Exact model/version mismatch.", "modelVersion")], []);
            var dimensions = b.AssessmentRubric?.Dimensions.Select(d => d.Code switch
            {
                "PredictionAccuracy" => MacroAssessmentDimension.DirectionalPrediction,
                "ConceptualUnderstanding" => MacroAssessmentDimension.CausalMechanism,
                "ObjectiveAchievement" => MacroAssessmentDimension.ObjectiveAchievement,
                _ => throw new JsonException()
            }).ToHashSet();
            var content = new MacroScenarioContent(b.StudentBriefing, b.LearningObjectives.Select(x => x.Description).ToList(),
                ["Which policy balances inflation and employment in this scenario?"], ["Explain the observed causal mechanisms and policy tradeoffs."],
                BlueprintAdapterSupport.World(b, new MacroStartingConditions()), b.RecommendedRounds,
                b.Roles.Select(r => new MacroRoleAuthoring(r.Code, true, true, r.Responsibilities.ToList())).ToList(),
                b.Decisions.Select(x => x.Code).ToHashSet(), [PolicyIntensity.Mild, PolicyIntensity.Moderate, PolicyIntensity.Strong],
                b.ShockPool.Select(s => new ScheduledMacroShock(s.SuggestedRound ?? 1, s.Type, Enum.Parse<PolicyIntensity>(s.Severity))).ToList(),
                new(), dimensions);
            var validation = MacroScenarioAuthoring.ValidateContent(content);
            return new(validation.CanPublish, content,
                validation.Blockers.Select(x => BlueprintAdapterSupport.Invalid(x.Message, "content")).ToArray(),
                validation.Warnings.Select(x => new BlueprintAdaptationIssue(x.Code, x.Message, "content", "Warning")).ToArray());
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        { return new(false, null, [BlueprintAdapterSupport.Invalid("Invalid starting conditions, shock intensity, or assessment dimension.")], []); }
    }
}

public sealed class CompetitiveMarketBlueprintAdapter : IScenarioBlueprintAdapter
{
    public string ModelIdentifier => "Economics.CompetitiveMarket";
    public string ModelVersion => "1.0.0";
    public BlueprintAdaptationResult<object> Adapt(ScenarioBlueprint b, IReadOnlyList<RuleDefinition> rules)
    {
        try
        {
            if (b.ModelIdentifier != ModelIdentifier || b.ModelVersion != ModelVersion)
                return new(false, null, [BlueprintAdapterSupport.Invalid("Exact model/version mismatch.", "modelVersion")], []);
            var dimensions = b.AssessmentRubric?.Dimensions.Select(d => d.Code switch
            {
                "EquilibriumReasoning" => MarketAssessmentDimension.EquilibriumReasoning,
                "DemandSupplyReasoning" => MarketAssessmentDimension.DemandSupplyReasoning,
                "SurplusReasoning" => MarketAssessmentDimension.ConsumerProducerSurplus,
                _ => throw new JsonException()
            }).ToHashSet();
            var world = BlueprintAdapterSupport.World(b, new MarketConfiguration());
            // ShockPool is the authoritative authoring section; embedded schedules must not bypass its review.
            if (world.ScheduledShocks is { Count: > 0 }) throw new JsonException();
            world = world with { MaximumRounds = b.RecommendedRounds,
                ScheduledShocks = b.ShockPool.Select(s => new ScheduledMarketShock(s.SuggestedRound ?? 1,
                    BlueprintAdapterSupport.RuntimeShock(s), Enum.Parse<MarketIntensity>(s.Severity))).ToList() };
            var content = new CompetitiveMarketScenarioContent(b.StudentBriefing, b.LearningObjectives.Select(x => x.Description).ToList(),
                ["Compare the baseline equilibrium with the shock or policy outcome."], ["Explain price, quantity and welfare changes using demand and supply."],
                world, b.RecommendedRounds, b.Roles.Select(r => new CompetitiveMarketRole(r.Code, true, true, r.Responsibilities.ToList())).ToList(),
                b.Decisions.Select(x => x.Code).ToHashSet(), dimensions);
            var validation = CompetitiveMarketAuthoring.ValidateContent(content);
            var blockers = validation.Blockers.Select(x => BlueprintAdapterSupport.Invalid(x.Message, "content")).ToList();
            if (world.DemandIntercept is < 1 or > 1000 || world.SupplyIntercept is < 0 or > 1000 || world.DemandSlope is < 0.1m or > 10 ||
                world.SupplySlope is < 0.1m or > 10 || world.BuyerCount > 100 || world.SellerCount > 100 || world.UnitsPerBuyer > 100 ||
                world.UnitsPerSeller > 100 || world.PriceCeiling is < 0 or > 1000 || world.PriceFloor is < 0 or > 1000 ||
                world.UnitTax is < 0 or > 1000 || world.UnitSubsidy is < 0 or > 1000 || !Enum.IsDefined(world.Policy))
                blockers.Add(BlueprintAdapterSupport.Invalid("Market configuration is outside bounded authoring limits."));
            if (content.Roles.Any(x => x.Code is not ("BUYER" or "SELLER" or "GOVERNMENT")) || content.EnabledActions!.Any(x => !MarketActions.All.Contains(x)))
                blockers.Add(BlueprintAdapterSupport.Invalid("Unsupported market role/action.", "roles"));
            return new(blockers.Count == 0, content, blockers,
                validation.Warnings.Select(x => new BlueprintAdaptationIssue(x.Code, x.Message, "content", "Warning")).ToArray());
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        { return new(false, null, [BlueprintAdapterSupport.Invalid("Invalid starting configuration, shock effects/intensity, or assessment dimension.")], []); }
    }
}
