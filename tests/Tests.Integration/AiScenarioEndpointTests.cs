using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Infrastructure.Ai;

namespace Tests.Integration;

/// <summary>Fake provider used so these tests never make a real network call to Groq.</summary>
public sealed class FakeAiScenarioProvider : IAiScenarioProvider
{
    public string ProviderId => "fake";
    public bool IsConfigured { get; set; } = true;
    public Func<AiScenarioGenerationRequest, AiScenarioGenerationResponse>? OnGenerate { get; set; }
    public Exception? ThrowOnGenerate { get; set; }
    public Func<AiScenarioSectionRequest, AiScenarioGenerationResponse>? OnRevise { get; set; }

    public Task<AiScenarioGenerationResponse> GeneratePlanAsync(AiScenarioGenerationRequest request, CancellationToken cancellationToken)
    {
        if (ThrowOnGenerate is not null) throw ThrowOnGenerate;
        var response = OnGenerate?.Invoke(request) ?? DefaultResponse(request);
        return Task.FromResult(response);
    }

    public Task<AiScenarioGenerationResponse> ReviseScenarioSectionAsync(AiScenarioSectionRequest request, CancellationToken cancellationToken) =>
        OnRevise is null ? GeneratePlanAsync(request.CatalogContext, cancellationToken) : Task.FromResult(OnRevise(request));
    public Task<AiProviderCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AiProviderCapabilities(ProviderId, IsConfigured, true, true));

    public static AiScenarioGenerationResponse DefaultResponse(AiScenarioGenerationRequest request)
    {
        var plan = new ScenarioPlan(
            SchemaVersion: "1.0",
            Title: "Demand Shift Scenario",
            Overview: "Students explore how rising consumer income shifts demand and changes equilibrium.",
            TeachingObjectives: ["Understand demand shifts", "Explain equilibrium adjustment"],
            PedagogicalEmphasis: "Demand-side reasoning",
            SuggestedRounds: 3,
            RoleCodes: request.AllowedRoleCodes.ToList(),
            ActionCodes: request.AllowedActionCodes.Where(x => x != "SUBMIT_DIRECTIONAL_PREDICTION").ToList(),
            ShockCodes: request.AllowedShockCodes.Take(1).ToList(),
            FocusVariables: request.AllowedStateVariables.Take(2).ToList(),
            RubricEmphasisCodes: request.AllowedRubricDimensions.Take(1).ToList(),
            InstructorExplanation: "Income increase shifts demand rightward.");
        var metadata = new GenerationMetadata("fake", "fake-model", true, 10, 20, null, TimeSpan.FromMilliseconds(5));
        return new AiScenarioGenerationResponse(plan, metadata);
    }
}

public sealed class AiScenarioEndpointTests : IClassFixture<AiScenarioEndpointTests.Factory>
{
    private readonly Factory _factory;
    public AiScenarioEndpointTests(Factory factory) => _factory = factory;

    [Fact]
    public async Task Semantic_welfare_warning_is_distinct_from_structural_validation()
    {
        _factory.FakeProvider.OnGenerate = r => FakeAiScenarioProvider.DefaultResponse(r) with { Plan =
            FakeAiScenarioProvider.DefaultResponse(r).Plan with { Overview = "Higher production costs create deadweight loss.",
                EconomicMechanism = "SupplyDecrease", ShockCodes = ["supply_shock"] } };
        try
        {
            var client = _factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Test-Role", "Instructor");
            var response = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Higher production costs shift supply" });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Empty(body.GetProperty("structuralBlockers").EnumerateArray());
            Assert.Contains(body.GetProperty("semanticWarnings").EnumerateArray(), x => x.GetProperty("code").GetString() == "semantic.ungrounded_deadweight_loss");
        }
        finally { _factory.FakeProvider.OnGenerate = null; }
    }

    [Fact]
    public async Task Equivalent_revision_reports_not_material_after_one_retry_without_false_invalidation()
    {
        var client = _factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Test-Role", "Instructor");
        var generation = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Teach demand" });
        var generated = await generation.Content.ReadFromJsonAsync<GenerateScenarioResult>();
        var calls = 0;
        _factory.FakeProvider.OnRevise = r => { calls++; Assert.NotNull(r.LearningObjectives); Assert.NotNull(r.NeighboringSections);
            return new(generated!.Plan, generated.Metadata); };
        try
        {
            var response = await client.PostAsJsonAsync("/api/v1/ai/scenarios/revise-section", new { section = "Rules",
                professorInstruction = "Clarify observations", blueprint = generated!.Blueprint,
                modelIdentifier = generated.Blueprint.ModelIdentifier, modelVersion = generated.Blueprint.ModelVersion });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("RevisionNotMaterial", body.GetProperty("status").GetString());
            Assert.Equal(2, calls); Assert.Equal(2, body.GetProperty("attempts").GetInt32());
            Assert.Empty(body.GetProperty("dependentSectionsAffected").EnumerateArray());
            Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(generated.Blueprint,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)), body.GetProperty("proposedBlueprint")));
        }
        finally { _factory.FakeProvider.OnRevise = null; }
    }

    [Fact]
    public async Task Anonymous_generation_request_is_unauthorized()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Teach demand shifts." });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Student_generation_request_is_forbidden()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Student");
        var response = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Teach demand shifts." });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Instructor_generation_request_succeeds_with_fake_provider_and_never_exposes_api_key()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Instructor");
        var response = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new
        {
            professorPrompt = "Teach students how an increase in consumer income shifts demand and affects equilibrium."
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("ApiKey", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("gsk_", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"blueprint\"", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Provider_timeout_maps_to_504()
    {
        _factory.FakeProvider.ThrowOnGenerate = new AiProviderException(AiProviderErrorKind.Timeout, "timed out");
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Instructor");
        var response = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Teach demand shifts." });
        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        _factory.FakeProvider.ThrowOnGenerate = null;
    }

    [Fact]
    public async Task Provider_quota_exceeded_maps_to_429()
    {
        _factory.FakeProvider.ThrowOnGenerate = new AiProviderException(AiProviderErrorKind.QuotaExceeded, "quota exceeded");
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Instructor");
        var response = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Teach demand shifts." });
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        _factory.FakeProvider.ThrowOnGenerate = null;
    }

    [Fact]
    public async Task Empty_prompt_is_rejected_as_validation_problem()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Instructor");
        var response = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Provider_unavailable_maps_to_502_and_preserves_trace_id()
    {
        _factory.FakeProvider.ThrowOnGenerate = new AiProviderException(AiProviderErrorKind.Unavailable, "private provider details");
        try
        {
            var client = Instructor();
            var response = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Demand shifts" });
            Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("traceId", out _));
            Assert.DoesNotContain("private provider details", json.GetRawText());
        }
        finally { _factory.FakeProvider.ThrowOnGenerate = null; }
    }

    [Fact]
    public async Task Unknown_exact_version_is_rejected_before_provider_call()
    {
        var response = await Instructor().PostAsJsonAsync("/api/v1/ai/scenarios/generate", new
        { professorPrompt = "Demand shifts", modelIdentifier = "Economics.CompetitiveMarket", modelVersion = "9.9.9" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Malformed_plan_from_any_provider_is_rejected_with_diagnostics()
    {
        _factory.FakeProvider.OnGenerate = r => FakeAiScenarioProvider.DefaultResponse(r) with
        { Plan = FakeAiScenarioProvider.DefaultResponse(r).Plan with { RoleCodes = ["INVENTED"] } };
        try
        {
            var response = await Instructor().PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Demand shifts" });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains("ai.unsupported_code", json.GetProperty("validationIssues").GetRawText());
        }
        finally { _factory.FakeProvider.OnGenerate = null; }
    }

    [Fact]
    public async Task Canonical_section_revision_returns_isolated_change_and_dependencies()
    {
        var client = Instructor();
        var generated = await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Demand shifts" });
        var current = (await generated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("blueprint");
        _factory.FakeProvider.OnRevise = r => FakeAiScenarioProvider.DefaultResponse(r.CatalogContext) with {
            Plan = FakeAiScenarioProvider.DefaultResponse(r.CatalogContext).Plan with {
                InstructorExplanation = "Before bidding, draw baseline and shifted demand curves. Record price and quantity, compare the shock round and explain the difference in pairs." } };
        try
        {
        var revision = await client.PostAsJsonAsync("/api/v1/ai/scenarios/revise-section", new
        { section = "Rules", professorInstruction = "Clarify demand reasoning.", modelIdentifier = "Economics.CompetitiveMarket", modelVersion = "1.0.0", blueprint = current });
        Assert.Equal(HttpStatusCode.OK, revision.StatusCode);
        var result = await revision.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("MaterialRevision", result.GetProperty("status").GetString());
        Assert.True(result.TryGetProperty("originalSection", out _));
        Assert.True(result.TryGetProperty("proposedSection", out _));
        Assert.Contains("assessment", result.GetProperty("dependentSectionsAffected").GetRawText());
        Assert.True(JsonElement.DeepEquals(current.GetProperty("roles"), result.GetProperty("proposedBlueprint").GetProperty("roles")));
        Assert.True(JsonElement.DeepEquals(current.GetProperty("startingWorld"), result.GetProperty("proposedBlueprint").GetProperty("startingWorld")));
        }
        finally { _factory.FakeProvider.OnRevise = null; }
    }

    [Fact]
    public async Task Student_cannot_revise_sections()
    {
        var client = _factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Test-Role", "Student");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/ai/scenarios/revise-section", new
        { section = "Rules", professorInstruction = "Edit", modelIdentifier = "Economics.CompetitiveMarket", modelVersion = "1.0.0" })).StatusCode);
    }

    [Fact]
    public async Task Oversized_body_is_rejected_before_a_cloud_call()
    {
        var response = await Instructor().PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = new string('x', 70000) });
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Swagger_exposes_canonical_generation_and_revision_contracts()
    {
        var response = await _factory.CreateClient().GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("paths").TryGetProperty("/api/v1/ai/scenarios/generate", out _));
        Assert.True(json.GetProperty("paths").TryGetProperty("/api/v1/ai/scenarios/revise-section", out _));
        Assert.True(json.GetProperty("components").GetProperty("schemas").TryGetProperty("ScenarioSectionRevisionResult", out _));
    }

    [Fact]
    public async Task Explicit_macro_selection_is_preserved_even_for_market_prompt()
    {
        var response = await Instructor().PostAsJsonAsync("/api/v1/ai/scenarios/generate", new
        { professorPrompt = "Demand shifts", modelIdentifier = "Economics.ShortRunMacro", modelVersion = "1.0.0" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Economics.ShortRunMacro", result.GetProperty("blueprint").GetProperty("modelIdentifier").GetString());
    }

    [Fact]
    public async Task Hourly_limits_are_per_authenticated_user_and_apply_to_revisions()
    {
        using var factory = new LimitedFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Instructor");
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new { professorPrompt = "Demand shifts" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/v1/ai/scenarios/revise-section", new { section = "Rules" })).StatusCode);
    }
    private HttpClient Instructor()
    {
        var client = _factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Test-Role", "Instructor");
        return client;
    }
    private sealed class LimitedFactory : Factory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["AiGeneration:MaxRequestsPerUserPerHour"] = "1" }));
        }
    }

    public class Factory : SecureApiFactory
    {
        public FakeAiScenarioProvider FakeProvider { get; } = new();

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("AiGeneration:Provider", FakeProvider.ProviderId);
            builder.UseSetting("AiGeneration:Model", "fake-model");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["AiGeneration:Enabled"] = "true",
                    ["AiGeneration:Provider"] = FakeProvider.ProviderId,
                    ["AiGeneration:Model"] = "fake-model",
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAiScenarioProvider>();
                services.AddSingleton<IAiScenarioProvider>(FakeProvider);
            });
        }
    }
}
