using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SimulationPlatform.Api;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Application.Rules;
using SimulationPlatform.Infrastructure.Ai;
using SimulationPlatform.Infrastructure;
using SimulationPlatform.Simulations.Core.Authoring;
using SimulationPlatform.Simulations.Core.Contracts;
using SimulationPlatform.Simulations.Economics.Authoring;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;
using SimulationPlatform.Simulations.Economics.Macroeconomics;

// An explicit operator invocation; never an automatic production fallback.
var config = new ConfigurationBuilder().AddUserSecrets(typeof(DefaultAuthoringCapabilityCatalog).Assembly, optional: true).AddEnvironmentVariables().Build();
string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
var provider = Arg("--provider") ?? "groq";
if (provider is not ("groq" or "gemini")) throw new ArgumentException("Provider must be groq or gemini.");
var model = Arg("--model") ?? (provider == "groq" ? "openai/gpt-oss-20b" : config["AiBenchmark:GeminiModel"] ?? "gemini-2.5-flash");
var repeats = Math.Clamp(int.TryParse(Arg("--repeats"), out var n) ? n : 3, 2, 10);
var key = provider == "groq" ? config["Groq:ApiKey"] ?? config["GROQ_API_KEY"] : config["Gemini:ApiKey"] ?? config["GEMINI_API_KEY"];
var prompts = new[] {
    "Teach students how an increase in consumer income shifts demand and affects equilibrium price and quantity.",
    "Teach students how higher production costs shift supply.",
    "Teach students stagflation and the policy tradeoffs after a negative supply shock.",
    "Teach students why a binding price ceiling creates shortages.",
    "Teach students tax incidence and elasticity."
};
var samples = new List<Sample>();
var catalogs = new DefaultAuthoringCapabilityCatalog(new SimulationModelRegistry([new ShortRunMacroModel(), new CompetitiveMarketModel()]));
var recommendations = new ModelRecommendationService();
var builder = new ScenarioPlanToBlueprintBuilder();
var pipeline = new ScenarioBlueprintValidationPipeline(new ScenarioBlueprintValidator(catalogs), catalogs, new ScenarioRuleCompiler(),
    new ScenarioBlueprintAdapterRegistry([new ShortRunMacroBlueprintAdapter(), new CompetitiveMarketBlueprintAdapter()]));
var semantics = new ScenarioSemanticValidator();
using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri("https://api.groq.com/openai/v1/"), Timeout = TimeSpan.FromSeconds(60) };
decimal? Rate(string argument) => decimal.TryParse(Arg(argument), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value >= 0 ? value : null;
var options = new AiGenerationOptions { Provider = provider, Model = model, TimeoutSeconds = 60, MaxOutputTokens = 4096,
    InputCostPerMillionTokensUsd = Rate("--input-usd-per-million"), OutputCostPerMillionTokensUsd = Rate("--output-usd-per-million") };
var groq = new GroqScenarioProvider(http, Options.Create(new GroqOptions { ApiKey = key }), Options.Create(options), NullLogger<GroqScenarioProvider>.Instance);
for (var promptIndex = 0; promptIndex < prompts.Length; promptIndex++)
for (var run = 1; run <= repeats; run++)
{
    var recommendation = recommendations.Recommend(prompts[promptIndex]);
    var c = catalogs.GetCatalog(recommendation.ModelIdentifier, recommendation.ModelVersion);
    var request = new AiScenarioGenerationRequest(c.ModelIdentifier, c.ModelVersion, prompts[promptIndex], c.Roles.Order().ToArray(),
        c.Actions.Order().ToArray(), c.ShockTypes.Order().ToArray(), c.StateVariables.Order().ToArray(), c.AssessmentDimensions!.Order().ToArray(), 4, null, null, null, null);
    if (string.IsNullOrWhiteSpace(key)) { samples.Add(new(((char)('A' + promptIndex)).ToString(), run, "CredentialsMissing", null, null, null, null, null, null, null, null, null, null)); continue; }
    var watch = Stopwatch.StartNew();
    var planValid = false;
    bool? built = null;
    try
    {
        var generation = provider == "groq" ? await groq.GeneratePlanAsync(request, default) : await GeminiAsync(request, key!, model);
        ScenarioPlanValidator.EnsureValid(generation.Plan, c);
        planValid = true;
        var b = builder.Build(generation.Plan, c);
        built = true;
        var report = pipeline.Validate(b);
        var semantic = semantics.Validate(b);
        var metadata = generation.Metadata;
        var estimatedCost = metadata.EstimatedCostUsd ?? (metadata.PromptTokens.HasValue && metadata.CompletionTokens.HasValue &&
            options.InputCostPerMillionTokensUsd.HasValue && options.OutputCostPerMillionTokensUsd.HasValue
            ? (metadata.PromptTokens.Value * options.InputCostPerMillionTokensUsd.Value + metadata.CompletionTokens.Value * options.OutputCostPerMillionTokensUsd.Value) / 1000000m : (decimal?)null);
        // Corrections remain a heuristic count, never presented as expert review.
        samples.Add(new(((char)('A' + promptIndex)).ToString(), run, "Completed", true, 0, true, report.IsValid,
            semantic.Warnings.Count, watch.ElapsedMilliseconds, generation.Metadata.PromptTokens, generation.Metadata.CompletionTokens,
            estimatedCost, report.Blockers.Count + report.Warnings.Count + semantic.Warnings.Count));
    }
    catch (AiProviderException ex)
    {
        samples.Add(new(((char)('A' + promptIndex)).ToString(), run, ex.Kind.ToString(), planValid,
            ex.Diagnostics.Count(x => x.Code == "ai.unsupported_code"), built, null, null, watch.ElapsedMilliseconds, null, null, null, null));
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException or KeyNotFoundException)
    {
        // Only exception type, never HTTP content, credentials or teaching prompt.
        samples.Add(new(((char)('A' + promptIndex)).ToString(), run, ex.GetType().Name, planValid, null, built, null, null, watch.ElapsedMilliseconds, null, null, null, null));
    }
}
var attempted = samples.Count(x => x.Status != "CredentialsMissing");
decimal? Percent(int count) => attempted == 0 ? null : 100m * count / attempted;
var result = new { timestampUtc = DateTimeOffset.UtcNow, provider, model, repeats, liveAttempted = attempted > 0,
    validScenarioPlanPercent = Percent(samples.Count(x => x.ValidPlan == true)),
    blueprintBuilderSuccessPercent = Percent(samples.Count(x => x.BuilderSucceeded == true)),
    backendValidationPassPercent = Percent(samples.Count(x => x.ValidationPassed == true)),
    unsupportedCodeCount = attempted == 0 ? (int?)null : samples.Sum(x => x.UnsupportedCodeCount ?? 0),
    professorCorrectionsNote = "Heuristic blockers plus warnings, not an actual professor judgment. Unknown values remain null.", samples };
var json = JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
var output = Arg("--output");
if (output is not null) await File.WriteAllTextAsync(output, json);
Console.WriteLine(json);

static async Task<AiScenarioGenerationResponse> GeminiAsync(AiScenarioGenerationRequest request, string key, string model)
{
    // Benchmark-only transport. Gemini is deliberately not registered as a production provider.
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    using var message = new HttpRequestMessage(HttpMethod.Post, $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent");
    message.Headers.Add("x-goog-api-key", key);
    message.Content = JsonContent.Create(new {
        systemInstruction = new { parts = new[] { new { text = ScenarioPlanStructuredOutput.SystemPrompt(request) } } },
        contents = new[] { new { role = "user", parts = new[] { new { text = JsonSerializer.Serialize(new { request.ProfessorPrompt, request.DesiredRounds }) } } } },
        generationConfig = new { temperature = 0.2, maxOutputTokens = 4096, responseMimeType = "application/json", responseJsonSchema = ScenarioPlanStructuredOutput.Schema(request) }
    });
    var watch = Stopwatch.StartNew();
    using var response = await http.SendAsync(message);
    if ((int)response.StatusCode == 429) throw new AiProviderException(AiProviderErrorKind.QuotaExceeded, "Benchmark quota exceeded.");
    if (!response.IsSuccessStatusCode) throw new AiProviderException(AiProviderErrorKind.Unavailable, "Benchmark provider unavailable.");
    var envelope = await response.Content.ReadFromJsonAsync<JsonElement>();
    var text = envelope.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString()!;
    var plan = ScenarioPlanStructuredOutput.Parse(text, request);
    int? input = null, output = null;
    if (envelope.TryGetProperty("usageMetadata", out var usage))
    {
        if (usage.TryGetProperty("promptTokenCount", out var p)) input = p.GetInt32();
        if (usage.TryGetProperty("candidatesTokenCount", out var c)) output = c.GetInt32();
    }
    return new(plan, new("gemini", model, true, input, output, null, watch.Elapsed));
}

public sealed record Sample(string Prompt, int Run, string Status, bool? ValidPlan, int? UnsupportedCodeCount,
    bool? BuilderSucceeded, bool? ValidationPassed, int? SemanticWarningCount, long? LatencyMs,
    int? PromptTokens, int? CompletionTokens, decimal? EstimatedCostUsd, int? LikelyCorrectionsHeuristic);
