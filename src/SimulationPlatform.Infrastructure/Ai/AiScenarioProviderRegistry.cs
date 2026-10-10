using SimulationPlatform.Application.Ai;
using Microsoft.Extensions.Options;

namespace SimulationPlatform.Infrastructure.Ai;

/// <summary>
/// Resolves the configured <see cref="IAiScenarioProvider"/> by provider id. New providers (Gemini,
/// Cloudflare, ...) register themselves here without changing call sites.
/// </summary>
public sealed class AiScenarioProviderRegistry(IEnumerable<IAiScenarioProvider> providers, IOptions<AiGenerationOptions> options,
    AiProviderExecutionGate gate) : IAiScenarioProviderRegistry
{
    public IAiScenarioProvider GetConfiguredProvider()
    {
        var settings = options.Value;
        if (!settings.Enabled)
            throw new AiProviderException(AiProviderErrorKind.Unconfigured, "AI scenario generation is disabled by the deployment operator.");
        if (string.IsNullOrWhiteSpace(settings.Provider) || string.IsNullOrWhiteSpace(settings.Model))
            throw new AiProviderException(AiProviderErrorKind.Unconfigured, "AI provider and model settings are required.");
        var provider = providers.FirstOrDefault(p => string.Equals(p.ProviderId, settings.Provider, StringComparison.OrdinalIgnoreCase))
            ?? throw new AiProviderException(AiProviderErrorKind.UnsupportedModel, $"No AI provider registered for '{settings.Provider}'.");
        if (!provider.IsConfigured)
            throw new AiProviderException(AiProviderErrorKind.Unconfigured, $"The '{provider.ProviderId}' AI provider is not fully configured.");
        return gate.Wrap(provider);
    }
}
