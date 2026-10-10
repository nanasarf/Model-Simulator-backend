namespace SimulationPlatform.Application.Ai;

/// <summary>
/// Advisory keyword-based model recommendation. Never silently overrides a professor-selected model/version;
/// callers only consult this when the client omitted an explicit model.
/// </summary>
public interface IModelRecommendationService
{
    ModelRecommendation Recommend(string professorPrompt);
}

public sealed class ModelRecommendationService : IModelRecommendationService
{
    private static readonly string[] MacroKeywords =
    [
        "stagflation", "inflation", "unemployment", "central bank", "monetary policy", "fiscal policy",
        "interest rate", "recession", "supply shock", "output gap", "gdp", "macroeconom"
    ];

    private static readonly string[] MarketKeywords =
    [
        "demand curve", "supply curve", "equilibrium", "price ceiling", "price floor", "shortage", "surplus",
        "elasticity", "tax incidence", "consumer surplus", "producer surplus", "market", "buyer", "seller",
        "consumer income", "demand shift", "production costs"
    ];

    public ModelRecommendation Recommend(string professorPrompt)
    {
        var text = (professorPrompt ?? string.Empty).ToLowerInvariant();
        var macroHits = MacroKeywords.Count(k => text.Contains(k, StringComparison.Ordinal));
        var marketHits = MarketKeywords.Count(k => text.Contains(k, StringComparison.Ordinal));

        if (macroHits == 0 && marketHits == 0)
            return new ModelRecommendation("Economics.CompetitiveMarket", "1.0.0", ModelRecommendationConfidence.Low,
                "No strong keyword signal found; defaulting to the introductory competitive-market model.");

        if (macroHits > marketHits)
            return new ModelRecommendation("Economics.ShortRunMacro", "1.0.0",
                macroHits >= 2 ? ModelRecommendationConfidence.High : ModelRecommendationConfidence.Medium,
                $"Prompt contains macroeconomic signals ({macroHits} matched keyword(s)).");

        return new ModelRecommendation("Economics.CompetitiveMarket", "1.0.0",
            marketHits >= 2 ? ModelRecommendationConfidence.High : ModelRecommendationConfidence.Medium,
            $"Prompt contains market-structure signals ({marketHits} matched keyword(s)).");
    }
}
