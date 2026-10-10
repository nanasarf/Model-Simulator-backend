using SimulationPlatform.Application.Ai;
using SimulationPlatform.Simulations.Core.Authoring;
using System.Text.Json;

namespace Tests.Unit;

public sealed class ScenarioPlanToBlueprintBuilderTests
{
    private static AuthoringCatalog MarketCatalog() => new(
        "Economics.CompetitiveMarket", "1.0.0",
        Roles: Set("BUYER", "SELLER", "GOVERNMENT"),
        Capabilities: Set("MARKET_SUBMIT_BID", "MARKET_SUBMIT_ASK", "MARKET_SUBMIT_PREDICTION"),
        Actions: Set("SUBMIT_BUYER_BID", "SUBMIT_SELLER_ASK", "SUBMIT_MARKET_PREDICTION"),
        Phases: Set("Briefing", "Decision", "Simulation", "Results"),
        StateVariables: Set("price", "quantity", "consumerSurplus", "producerSurplus"),
        ShockTypes: Set("demand_shock", "supply_shock"),
        AssessmentDimensions: Set("EquilibriumReasoning", "DemandSupplyReasoning"));

    private static HashSet<string> Set(params string[] values) => new(values, StringComparer.Ordinal);

    private static ScenarioPlan ValidPlan() => new(
        SchemaVersion: "1.0",
        Title: "Demand Shift and Equilibrium",
        Overview: "Students explore how a rise in consumer income shifts demand.",
        TeachingObjectives: ["Understand demand shifts", "Explain equilibrium adjustment"],
        PedagogicalEmphasis: "Demand-side reasoning",
        SuggestedRounds: 3,
        RoleCodes: ["BUYER", "SELLER"],
        ActionCodes: ["SUBMIT_BUYER_BID", "SUBMIT_SELLER_ASK"],
        ShockCodes: ["demand_shock"],
        FocusVariables: ["price", "quantity"],
        RubricEmphasisCodes: ["EquilibriumReasoning"],
        InstructorExplanation: "Income increase shifts the demand curve rightward.");

    [Fact]
    public void Build_produces_blueprint_with_only_catalog_supported_codes()
    {
        var builder = new ScenarioPlanToBlueprintBuilder();
        var blueprint = builder.Build(ValidPlan(), MarketCatalog());

        Assert.Equal("Economics.CompetitiveMarket", blueprint.ModelIdentifier);
        Assert.All(blueprint.Roles, r => Assert.Contains(r.Code, new[] { "BUYER", "SELLER", "GOVERNMENT" }));
        Assert.All(blueprint.Decisions, d => Assert.Contains(d.Code, new[] { "SUBMIT_BUYER_BID", "SUBMIT_SELLER_ASK", "SUBMIT_MARKET_PREDICTION" }));
        Assert.All(blueprint.ShockPool, s => Assert.Contains(s.Type, new[] { "demand_shock", "supply_shock" }));
        Assert.NotEmpty(blueprint.Rules);
        Assert.NotNull(blueprint.AssessmentRubric);
    }

    [Fact]
    public void Build_is_deterministic_for_identical_plan_and_catalog()
    {
        var builder = new ScenarioPlanToBlueprintBuilder();
        var plan = ValidPlan();
        var catalog = MarketCatalog();
        var first = builder.Build(plan, catalog);
        var second = builder.Build(plan, catalog);

        Assert.Equal(first.Title, second.Title);
        Assert.Equal(first.Roles.Select(r => r.Code), second.Roles.Select(r => r.Code));
        Assert.Equal(first.Decisions.Select(d => d.Code), second.Decisions.Select(d => d.Code));
        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(second));
    }

    [Fact]
    public void Build_rejects_unsupported_roles_without_fixture_or_catalog_fallback()
    {
        var builder = new ScenarioPlanToBlueprintBuilder();
        var plan = ValidPlan() with { RoleCodes = ["NOT_A_REAL_ROLE"] };
        Assert.Throws<AiProviderException>(() => builder.Build(plan, MarketCatalog()));
    }
}
