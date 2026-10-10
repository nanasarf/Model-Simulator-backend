using System.Text.Json;
using SimulationPlatform.Simulations.Core.Authoring;

namespace SimulationPlatform.Application.Ai;

/// <summary>Provider-independent validation. No invented codes are dropped or repaired.</summary>
public static class ScenarioPlanValidator
{
    public static readonly string[] Mechanisms = ["General", "DemandIncrease", "DemandDecrease", "SupplyIncrease",
        "SupplyDecrease", "NegativeSupplyShock", "DemandBoom", "DemandSlump", "ProductivityBoost",
        "ConfidenceCrisis", "PriceCeiling", "PriceFloor", "TaxIncidence"];

    public static ScenarioPlanValidationReport Validate(ScenarioPlan plan, AuthoringCatalog catalog)
    {
        var issues = new List<ScenarioPlanIssue>();
        void Error(string path, string message) => issues.Add(new("ai.plan_invalid", message, path, "Blocker"));
        if (plan.SchemaVersion != "1.0") Error("schemaVersion", "Unsupported plan schema.");
        if (string.IsNullOrWhiteSpace(plan.Title) || plan.Title.Length > 200) Error("title", "Title must contain 1–200 characters.");
        if (string.IsNullOrWhiteSpace(plan.Overview) || plan.Overview.Length > 2000) Error("overview", "Overview must contain 1–2000 characters.");
        if (plan.SuggestedRounds is < 1 or > 20) Error("suggestedRounds", "Rounds must be between 1 and 20.");
        if (plan.TeachingObjectives is null || plan.TeachingObjectives.Count is < 1 or > 8 ||
            plan.TeachingObjectives.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 500))
            Error("teachingObjectives", "Provide 1–8 objectives of at most 500 characters.");
        if (plan.PedagogicalEmphasis is null || plan.PedagogicalEmphasis.Length > 1000 || plan.InstructorExplanation?.Length > 2000)
            Error("pedagogicalEmphasis", "Teaching notes exceed the supported bounds.");
        Check(plan.RoleCodes, catalog.Roles, "roleCodes", true);
        Check(plan.ActionCodes, catalog.Actions, "actionCodes", true);
        Check(plan.ShockCodes, catalog.ShockTypes, "shockCodes", false);
        Check(plan.FocusVariables, catalog.StateVariables, "focusVariables", true);
        Check(plan.RubricEmphasisCodes, catalog.AssessmentDimensions ?? new HashSet<string>(), "rubricEmphasisCodes", true);
        if (plan.ShockIntensity is not ("Mild" or "Moderate" or "Strong")) Error("shockIntensity", "Unsupported shock intensity.");
        if (!Mechanisms.Contains(plan.EconomicMechanism, StringComparer.Ordinal)) Error("economicMechanism", "Unsupported economic mechanism.");
        var macro = catalog.ModelIdentifier == "Economics.ShortRunMacro";
        if (catalog.ModelVersion != "1.0.0" || catalog.ModelIdentifier is not ("Economics.ShortRunMacro" or "Economics.CompetitiveMarket"))
            Error("modelIdentifier", "No deterministic builder exists for this exact model/version.");
        if (macro && plan.EconomicMechanism is "DemandIncrease" or "DemandDecrease" or "SupplyIncrease" or "SupplyDecrease" or "PriceCeiling" or "PriceFloor" or "TaxIncidence")
            Error("economicMechanism", "Market mechanism cannot be used in the macro model.");
        if (!macro && plan.EconomicMechanism is "NegativeSupplyShock" or "DemandBoom" or "DemandSlump" or "ProductivityBoost" or "ConfidenceCrisis")
            Error("economicMechanism", "Macro mechanism cannot be used in the market model.");
        return new(issues.Count == 0, issues, []);

        void Check(IReadOnlyList<string>? codes, IReadOnlySet<string> allowed, string path, bool required)
        {
            if (codes is null || codes.Count > 16 || (required && codes.Count == 0)) { Error(path, "Missing or oversized code list."); return; }
            if (codes.Distinct(StringComparer.Ordinal).Count() != codes.Count) Error(path, "Duplicate codes are not permitted.");
            foreach (var code in codes) if (code is null || !allowed.Contains(code))
                issues.Add(new("ai.unsupported_code", "Selected code is not in the exact catalog.", path, "Blocker"));
        }
    }

    public static void EnsureValid(ScenarioPlan plan, AuthoringCatalog catalog)
    {
        var report = Validate(plan, catalog);
        if (!report.IsValid) throw new AiProviderException(AiProviderErrorKind.InvalidOutput, "ScenarioPlan failed validation.") { Diagnostics = report.Blockers };
    }
}
