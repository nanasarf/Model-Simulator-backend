using System.Text.Json;
using Microsoft.Extensions.Options;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Application.Rules;
using SimulationPlatform.Infrastructure.Ai;
using SimulationPlatform.Simulations.Core.Authoring;
using SimulationPlatform.Simulations.Economics.Authoring;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;
using SimulationPlatform.Simulations.Economics.Macroeconomics;
using SimulationPlatform.Simulations.Core.Contracts;

namespace Tests.Unit;

public sealed class HostedAuthoringHardeningTests
{
    public static AuthoringCatalog Catalog(bool macro = false) => new(macro ? "Economics.ShortRunMacro" : "Economics.CompetitiveMarket", "1.0.0",
        macro ? Set("GOVERNMENT", "CENTRAL_BANK", "BUSINESS", "HOUSEHOLD_LABOR") : Set("BUYER", "SELLER", "GOVERNMENT"),
        macro ? Set("MACRO_SET_FISCAL_POLICY", "MACRO_SET_MONETARY_POLICY", "MACRO_SET_BUSINESS_STRATEGY", "MACRO_SET_HOUSEHOLD_LABOR_STANCE") : Set("MARKET_SUBMIT_BID", "MARKET_SUBMIT_ASK", "MARKET_SUBMIT_PREDICTION"),
        macro ? Set("SET_FISCAL_POLICY", "SET_MONETARY_POLICY", "SET_BUSINESS_STRATEGY", "SET_HOUSEHOLD_LABOR_STANCE") : Set("SUBMIT_BUYER_BID", "SUBMIT_SELLER_ASK", "SUBMIT_MARKET_PREDICTION"),
        Set("Decision"), macro ? Set("inflation", "outputGap", "unemployment") : Set("price", "quantity", "shortage"),
        macro ? Set("supply_disruption", "demand_boom") : Set("demand_shock", "supply_shock"),
        macro ? Set("inflation", "outputGap", "unemployment") : Set("price", "quantity"),
        AssessmentDimensions: macro ? Set("ConceptualUnderstanding") : Set("DemandSupplyReasoning", "EquilibriumReasoning"));
    private static HashSet<string> Set(params string[] values) => new(values, StringComparer.Ordinal);
    public static ScenarioPlan Plan(string mechanism = "DemandIncrease", bool macro = false)
    {
        var c = Catalog(macro);
        return new("1.0", mechanism, "Explore cause and effect.", [macro ? "Explain stagflation tradeoffs" : "Explain demand shifts"], "Causal reasoning", 4,
            c.Roles.Order().ToArray(), c.Actions.Order().ToArray(), [macro ? "supply_disruption" : mechanism == "SupplyDecrease" ? "supply_shock" : "demand_shock"],
            c.StateVariables.Order().ToArray(), c.AssessmentDimensions!.Order().ToArray(), "Review bounded model assumptions.", "Strong", mechanism);
    }
    public static IScenarioBlueprintValidationPipeline Pipeline(bool macro = false)
    {
        var catalogs = new FixedCatalog(Catalog(macro));
        return new ScenarioBlueprintValidationPipeline(new ScenarioBlueprintValidator(catalogs), catalogs, new ScenarioRuleCompiler(),
            new ScenarioBlueprintAdapterRegistry([new ShortRunMacroBlueprintAdapter(), new CompetitiveMarketBlueprintAdapter()]));
    }
    private sealed class FixedCatalog(AuthoringCatalog catalog) : IAuthoringCapabilityCatalog
    {
        public AuthoringCatalog GetCatalog(string i, string v) => i == catalog.ModelIdentifier && v == catalog.ModelVersion ? catalog : throw new InvalidOperationException();
    }

    [Theory]
    [InlineData("DemandIncrease")]
    [InlineData("SupplyDecrease")]
    [InlineData("PriceCeiling")]
    [InlineData("TaxIncidence")]
    public void Market_plans_pass_full_compiler_adapter_validation(string mechanism)
    {
        var p = Plan(mechanism);
        if (mechanism is "PriceCeiling" or "TaxIncidence") p = p with { ShockCodes = [] };
        var b = new ScenarioPlanToBlueprintBuilder().Build(p, Catalog());
        var report = Pipeline().Validate(b);
        Assert.True(report.IsValid, string.Join("; ", report.Blockers.Select(x => x.Message)));
        var compiled = b.Rules.Select(x => new ScenarioRuleCompiler().Compile(x, Catalog(), b.LearningObjectives.Select(o => o.Code).ToHashSet())).ToArray();
        var content = Assert.IsType<CompetitiveMarketScenarioContent>(new CompetitiveMarketBlueprintAdapter().Adapt(b, compiled.Select(x => x.CompiledRule!).ToArray()).Content);
        Assert.Equal(4, content.MaximumRounds);
        if (mechanism == "DemandIncrease") Assert.Equal("demand_increase", Assert.Single(content.Configuration.ScheduledShocks!).Type);
        if (mechanism == "SupplyDecrease") Assert.Equal("supply_decrease", Assert.Single(content.Configuration.ScheduledShocks!).Type);
        if (mechanism == "PriceCeiling") { Assert.Equal(MarketPolicyType.PriceCeiling, content.Configuration.Policy); Assert.Equal(45, content.Configuration.PriceCeiling); }
        if (mechanism == "TaxIncidence") { Assert.Equal(MarketPolicyType.PerUnitTax, content.Configuration.Policy); Assert.NotEqual(content.Configuration.DemandSlope, content.Configuration.SupplySlope); }
    }

    [Fact]
    public void Stagflation_plan_retains_supply_disruption_in_normal_macro_content()
    {
        var b = new ScenarioPlanToBlueprintBuilder().Build(Plan("NegativeSupplyShock", true), Catalog(true));
        Assert.True(Pipeline(true).Validate(b).IsValid);
        var content = Assert.IsType<MacroScenarioContent>(new ShortRunMacroBlueprintAdapter().Adapt(b, []).Content);
        var shock = Assert.Single(content.ScheduledShocks);
        Assert.Equal("supply_disruption", shock.Type);
        Assert.Equal(PolicyIntensity.Strong, shock.Intensity);
        Assert.Equal(4, content.EnabledActions.Count);
    }

    [Theory]
    [InlineData("DemandIncrease")]
    [InlineData("SupplyDecrease")]
    public async Task Constructed_market_mechanism_changes_actual_price_and_quantity(string mechanism)
    {
        var b = new ScenarioPlanToBlueprintBuilder().Build(Plan(mechanism), Catalog());
        var content = Assert.IsType<CompetitiveMarketScenarioContent>(new CompetitiveMarketBlueprintAdapter().Adapt(b, []).Content);
        var model = new CompetitiveMarketModel();
        var initial = await model.InitializeAsync(new(JsonSerializer.SerializeToElement(content.Configuration), 42), default);
        var baseline = await model.ExecuteRoundAsync(new(initial, [], 42, 1), default);
        var shock = await model.ExecuteRoundAsync(new(baseline.State, [], 42, 2), default);
        Assert.True(shock.Metrics["price"] > baseline.Metrics["price"]);
        if (mechanism == "DemandIncrease") Assert.True(shock.Metrics["quantity"] > baseline.Metrics["quantity"]);
        else Assert.True(shock.Metrics["quantity"] < baseline.Metrics["quantity"]);
    }

    [Fact]
    public async Task Constructed_negative_supply_shock_creates_actual_inflation_output_tradeoff()
    {
        var b = new ScenarioPlanToBlueprintBuilder().Build(Plan("NegativeSupplyShock", true), Catalog(true));
        var content = Assert.IsType<MacroScenarioContent>(new ShortRunMacroBlueprintAdapter().Adapt(b, []).Content);
        var model = new ShortRunMacroModel();
        var initial = await model.InitializeAsync(new(JsonSerializer.SerializeToElement(new MacroConfiguration(ScheduledShocks: content.ScheduledShocks)), 42), default);
        var baseline = await model.ExecuteRoundAsync(new(initial, [], 42, 1), default);
        var shock = await model.ExecuteRoundAsync(new(baseline.State, [], 42, 2), default);
        var before = baseline.State.Deserialize<MacroState>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var after = shock.State.Deserialize<MacroState>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.True(after.Inflation > before.Inflation);
        Assert.True(after.OutputIndex < before.OutputIndex);
    }

    [Theory]
    [InlineData("overview")]
    [InlineData("learning-objectives")]
    [InlineData("roles")]
    [InlineData("decisions")]
    [InlineData("starting-world")]
    [InlineData("rules")]
    [InlineData("shocks")]
    [InlineData("assessment")]
    public void Section_merge_preserves_every_other_section_and_exact_model(string section)
    {
        var builder = new ScenarioPlanToBlueprintBuilder();
        var original = builder.Build(Plan(), Catalog());
        var proposal = builder.Build(Plan("SupplyDecrease") with { Title = "Changed title", Overview = "Changed summary" }, Catalog());
        var merged = ScenarioSections.Merge(original, proposal, section);
        foreach (var other in ScenarioSections.All.Where(s => s != section))
            Assert.True(JsonElement.DeepEquals(ScenarioSections.Read(original, other), ScenarioSections.Read(merged, other)), other);
        Assert.Equal(original.ModelIdentifier, merged.ModelIdentifier);
        Assert.Equal(original.ModelVersion, merged.ModelVersion);
    }

    [Fact]
    public void Dependency_invalidation_reports_rules_shocks_and_assessment()
    {
        Assert.Equal(new[] { "shocks", "assessment" }, ScenarioSections.Dependents("Rules"));
        Assert.Contains("decisions", ScenarioSections.Dependents("Roles"));
        Assert.Contains("assessment", ScenarioSections.Dependents("LearningObjectives"));
    }

    [Fact]
    public void Unknown_exact_model_version_cannot_fall_back()
    {
        Assert.Throws<AiProviderException>(() => new ScenarioPlanToBlueprintBuilder().Build(Plan(), Catalog() with { ModelVersion = "2.0.0" }));
    }

    [Theory]
    [InlineData("roleCodes")]
    [InlineData("actionCodes")]
    [InlineData("shockCodes")]
    [InlineData("focusVariables")]
    [InlineData("rubricEmphasisCodes")]
    public void Application_validation_rejects_invented_codes_for_any_provider(string field)
    {
        var p = Plan();
        p = field switch { "roleCodes" => p with { RoleCodes = ["INVENTED"] }, "actionCodes" => p with { ActionCodes = ["INVENTED"] },
            "shockCodes" => p with { ShockCodes = ["INVENTED"] }, "focusVariables" => p with { FocusVariables = ["INVENTED"] },
            _ => p with { RubricEmphasisCodes = ["INVENTED"] } };
        Assert.Contains(ScenarioPlanValidator.Validate(p, Catalog()).Blockers, x => x.Code == "ai.unsupported_code" && x.Path == field);
    }

    [Fact]
    public void Full_validation_catches_bad_rule_conditions_not_just_structural_codes()
    {
        var b = new ScenarioPlanToBlueprintBuilder().Build(Plan(), Catalog());
        b = b with { Rules = [b.Rules[0] with { Conditions = JsonSerializer.SerializeToElement(new { kind = "execute", code = "anything" }) }] };
        Assert.False(Pipeline().Validate(b).IsValid);
    }

    [Theory]
    [InlineData("rules")]
    [InlineData("shocks")]
    public async Task Section_service_binds_generated_references_to_unchanged_professor_objective_ids(string section)
    {
        var current = new ScenarioPlanToBlueprintBuilder().Build(Plan(), Catalog());
        current = current with { LearningObjectives = [new("professor-objective", "Explain demand shifts")],
            Rules = current.Rules.Select(x => x with { LearningObjectiveCodes = new[] { "professor-objective" } }).ToArray(),
            ShockPool = current.ShockPool.Select(x => x with { LearningObjectiveCodes = new[] { "professor-objective" } }).ToArray() };
        var provider = new BlockingProvider(); provider.Release.TrySetResult();
        var service = new HostedScenarioAuthoringService(new FixedProvider(provider), new ModelRecommendationService(), new FixedCatalog(Catalog()),
            new ScenarioPlanToBlueprintBuilder(), Pipeline(), new ScenarioSemanticValidator());
        var result = await service.ReviseAsync(current, section, "Clarify demand shift", current.ModelIdentifier, current.ModelVersion, 1, default);
        Assert.True(result.Validation.IsValid, string.Join("; ", result.Validation.Blockers.Select(x => x.Message)));
        Assert.Equal("professor-objective", result.ProposedBlueprint.LearningObjectives[0].Code);
    }
    private sealed class FixedProvider(IAiScenarioProvider provider) : IAiScenarioProviderRegistry
    { public IAiScenarioProvider GetConfiguredProvider() => provider; }

    [Fact]
    public async Task Concurrency_limit_rejects_duplicate_in_flight_cost_and_releases_slot()
    {
        using var gate = new AiProviderExecutionGate(Options.Create(new AiGenerationOptions { MaxConcurrentRequests = 1 }));
        var provider = new BlockingProvider();
        var limited = gate.Wrap(provider);
        var request = Request();
        var first = limited.GeneratePlanAsync(request, default);
        await provider.Started.Task;
        var ex = await Assert.ThrowsAsync<AiProviderException>(() => limited.GeneratePlanAsync(request, default));
        Assert.Equal(AiProviderErrorKind.QuotaExceeded, ex.Kind);
        provider.Release.TrySetResult();
        await first;
        await limited.GeneratePlanAsync(request, default);
    }

    public static AiScenarioGenerationRequest Request()
    {
        var c = Catalog();
        return new(c.ModelIdentifier, c.ModelVersion, "Demand shift", c.Roles.ToArray(), c.Actions.ToArray(), c.ShockTypes.ToArray(),
            c.StateVariables.ToArray(), c.AssessmentDimensions!.ToArray(), 4, null, null, null, null);
    }
    private sealed class BlockingProvider : IAiScenarioProvider
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string ProviderId => "test";
        public bool IsConfigured => true;
        public async Task<AiScenarioGenerationResponse> GeneratePlanAsync(AiScenarioGenerationRequest r, CancellationToken ct)
        { Started.TrySetResult(); await Release.Task.WaitAsync(ct); return new(Plan(), new("test", "test", true, null, null, null, TimeSpan.Zero)); }
        public Task<AiScenarioGenerationResponse> ReviseScenarioSectionAsync(AiScenarioSectionRequest r, CancellationToken ct) => GeneratePlanAsync(r.CatalogContext, ct);
        public Task<AiProviderCapabilities> GetCapabilitiesAsync(CancellationToken ct) => Task.FromResult(new AiProviderCapabilities("test", true, true, true));
    }
}
