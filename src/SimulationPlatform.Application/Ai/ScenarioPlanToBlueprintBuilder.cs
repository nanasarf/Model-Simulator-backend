using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SimulationPlatform.Simulations.Core.Authoring;

namespace SimulationPlatform.Application.Ai;

public interface IScenarioPlanToBlueprintBuilder
{
    ScenarioBlueprint Build(ScenarioPlan plan, AuthoringCatalog catalog);
}

/// <summary>Exact-version bounded construction. Rules authorize decisions; model physics implements economics.</summary>
public sealed class ScenarioPlanToBlueprintBuilder : IScenarioPlanToBlueprintBuilder
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Dictionary<string, (string Capability, string[] Roles)> Actions = new(StringComparer.Ordinal)
    {
        ["SET_FISCAL_POLICY"] = ("MACRO_SET_FISCAL_POLICY", ["GOVERNMENT"]),
        ["SET_MONETARY_POLICY"] = ("MACRO_SET_MONETARY_POLICY", ["CENTRAL_BANK"]),
        ["SET_BUSINESS_STRATEGY"] = ("MACRO_SET_BUSINESS_STRATEGY", ["BUSINESS"]),
        ["SET_HOUSEHOLD_LABOR_STANCE"] = ("MACRO_SET_HOUSEHOLD_LABOR_STANCE", ["HOUSEHOLD_LABOR"]),
        ["SUBMIT_DIRECTIONAL_PREDICTION"] = ("MACRO_SUBMIT_PREDICTION", ["GOVERNMENT", "CENTRAL_BANK", "BUSINESS", "HOUSEHOLD_LABOR"]),
        ["SUBMIT_BUYER_BID"] = ("MARKET_SUBMIT_BID", ["BUYER"]),
        ["SUBMIT_SELLER_ASK"] = ("MARKET_SUBMIT_ASK", ["SELLER"]),
        ["SUBMIT_MARKET_PREDICTION"] = ("MARKET_SUBMIT_PREDICTION", ["BUYER", "SELLER", "GOVERNMENT"])
    };

    public ScenarioBlueprint Build(ScenarioPlan plan, AuthoringCatalog catalog)
    {
        ScenarioPlanValidator.EnsureValid(plan, catalog);
        var macro = catalog.ModelIdentifier == "Economics.ShortRunMacro";
        var objectives = plan.TeachingObjectives.Select((text, i) => new LearningObjectiveBlueprint($"OBJ_{i + 1}", text)).ToArray();
        var objectiveCodes = objectives.Select(x => x.Code).ToArray();
        var roleCodes = plan.RoleCodes.Order(StringComparer.Ordinal).ToArray();
        var actions = plan.ActionCodes.Order(StringComparer.Ordinal).ToArray();
        var explanation = plan.EconomicMechanism == "DemandIncrease" &&
            !string.Join(" ", plan.TeachingObjectives.Append(plan.Overview)).Contains("income", StringComparison.OrdinalIgnoreCase)
            ? "Demand shifts right; compare equilibrium price and quantity before and after the scheduled shift."
            : Explain(plan.EconomicMechanism);
        var roles = roleCodes.Select(code => new RoleBlueprint(code, Display(code), explanation,
            [plan.PedagogicalEmphasis], actions.Where(a => Actions[a].Roles.Contains(code)).ToArray(),
            plan.FocusVariables.Where(x => catalog.Indicators?.Contains(x) == true).Order(StringComparer.Ordinal).ToArray(), 1, 6)).ToArray();
        var decisions = actions.Select(code => new DecisionBlueprint(code, Display(code), explanation,
            roleCodes.Where(Actions[code].Roles.Contains).ToArray(), Actions[code].Capability,
            ["Decision"], macro ? ["Mild", "Moderate", "Strong"] : [])).ToArray();
        var ruleGuidance = $"{explanation} {plan.InstructorExplanation} Teaching emphasis: {plan.PedagogicalEmphasis}";
        var rules = actions.Select(code => new RuleBlueprint(StableId(catalog, code), $"Allow_{code}", ruleGuidance,
            code, Element(new { kind = "exists", fact = "action.code" }),
            Element(new { effect = "Allow", mechanism = plan.EconomicMechanism, observations = plan.FocusVariables }),
            $"Allow the catalog action; {ruleGuidance} Economic effects are supplied by the deterministic model, not rule code.", objectiveCodes)).ToArray();
        var shocks = plan.ShockCodes.Order(StringComparer.Ordinal).Select((code, i) => new ShockBlueprint(
            $"SHOCK_{i + 1}", Display(code), explanation, explanation, code, plan.ShockIntensity,
            Element(new { direction = Direction(plan.EconomicMechanism, code), mechanism = plan.EconomicMechanism }),
            Math.Min(plan.SuggestedRounds, 2), objectiveCodes)).ToArray();
        var world = macro
            ? Element(new { outputIndex = 100m, potentialOutputIndex = 100m, inflation = 2m,
                unemployment = 5m, policyRate = 3m, debtToOutput = 55m })
            : MarketWorld(plan);
        var rubric = new AssessmentRubricBlueprint("1.0", plan.RubricEmphasisCodes.Order(StringComparer.Ordinal)
            .Select(code => new AssessmentDimensionBlueprint(code,
                $"Assess {Display(code)}: {string.Join("; ", plan.TeachingObjectives)}", 100m)).ToArray());
        return new("1.0", plan.Title, plan.Overview, $"{plan.Overview} {explanation}",
            macro ? "Macroeconomics" : "CompetitiveMarket", catalog.ModelIdentifier, catalog.ModelVersion,
            plan.SuggestedRounds, objectives, roles, decisions, rules, world, shocks, rubric,
            $"{plan.InstructorExplanation}\n{plan.PedagogicalEmphasis}\n{explanation}");
    }

    private static JsonElement MarketWorld(ScenarioPlan plan)
    {
        var tax = plan.EconomicMechanism == "TaxIncidence";
        var ceiling = plan.EconomicMechanism == "PriceCeiling";
        var floor = plan.EconomicMechanism == "PriceFloor";
        // Overlapping reservation-price schedules leave marginal trades unmatched, so curve shifts
        // change both price and quantity rather than merely moving the price of a saturated market.
        return Element(new { demandIntercept = tax ? 40m : 80m, supplyIntercept = 40m,
            demandSlope = tax ? 0.5m : 1m, supplySlope = 1m,
            priceCeiling = ceiling ? 45m : 0m, priceFloor = floor ? 75m : 0m,
            unitTax = tax ? 10m : 0m, unitSubsidy = 0m,
            policy = ceiling ? "PriceCeiling" : floor ? "PriceFloor" : tax ? "PerUnitTax" : "None",
            buyerCount = 20, sellerCount = 20, unitsPerBuyer = 1, unitsPerSeller = 1,
            maximumRounds = plan.SuggestedRounds });
    }
    private static string Direction(string mechanism, string shock) => mechanism switch
    {
        "DemandDecrease" or "SupplyDecrease" or "NegativeSupplyShock" or "DemandSlump" or "ConfidenceCrisis" => "decrease",
        _ => shock is "supply_disruption" or "demand_slump" or "confidence_crisis" ? "decrease" : "increase"
    };
    private static string Explain(string mechanism) => mechanism switch
    {
        "DemandIncrease" => "Assume a normal good: higher consumer income shifts demand right; compare equilibrium price and quantity before and after the scheduled shift.",
        "DemandDecrease" => "Demand shifts left; compare equilibrium price and traded quantity with baseline.",
        "SupplyDecrease" => "Higher production costs shift supply left; predict a higher price and lower equilibrium quantity.",
        "SupplyIncrease" => "Supply shifts right; predict a lower price and higher equilibrium quantity.",
        "NegativeSupplyShock" => "A supply disruption creates inflation pressure and reduces output/employment; compare monetary and fiscal responses and their tradeoffs.",
        "PriceCeiling" => "The ceiling is below the baseline clearing price. Discuss theoretical shortages alongside the finite-order model: this version clamps trade prices and does not enforce seller rationing at the ceiling.",
        "PriceFloor" => "A price floor above equilibrium constrains trade; discuss surplus and unrealized gains from trade.",
        "TaxIncidence" => "Apply a per-unit tax and compare the tax wedge and traded quantity. Review finite-order clearing assumptions; unequal configuration slopes do not establish textbook elasticity-based tax-incidence shares in this version.",
        "DemandBoom" => "Demand pressure increases output and inflation; compare stabilization choices.",
        "DemandSlump" => "Demand pressure falls; compare output, unemployment and stabilization policy.",
        "ProductivityBoost" => "Productivity improves supply conditions; compare inflation, potential output and employment.",
        "ConfidenceCrisis" => "Confidence falls and weakens demand; compare policy and business responses.",
        _ => "Compare the selected decisions, scheduled shocks and observed indicators against the stated learning objectives."
    };
    private static string StableId(AuthoringCatalog catalog, string action) =>
        new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{catalog.ModelIdentifier}:{catalog.ModelVersion}:{action}"))[..16]).ToString();
    private static string Display(string code) => code.Replace('_', ' ');
    private static JsonElement Element<T>(T value) => JsonSerializer.SerializeToElement(value, Json);
}
