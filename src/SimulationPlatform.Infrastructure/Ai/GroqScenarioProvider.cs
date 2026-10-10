using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SimulationPlatform.Application.Ai;

namespace SimulationPlatform.Infrastructure.Ai;

public sealed class GroqScenarioProvider(HttpClient httpClient, IOptions<GroqOptions> groqOptions,
    IOptions<AiGenerationOptions> generationOptions, ILogger<GroqScenarioProvider> logger) : IAiScenarioProvider
{
    public string ProviderId => "groq";
    public bool IsConfigured => groqOptions.Value.IsConfigured && generationOptions.Value.Enabled;
    public Task<AiProviderCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AiProviderCapabilities(ProviderId, IsConfigured, true, true));
    public Task<AiScenarioGenerationResponse> GeneratePlanAsync(AiScenarioGenerationRequest request, CancellationToken ct) =>
        CompleteAsync(request, JsonSerializer.Serialize(new { request.ProfessorPrompt, request.DesiredRounds,
            request.Complexity, request.LearningLevel, request.ClassSize, request.InstructionalConstraints }), ct);
    public Task<AiScenarioGenerationResponse> ReviseScenarioSectionAsync(AiScenarioSectionRequest request, CancellationToken ct) =>
        CompleteAsync(request.CatalogContext, JsonSerializer.Serialize(new { section = request.Section,
            instruction = request.ProfessorInstruction, currentSection = request.CurrentSection,
            exactLearningObjectives = request.LearningObjectives, neighboringSections = request.NeighboringSections,
            request.Attempt,
            restriction = "Make a material change satisfying the instruction, not a paraphrase of unchanged content. Preserve the exact learning objectives and model/version unless revising objectives. Propose choices relevant only to this section. Other plan fields are ignored; never silently rewrite neighbors. For Rules, instructorExplanation and pedagogicalEmphasis become rule guidance: specify concrete before/after observations, predictions or a debrief tied to the existing shock and variables. Use a baseline versus shock-round table, draw two curves, predict directions before actions, then compare observations. Preserve existing shock intensity, round, direction and starting conditions: changing shockIntensity in the plan does NOT alter the preserved shock. Do not claim a bigger shock or a changed equilibrium through prose. Rule AST/physics are backend owned. For Shocks, change the requested shock intensity/type; round is backend bounded. For objectives preserve count/order when simplifying. For assessment change selected supported dimensions or objective-aligned guidance." }), ct);

    private async Task<AiScenarioGenerationResponse> CompleteAsync(AiScenarioGenerationRequest request, string userContent, CancellationToken ct)
    {
        if (!IsConfigured) throw new AiProviderException(AiProviderErrorKind.Unconfigured, "Hosted authoring is not configured.");
        var options = generationOptions.Value;
        options.Validate();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        var watch = Stopwatch.StartNew();
        var status = "Failure";
        try
        {
            var system = ScenarioPlanStructuredOutput.SystemPrompt(request);
            var payload = new
            {
                model = options.Model,
                messages = new[] { new { role = "system", content = system }, new { role = "user", content = userContent } },
                response_format = new { type = "json_schema", json_schema = new { name = "scenario_plan_v1", strict = true, schema = ScenarioPlanStructuredOutput.Schema(request) } },
                max_completion_tokens = options.MaxOutputTokens, temperature = 0.2
            };
            for (var attempt = 0; ; attempt++)
            {
                using var message = new HttpRequestMessage(HttpMethod.Post, "chat/completions") { Content = JsonContent.Create(payload) };
                message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", groqOptions.Value.ApiKey);
                using var response = await httpClient.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    throw new AiProviderException(AiProviderErrorKind.QuotaExceeded, "Provider quota exceeded.");
                if ((int)response.StatusCode >= 500 && attempt < options.MaxRetries)
                { await Task.Delay(TimeSpan.FromMilliseconds(100 * (attempt + 1)), deadline.Token); continue; }
                if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
                    throw new AiProviderException(AiProviderErrorKind.UnsupportedModel, "Configured provider model does not support this structured-output request.");
                if (!response.IsSuccessStatusCode)
                    throw new AiProviderException(AiProviderErrorKind.Unavailable, "Provider request failed.");
                // Bounded envelope, including streamed response bodies; never read/log raw provider error bodies.
                using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
                using var buffer = new MemoryStream();
                var bytes = new byte[4096];
                int count;
                while ((count = await stream.ReadAsync(bytes, deadline.Token)) > 0)
                {
                    if (buffer.Length + count > 131072) throw new AiProviderException(AiProviderErrorKind.InvalidOutput, "Provider output exceeded its size limit.");
                    await buffer.WriteAsync(bytes.AsMemory(0, count), deadline.Token);
                }
                using var envelope = JsonDocument.Parse(buffer.ToArray());
                var choice = envelope.RootElement.GetProperty("choices")[0];
                if (choice.TryGetProperty("finish_reason", out var finish) && finish.GetString() is not (null or "stop"))
                    throw new AiProviderException(AiProviderErrorKind.InvalidOutput, "Provider completion was truncated or refused.");
                var content = choice.GetProperty("message").GetProperty("content").GetString();
                if (string.IsNullOrWhiteSpace(content)) throw new JsonException();
                var plan = ScenarioPlanStructuredOutput.Parse(content, request);
                int? input = null, output = null;
                if (envelope.RootElement.TryGetProperty("usage", out var usage))
                {
                    if (usage.TryGetProperty("prompt_tokens", out var p) && p.TryGetInt32(out var pv)) input = pv;
                    if (usage.TryGetProperty("completion_tokens", out var c) && c.TryGetInt32(out var cv)) output = cv;
                }
                decimal? cost = input.HasValue && output.HasValue && options.InputCostPerMillionTokensUsd.HasValue && options.OutputCostPerMillionTokensUsd.HasValue
                    ? (input.Value * options.InputCostPerMillionTokensUsd.Value + output.Value * options.OutputCostPerMillionTokensUsd.Value) / 1000000m : null;
                status = "ValidStructuredOutput";
                return new(plan, new(ProviderId, options.Model, true, input, output, cost, watch.Elapsed));
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { status = "Timeout"; throw new AiProviderException(AiProviderErrorKind.Timeout, "Provider deadline exceeded."); }
        catch (HttpRequestException)
        { status = "Unavailable"; throw new AiProviderException(AiProviderErrorKind.Unavailable, "Provider could not be reached."); }
        catch (AiProviderException ex)
        { status = ex.Kind.ToString(); throw; }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        { status = "InvalidOutput"; throw new AiProviderException(AiProviderErrorKind.InvalidOutput, "Provider response did not match the structured contract."); }
        finally
        {
            logger.LogInformation("AI provider request Provider={Provider} Model={Model} Status={Status} LatencyMs={LatencyMs}", ProviderId, options.Model, status, watch.ElapsedMilliseconds);
        }
    }
}
