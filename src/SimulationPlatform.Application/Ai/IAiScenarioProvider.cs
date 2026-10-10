namespace SimulationPlatform.Application.Ai;

/// <summary>
/// Provider-neutral abstraction for AI-assisted scenario authoring. Implementations live in the
/// Infrastructure layer; no provider SDK types may be exposed here.
/// </summary>
public interface IAiScenarioProvider
{
    /// <summary>Stable identifier for logging/metadata, e.g. "groq", "gemini", "cloudflare".</summary>
    string ProviderId { get; }

    /// <summary>True if the provider is fully configured (API key present, model set) and able to serve requests.</summary>
    bool IsConfigured { get; }

    /// <summary>Generates a structured <see cref="ScenarioPlan"/> for the given model/version and professor prompt.</summary>
    Task<AiScenarioGenerationResponse> GeneratePlanAsync(AiScenarioGenerationRequest request, CancellationToken cancellationToken);

    Task<AiScenarioGenerationResponse> ReviseScenarioSectionAsync(AiScenarioSectionRequest request,
        CancellationToken cancellationToken);

    Task<AiProviderCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken);
}

public sealed record AiScenarioGenerationRequest(
    string ModelIdentifier,
    string ModelVersion,
    string ProfessorPrompt,
    IReadOnlyList<string> AllowedRoleCodes,
    IReadOnlyList<string> AllowedActionCodes,
    IReadOnlyList<string> AllowedShockCodes,
    IReadOnlyList<string> AllowedStateVariables,
    IReadOnlyList<string> AllowedRubricDimensions,
    int? DesiredRounds,
    string? Complexity,
    string? LearningLevel,
    int? ClassSize,
    string? InstructionalConstraints);

public sealed record AiScenarioGenerationResponse(ScenarioPlan Plan, GenerationMetadata Metadata);
