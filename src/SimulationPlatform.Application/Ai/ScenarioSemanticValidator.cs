using SimulationPlatform.Simulations.Core.Authoring;
using SimulationPlatform.Domain.Authoring;
using System.Text.Json;

namespace SimulationPlatform.Application.Ai;

/// <summary>
/// Independent semantic-quality assessment layer, separate from <see cref="ScenarioBlueprintValidator"/>'s
/// structural checks. This is a bounded, rule-based heuristic check - not an LLM judgment, and not claimed to
/// be infallible. Findings are split into blockers (a concrete invariant is violated) and warnings
/// (educational quality is uncertain and should be reviewed by the professor).
/// </summary>
public interface IScenarioSemanticValidator
{
    ScenarioSemanticValidationReport Validate(ScenarioBlueprint blueprint, string? teachingPrompt = null);
}

public sealed class ScenarioSemanticValidator : IScenarioSemanticValidator
{
    public ScenarioSemanticValidationReport Validate(ScenarioBlueprint blueprint, string? teachingPrompt = null)
    {
        var blockers = new List<ScenarioSemanticIssue>();
        var warnings = new List<ScenarioSemanticIssue>();

        // Objectives should be referenced by at least one rule or shock, otherwise they are unassessed.
        var objectiveCodes = blueprint.LearningObjectives.Select(o => o.Code).ToHashSet();
        var referenced = blueprint.Rules.SelectMany(r => r.LearningObjectiveCodes)
            .Concat(blueprint.ShockPool.SelectMany(s => s.LearningObjectiveCodes))
            .ToHashSet();
        foreach (var code in objectiveCodes.Except(referenced))
            warnings.Add(new ScenarioSemanticIssue("semantic.objective_unreferenced",
                $"Learning objective '{code}' is not referenced by any rule or shock; it may not be reinforced during play.",
                "learningObjectives", "Warning"));

        // Decisions should create a meaningful tradeoff: more than one decision/action overall, unless the
        // scenario is intentionally a single-decision tutorial (warning, not a blocker).
        if (blueprint.Decisions.Count <= 1)
            warnings.Add(new ScenarioSemanticIssue("semantic.single_decision",
                "Scenario offers at most one decision; there may be no meaningful tradeoff for students to reason about.",
                "decisions", "Warning"));

        // Rubric should evaluate the stated objectives: if there are objectives but no rubric, that's a blocker
        // because the proposal would be unassessable, not merely imperfect.
        if (blueprint.LearningObjectives.Count > 0 && (blueprint.AssessmentRubric is null || blueprint.AssessmentRubric.Dimensions.Count == 0))
            warnings.Add(new ScenarioSemanticIssue("semantic.no_assessment",
                "Scenario defines learning objectives but no assessment rubric dimensions to evaluate them.",
                "assessmentRubric", "Warning"));

        // Shock/model coherence: for macro scenarios, shocks should be shock *types* known to the macro model
        // (supply/demand/confidence), never market-only shock types, and vice versa. This is a structural
        // sanity check layered on top of the catalog check already performed elsewhere; here we additionally
        // document directional assumptions so professors understand what the shock is claimed to do.
        if (blueprint.SimulationType == "Macroeconomics")
        {
            foreach (var shock in blueprint.ShockPool.Where(s => s.Type is "demand_shock" or "supply_shock"))
                blockers.Add(new ScenarioSemanticIssue("semantic.shock_model_mismatch",
                    $"Shock '{shock.Code}' uses a competitive-market shock type ('{shock.Type}') inside a macroeconomics scenario.",
                    "shockPool", "Blocker"));
            foreach (var shock in blueprint.ShockPool)
                if (string.IsNullOrWhiteSpace(shock.InstructorExplanation))
                    warnings.Add(new ScenarioSemanticIssue("semantic.shock_assumption_undocumented",
                        $"Shock '{shock.Code}' does not document its directional assumptions for the instructor.",
                        "shockPool", "Warning"));
        }
        else if (blueprint.SimulationType == "CompetitiveMarket")
        {
            foreach (var shock in blueprint.ShockPool.Where(s => s.Type is not ("demand_shock" or "supply_shock")))
                blockers.Add(new ScenarioSemanticIssue("semantic.shock_model_mismatch",
                    $"Shock '{shock.Code}' uses a macroeconomics shock type ('{shock.Type}') inside a competitive-market scenario.",
                    "shockPool", "Blocker"));
            // Movement-along-curve vs shift-of-curve distinction: a shock on "price" alone (rather than demand/supply
            // parameters) usually represents movement along a curve, which is a common authoring mistake for a
            // scenario meant to teach curve shifts. Flag it as a warning for professor review.
            foreach (var shock in blueprint.ShockPool)
                if (shock.Title.Contains("price", StringComparison.OrdinalIgnoreCase) && shock.Type is "demand_shock" or "supply_shock")
                    warnings.Add(new ScenarioSemanticIssue("semantic.movement_vs_shift_ambiguous",
                        $"Shock '{shock.Code}' is titled around price changes; confirm it represents a curve shift and not mere movement along the existing curve.",
                        "shockPool", "Warning"));
        }

        var goal = string.Join(" ", blueprint.LearningObjectives.Select(x => x.Description)).ToLowerInvariant();
        if (blueprint.ModelIdentifier == "Economics.CompetitiveMarket" && blueprint.StartingWorld is { ValueKind: System.Text.Json.JsonValueKind.Object } world &&
            world.TryGetProperty("policy", out var policy) && policy.ValueKind == System.Text.Json.JsonValueKind.String && policy.GetString() != "None")
            warnings.Add(new("semantic.market_policy_limitations", "This finite-order model clamps control prices without complete shortage rationing, and tax-incidence shares are not a textbook elasticity calculation. Review these assumptions before approval.", "startingWorld", "Warning"));
        if ((goal.Contains("demand shift") || goal.Contains("income")) && blueprint.ModelIdentifier == "Economics.CompetitiveMarket" && !blueprint.ShockPool.Any(x => x.Type == "demand_shock"))
            warnings.Add(new("semantic.demand_shift_missing", "The stated demand-shift goal has no scheduled demand shock; changing price alone is movement along a curve.", "shockPool", "Warning"));
        if (goal.Contains("stagflation") && (!blueprint.ShockPool.Any(x => x.Type == "supply_disruption") ||
            !blueprint.Decisions.Any(x => x.Code == "SET_MONETARY_POLICY") || !blueprint.Decisions.Any(x => x.Code == "SET_FISCAL_POLICY")))
            warnings.Add(new("semantic.policy_tradeoff_missing", "Review whether supply disruption and competing monetary/fiscal responses support the stagflation objective.", "decisions", "Warning"));
        foreach (var objective in blueprint.LearningObjectives)
            if (blueprint.AssessmentRubric?.Dimensions.Any(x => x.Description.Contains(objective.Description, StringComparison.OrdinalIgnoreCase)) != true)
                warnings.Add(new("semantic.assessment_alignment_review", "Review rubric alignment with this learning objective.", $"learningObjectives/{objective.Code}", "Warning"));
        var texts = new List<EconomicText> { new("overview", $"{blueprint.Title} {blueprint.Summary} {blueprint.StudentBriefing}"),
            new("instructorNotes", blueprint.InstructorNotes ?? "") };
        texts.AddRange(blueprint.LearningObjectives.Select(x => new EconomicText($"learningObjectives/{x.Code}", x.Description)));
        texts.AddRange(blueprint.Roles.Select(x => new EconomicText($"roles/{x.Code}", x.Description)));
        texts.AddRange(blueprint.Decisions.Select(x => new EconomicText($"decisions/{x.Code}", x.Description)));
        texts.AddRange(blueprint.Rules.Select(x => new EconomicText($"rules/{x.Id}", $"{x.Description} {x.Explanation}")));
        texts.AddRange(blueprint.ShockPool.Select(x => new EconomicText($"shockPool/{x.Code}", $"{x.StudentFacingDescription} {x.InstructorExplanation}")));
        texts.AddRange(blueprint.AssessmentRubric?.Dimensions.Select(x => new EconomicText($"assessmentRubric/{x.Code}", x.Description)) ?? []);
        var worldFacts = blueprint.StartingWorld;
        decimal? Number(string name) => worldFacts is { ValueKind: JsonValueKind.Object } w && w.TryGetProperty(name, out var n) && n.ValueKind == JsonValueKind.Number && n.TryGetDecimal(out var v) ? v : null;
        string? policyName = worldFacts is { ValueKind: JsonValueKind.Object } w2 && w2.TryGetProperty("policy", out var p2) && p2.ValueKind == JsonValueKind.String ? p2.GetString() : null;
        decimal? referencePrice = Number("demandSlope") is > 0 && Number("supplySlope") is > 0 &&
            Number("demandIntercept") / Number("demandSlope") > Number("supplyIntercept") / Number("supplySlope")
            ? (Number("demandIntercept") / Number("demandSlope") + Number("supplyIntercept") / Number("supplySlope")) / 2 : null;
        var findings = new EconomicSemanticReview().Review(new(blueprint.ModelIdentifier, teachingPrompt, texts,
            blueprint.ShockPool.Select(x => new EconomicShock($"shockPool/{x.Code}", x.Type,
                x.Effects.ValueKind == JsonValueKind.Object && x.Effects.TryGetProperty("direction", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : "unknown", x.Severity)).ToArray(),
            blueprint.Decisions.Select(x => x.Code).ToArray(), policyName, referencePrice, Number("priceCeiling"), Number("priceFloor"),
            Number("unitTax") is > 0 || Number("unitSubsidy") is > 0));
        warnings.AddRange(findings.Select(x => new ScenarioSemanticIssue(x.Code, x.Message, x.Path, "Warning")));
        return new ScenarioSemanticValidationReport(blockers, warnings);
    }
}
