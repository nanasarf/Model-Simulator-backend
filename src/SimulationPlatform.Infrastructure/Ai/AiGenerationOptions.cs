namespace SimulationPlatform.Infrastructure.Ai;

/// <summary>
/// Configuration for AI-assisted scenario generation, bound from the "AiGeneration" section. No provider API
/// keys live here directly - keys are read from provider-specific configuration (environment variables / user
/// secrets / secret stores), never from source control or appsettings committed to Git.
/// </summary>
public sealed class AiGenerationOptions
{
    public const string Section = "AiGeneration";

    /// <summary>Selected provider id, e.g. "groq". Must match a registered <c>IAiScenarioProvider.ProviderId</c>.</summary>
    public string Provider { get; init; } = "";

    public string Model { get; init; } = "";

    public int TimeoutSeconds { get; init; } = 20;

    public int MaxOutputTokens { get; init; } = 4096;

    public int MaxRequestsPerUserPerHour { get; init; } = 30;
    public int MaxConcurrentRequests { get; init; } = 4;
    public int MaxRetries { get; init; } = 0;
    public decimal? InputCostPerMillionTokensUsd { get; init; }
    public decimal? OutputCostPerMillionTokensUsd { get; init; }

    /// <summary>Reserved operator planning value. It is not an enforced monthly budget.
    /// Per-user hourly requests and concurrent requests are enforced separately.</summary>
    public int MonthlyRequestBudget { get; init; } = 1000;

    /// <summary>When false, all AI generation endpoints return 503 regardless of provider configuration. Lets
    /// operators disable cloud AI entirely.</summary>
    public bool Enabled { get; init; } = true;

    public void Validate()
    {
        if (!Enabled) return;
        if (string.IsNullOrWhiteSpace(Provider))
            throw new InvalidOperationException($"{Section}:{nameof(Provider)} must be configured when AI generation is enabled.");
        if (string.IsNullOrWhiteSpace(Model))
            throw new InvalidOperationException($"{Section}:{nameof(Model)} must be configured when AI generation is enabled.");
        if (TimeoutSeconds is < 1 or > 120)
            throw new InvalidOperationException($"{Section}:{nameof(TimeoutSeconds)} must be positive.");
        if (MaxOutputTokens is < 128 or > 8192)
            throw new InvalidOperationException($"{Section}:{nameof(MaxOutputTokens)} must be positive.");
        if (MaxRequestsPerUserPerHour is < 1 or > 1000 || MaxConcurrentRequests is < 1 or > 32 || MaxRetries is < 0 or > 2)
            throw new InvalidOperationException("AI rate/concurrency/retry limits are outside supported bounds.");
    }
}

/// <summary>Groq-specific configuration, bound from the "Groq" section. The API key is expected from
/// environment variable / user-secrets, e.g. `dotnet user-secrets set "Groq:ApiKey" "..."`.</summary>
public sealed class GroqOptions
{
    public const string Section = "Groq";

    public string? ApiKey { get; init; }

    public string BaseUrl { get; init; } = "https://api.groq.com/openai/v1";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}
