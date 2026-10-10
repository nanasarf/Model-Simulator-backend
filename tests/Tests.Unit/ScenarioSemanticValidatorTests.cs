using System.Text.Json;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Simulations.Core.Authoring;

namespace Tests.Unit;

public sealed class ScenarioSemanticValidatorTests
{
    private readonly ScenarioSemanticValidator sut = new();

    private static ScenarioBlueprint MinimalBlueprint(
        string simulationType = "CompetitiveMarket",
        IReadOnlyList<ShockBlueprint>? shocks = null,
        AssessmentRubricBlueprint? rubric = null,
        IReadOnlyList<RuleBlueprint>? rules = null,
        int decisionCount = 2)
    {
        var objectives = new List<LearningObjectiveBlueprint> { new("OBJ_1", "Understand equilibrium") };
        var decisions = Enumerable.Range(1, decisionCount)
            .Select(i => new DecisionBlueprint($"ACTION_{i}", $"Action {i}", "desc", ["BUYER"], "CAP", ["Decision"], ["Mild"]))
            .ToList();
        return new ScenarioBlueprint("1.0", "Title", "Summary", "Briefing", simulationType, "Economics.CompetitiveMarket", "1.0.0",
            4, objectives, [], decisions, rules ?? [], null, shocks ?? [], rubric, null);
    }

    [Fact]
    public void Flags_unreferenced_objective_as_warning()
    {
        var report = sut.Validate(MinimalBlueprint(rubric: new AssessmentRubricBlueprint("1.0", [new("DIM", "d", 100m)])));
        Assert.Contains(report.Warnings, w => w.Code == "semantic.objective_unreferenced");
    }

    [Fact]
    public void Flags_missing_rubric_as_pedagogical_warning_when_objectives_exist()
    {
        var report = sut.Validate(MinimalBlueprint(rubric: null));
        Assert.Contains(report.Warnings, b => b.Code == "semantic.no_assessment");
    }

    [Fact]
    public void Flags_single_decision_as_warning()
    {
        var report = sut.Validate(MinimalBlueprint(decisionCount: 1, rubric: new AssessmentRubricBlueprint("1.0", [new("DIM", "d", 100m)])));
        Assert.Contains(report.Warnings, w => w.Code == "semantic.single_decision");
    }

    [Fact]
    public void Flags_macro_shock_in_market_scenario_as_blocker()
    {
        var shock = new ShockBlueprint("S1", "T", "s", "e", "demand_slump", "Moderate", JsonSerializer.SerializeToElement(new { }), null, []);
        var report = sut.Validate(MinimalBlueprint(shocks: [shock], rubric: new AssessmentRubricBlueprint("1.0", [new("DIM", "d", 100m)])));
        Assert.Contains(report.Blockers, b => b.Code == "semantic.shock_model_mismatch");
    }
}
