using Microsoft.Extensions.Options;
using SimulationPlatform.Application.Ai;

namespace SimulationPlatform.Infrastructure.Ai;

/// <summary>Deployment-wide bounded concurrency. The hourly limiter is per authenticated actor in API.</summary>
public sealed class AiProviderExecutionGate(IOptions<AiGenerationOptions> options) : IDisposable
{
    private readonly SemaphoreSlim slots = new(Math.Clamp(options.Value.MaxConcurrentRequests, 1, 32));
    public IAiScenarioProvider Wrap(IAiScenarioProvider provider) => new LimitedProvider(provider, this);
    private async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> request, CancellationToken ct)
    {
        if (!await slots.WaitAsync(0, ct)) throw new AiProviderException(AiProviderErrorKind.QuotaExceeded, "AI authoring concurrency limit reached.");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSeconds, 1, 120)));
            try { return await request(timeout.Token).WaitAsync(timeout.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            { throw new AiProviderException(AiProviderErrorKind.Timeout, "AI authoring deadline exceeded."); }
        }
        finally { slots.Release(); }
    }
    public void Dispose() => slots.Dispose();
    private sealed class LimitedProvider(IAiScenarioProvider inner, AiProviderExecutionGate gate) : IAiScenarioProvider
    {
        public string ProviderId => inner.ProviderId;
        public bool IsConfigured => inner.IsConfigured;
        public Task<AiScenarioGenerationResponse> GeneratePlanAsync(AiScenarioGenerationRequest r, CancellationToken ct) => gate.ExecuteAsync(token => inner.GeneratePlanAsync(r, token), ct);
        public Task<AiScenarioGenerationResponse> ReviseScenarioSectionAsync(AiScenarioSectionRequest r, CancellationToken ct) => gate.ExecuteAsync(token => inner.ReviseScenarioSectionAsync(r, token), ct);
        public Task<AiProviderCapabilities> GetCapabilitiesAsync(CancellationToken ct) => inner.GetCapabilitiesAsync(ct);
    }
}
