using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Infrastructure.Ai;

namespace Tests.Unit;

public sealed class GroqScenarioProviderTests
{
    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }

    private static GroqScenarioProvider CreateProvider(HttpStatusCode status, string completionJsonContent, int timeoutSeconds = 20)
    {
        var envelope = $$"""
        { "choices": [ { "message": { "role": "assistant", "content": {{System.Text.Json.JsonSerializer.Serialize(completionJsonContent)}} } } ], "usage": { "prompt_tokens": 10, "completion_tokens": 20 } }
        """;
        var httpClient = new HttpClient(new FakeHandler(status, envelope)) { BaseAddress = new Uri("https://fake-groq.test/") };
        var groqOptions = Options.Create(new GroqOptions { ApiKey = "test-key", BaseUrl = "https://fake-groq.test/" });
        var generationOptions = Options.Create(new AiGenerationOptions { Enabled = true, Provider = "groq", Model = "test-model", TimeoutSeconds = timeoutSeconds, MaxOutputTokens = 1000 });
        return new GroqScenarioProvider(httpClient, groqOptions, generationOptions, NullLogger<GroqScenarioProvider>.Instance);
    }

    private static AiScenarioGenerationRequest Request() => new(
        ModelIdentifier: "Economics.CompetitiveMarket",
        ModelVersion: "1.0.0",
        ProfessorPrompt: "Teach demand shifts.",
        AllowedRoleCodes: ["BUYER", "SELLER"],
        AllowedActionCodes: ["SUBMIT_BUYER_BID", "SUBMIT_SELLER_ASK"],
        AllowedShockCodes: ["demand_shock", "supply_shock"],
        AllowedStateVariables: ["price", "quantity"],
        AllowedRubricDimensions: ["EquilibriumReasoning"],
        DesiredRounds: 3, Complexity: null, LearningLevel: null, ClassSize: null, InstructionalConstraints: null);

    [Fact]
    public async Task GeneratePlanAsync_parses_valid_structured_output()
    {
        var validPlanJson = """{"title":"T","overview":"O","teachingObjectives":["obj"],"pedagogicalEmphasis":"p","suggestedRounds":3,"roleCodes":["BUYER"],"actionCodes":["SUBMIT_BUYER_BID"],"shockCodes":["demand_shock"],"focusVariables":["price"],"rubricEmphasisCodes":["EquilibriumReasoning"],"instructorExplanation":"e","shockIntensity":"Moderate","economicMechanism":"DemandIncrease"}""";
        var provider = CreateProvider(HttpStatusCode.OK, validPlanJson);

        var result = await provider.GeneratePlanAsync(Request(), CancellationToken.None);

        Assert.Equal("T", result.Plan.Title);
        Assert.Equal("groq", result.Metadata.Provider);
        Assert.Equal(10, result.Metadata.PromptTokens);
    }

    [Fact]
    public async Task GeneratePlanAsync_rejects_malformed_json()
    {
        var provider = CreateProvider(HttpStatusCode.OK, "not json at all {{{");
        var ex = await Assert.ThrowsAsync<AiProviderException>(() => provider.GeneratePlanAsync(Request(), CancellationToken.None));
        Assert.Equal(AiProviderErrorKind.InvalidOutput, ex.Kind);
    }

    [Fact]
    public async Task GeneratePlanAsync_rejects_output_selecting_only_unsupported_roles()
    {
        var badPlanJson = """{"title":"T","overview":"O","teachingObjectives":["obj"],"pedagogicalEmphasis":"p","suggestedRounds":3,"roleCodes":["NOT_A_ROLE"],"actionCodes":["SUBMIT_BUYER_BID"],"shockCodes":[],"focusVariables":[],"rubricEmphasisCodes":[],"instructorExplanation":null}""";
        var provider = CreateProvider(HttpStatusCode.OK, badPlanJson);
        var ex = await Assert.ThrowsAsync<AiProviderException>(() => provider.GeneratePlanAsync(Request(), CancellationToken.None));
        Assert.Equal(AiProviderErrorKind.InvalidOutput, ex.Kind);
    }

    [Fact]
    public async Task GeneratePlanAsync_maps_429_to_quota_exceeded()
    {
        var provider = CreateProvider(HttpStatusCode.TooManyRequests, "{}");
        var ex = await Assert.ThrowsAsync<AiProviderException>(() => provider.GeneratePlanAsync(Request(), CancellationToken.None));
        Assert.Equal(AiProviderErrorKind.QuotaExceeded, ex.Kind);
    }

    [Fact]
    public void IsConfigured_false_when_api_key_missing()
    {
        var httpClient = new HttpClient(new FakeHandler(HttpStatusCode.OK, "{}"));
        var groqOptions = Options.Create(new GroqOptions { ApiKey = null });
        var generationOptions = Options.Create(new AiGenerationOptions { Enabled = true, Provider = "groq", Model = "m" });
        var provider = new GroqScenarioProvider(httpClient, groqOptions, generationOptions, NullLogger<GroqScenarioProvider>.Instance);
        Assert.False(provider.IsConfigured);
    }
}
