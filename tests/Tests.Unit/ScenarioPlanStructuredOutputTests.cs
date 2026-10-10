using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Infrastructure.Ai;

namespace Tests.Unit;

public sealed class ScenarioPlanStructuredOutputTests
{
    private static string JsonPlan()
    {
        var json = JsonSerializer.SerializeToNode(HostedAuthoringHardeningTests.Plan(), new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
        json.Remove("schemaVersion");
        return json.ToJsonString();
    }
    [Theory]
    [InlineData("unknown", "extra")]
    [InlineData("schemaVersion", "9.0")]
    [InlineData("modelVersion", "9.0")]
    public void Closed_schema_rejects_extra_and_authority_fields(string field, string value)
    {
        var json = JsonNode.Parse(JsonPlan())!.AsObject(); json[field] = value;
        var ex = Assert.Throws<AiProviderException>(() => ScenarioPlanStructuredOutput.Parse(json.ToJsonString(), HostedAuthoringHardeningTests.Request()));
        Assert.Equal(AiProviderErrorKind.InvalidOutput, ex.Kind);
        Assert.Contains(ex.Diagnostics, x => x.Path == field);
    }
    [Theory]
    [InlineData("title")]
    [InlineData("suggestedRounds")]
    [InlineData("shockIntensity")]
    [InlineData("economicMechanism")]
    public void Closed_schema_rejects_missing_required_fields(string field)
    {
        var json = JsonNode.Parse(JsonPlan())!.AsObject(); json.Remove(field);
        Assert.Throws<AiProviderException>(() => ScenarioPlanStructuredOutput.Parse(json.ToJsonString(), HostedAuthoringHardeningTests.Request()));
    }
    [Fact]
    public void Duplicate_json_fields_are_rejected()
    {
        var json = JsonPlan().Replace("{", "{\"title\":\"duplicate\",", StringComparison.Ordinal);
        Assert.Throws<AiProviderException>(() => ScenarioPlanStructuredOutput.Parse(json, HostedAuthoringHardeningTests.Request()));
    }
    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void Out_of_bounds_rounds_are_not_silently_clamped(int rounds)
    {
        var json = JsonNode.Parse(JsonPlan())!.AsObject(); json["suggestedRounds"] = rounds;
        Assert.Throws<AiProviderException>(() => ScenarioPlanStructuredOutput.Parse(json.ToJsonString(), HostedAuthoringHardeningTests.Request()));
    }
    [Fact]
    public async Task Provider_sends_strict_catalog_enums_and_never_sends_identity_or_secret_in_prompt()
    {
        var handler = new CaptureHandler(JsonPlan());
        var provider = Provider(handler);
        var result = await provider.GeneratePlanAsync(HostedAuthoringHardeningTests.Request(), default);
        using var body = JsonDocument.Parse(handler.Body!);
        var format = body.RootElement.GetProperty("response_format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        Assert.True(format.GetProperty("json_schema").GetProperty("strict").GetBoolean());
        Assert.False(format.GetProperty("json_schema").GetProperty("schema").GetProperty("additionalProperties").GetBoolean());
        Assert.DoesNotContain("secret-test-key", handler.Body!);
        Assert.DoesNotContain("userId", handler.Body!);
        Assert.Equal("1.0", result.Plan.SchemaVersion);
    }
    [Fact]
    public async Task Timeout_in_response_body_is_classified_and_cancellation_is_honored()
    {
        var provider = Provider(new SlowHandler());
        var ex = await Assert.ThrowsAsync<AiProviderException>(() => provider.GeneratePlanAsync(HostedAuthoringHardeningTests.Request(), default));
        Assert.Equal(AiProviderErrorKind.Timeout, ex.Kind);
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.GeneratePlanAsync(HostedAuthoringHardeningTests.Request(), cancel.Token));
    }

    [Fact]
    public async Task Section_request_sends_only_selected_section_context()
    {
        var handler = new CaptureHandler(JsonPlan());
        var provider = Provider(handler);
        var selected = JsonSerializer.SerializeToElement(new { title = "Selected overview" });
        await provider.ReviseScenarioSectionAsync(new(HostedAuthoringHardeningTests.Request(), "overview", "Clarify overview", selected), default);
        using var body = JsonDocument.Parse(handler.Body!);
        var userText = body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
        using var user = JsonDocument.Parse(userText);
        Assert.Equal("overview", user.RootElement.GetProperty("section").GetString());
        Assert.Equal("Selected overview", user.RootElement.GetProperty("currentSection").GetProperty("title").GetString());
        Assert.False(user.RootElement.TryGetProperty("blueprint", out _));
        Assert.False(user.RootElement.TryGetProperty("roles", out _));
    }
    private static GroqScenarioProvider Provider(HttpMessageHandler handler) => new(
        new HttpClient(handler) { BaseAddress = new Uri("https://fake.test/") },
        Options.Create(new GroqOptions { ApiKey = "secret-test-key" }),
        Options.Create(new AiGenerationOptions { Provider = "groq", Model = "test-model", TimeoutSeconds = 1 }),
        NullLogger<GroqScenarioProvider>.Instance);
    private sealed class CaptureHandler(string plan) : HttpMessageHandler
    {
        public string? Body { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { finish_reason = "stop", message = new { content = plan } } } }) };
        }
    }
    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        { await Task.Delay(TimeSpan.FromSeconds(10), ct); return new(HttpStatusCode.OK); }
    }
}
