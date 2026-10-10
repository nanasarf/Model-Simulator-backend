using SimulationPlatform.Application.Ai;

namespace Tests.Unit;

public sealed class ModelRecommendationServiceTests
{
    private readonly ModelRecommendationService sut = new();

    [Fact]
    public void Recommends_macro_model_for_stagflation_prompt()
    {
        var result = sut.Recommend("Teach students stagflation and the tradeoffs facing a central bank after a negative supply shock.");
        Assert.Equal("Economics.ShortRunMacro", result.ModelIdentifier);
    }

    [Fact]
    public void Recommends_market_model_for_demand_curve_prompt()
    {
        var result = sut.Recommend("Teach students how an increase in consumer income shifts demand and affects equilibrium.");
        Assert.Equal("Economics.CompetitiveMarket", result.ModelIdentifier);
    }

    [Fact]
    public void Recommendation_is_advisory_and_never_throws_on_empty_prompt()
    {
        var result = sut.Recommend("");
        Assert.Equal(ModelRecommendationConfidence.Low, result.Confidence);
    }
}
