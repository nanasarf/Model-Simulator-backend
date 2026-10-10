using System.Text.Json.Serialization;

namespace SimulationPlatform.Application.Ai;

/// <summary>
/// Compact, AI-facing authoring contract. This is intentionally narrower than
/// <see cref="SimulationPlatform.Simulations.Core.Authoring.ScenarioBlueprint"/>: the model is never asked to
/// produce raw rule ASTs, JsonElement starting-world payloads, or anything executable. A
/// <c>ScenarioPlanToBlueprintBuilder</c> deterministically expands a validated plan into a full blueprint using
/// the authoritative authoring catalog.
/// </summary>
public sealed record ScenarioPlan(
    string SchemaVersion,
    string Title,
    string Overview,
    IReadOnlyList<string> TeachingObjectives,
    string PedagogicalEmphasis,
    int SuggestedRounds,
    IReadOnlyList<string> RoleCodes,
    IReadOnlyList<string> ActionCodes,
    IReadOnlyList<string> ShockCodes,
    IReadOnlyList<string> FocusVariables,
    IReadOnlyList<string> RubricEmphasisCodes,
    string? InstructorExplanation,
    string ShockIntensity = "Moderate",
    string EconomicMechanism = "General");

public sealed record ScenarioPlanIssue(string Code, string Message, string Path, string Severity);
public sealed record ScenarioPlanValidationReport(bool IsValid, IReadOnlyList<ScenarioPlanIssue> Blockers, IReadOnlyList<ScenarioPlanIssue> Warnings);

/// <summary>Client-facing request to generate a new scenario plan. Actor identity is never accepted here; it is derived from the JWT.</summary>
public sealed record GenerateScenarioRequest(
    string ProfessorPrompt,
    string? ModelIdentifier = null,
    string? ModelVersion = null,
    int? DesiredRounds = null,
    string? Complexity = null,
    string? LearningLevel = null,
    int? ClassSize = null,
    string? InstructionalConstraints = null,
    int? RecommendedRounds = null);

public sealed record GenerationMetadata(
    string Provider,
    string Model,
    bool UsedStructuredOutput,
    int? PromptTokens,
    int? CompletionTokens,
    decimal? EstimatedCostUsd,
    TimeSpan Elapsed);

public enum ModelRecommendationConfidence { Low, Medium, High }

public sealed record ModelRecommendation(string ModelIdentifier, string ModelVersion, ModelRecommendationConfidence Confidence, string Rationale);

public sealed record GenerateScenarioResult(
    Guid GenerationId,
    string Status,
    ModelRecommendation Recommendation,
    ScenarioPlan Plan,
    SimulationPlatform.Simulations.Core.Authoring.ScenarioBlueprint Blueprint,
    SimulationPlatform.Simulations.Core.Authoring.ScenarioBlueprintValidationReport StructuralValidation,
    ScenarioSemanticValidationReport SemanticValidation,
    GenerationMetadata Metadata)
{
    public IReadOnlyList<SimulationPlatform.Simulations.Core.Authoring.BlueprintIssue> StructuralBlockers => StructuralValidation.Blockers;
    public IReadOnlyList<SimulationPlatform.Simulations.Core.Authoring.BlueprintIssue> StructuralWarnings => StructuralValidation.Warnings;
    public IReadOnlyList<ScenarioSemanticIssue> SemanticWarnings => SemanticValidation.Warnings;
}

public sealed record ScenarioSemanticIssue(string Code, string Message, string Path, string Severity);
public sealed record ScenarioSemanticValidationReport(IReadOnlyList<ScenarioSemanticIssue> Blockers, IReadOnlyList<ScenarioSemanticIssue> Warnings);

/// <summary>Classifies provider-side failures so endpoints can return friendly, specific errors without leaking provider internals.</summary>
public enum AiProviderErrorKind
{
    Unconfigured,
    QuotaExceeded,
    Timeout,
    Unavailable,
    InvalidOutput,
    UnsupportedModel
}

public sealed class AiProviderException(AiProviderErrorKind kind, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public AiProviderErrorKind Kind { get; } = kind;
    public IReadOnlyList<ScenarioPlanIssue> Diagnostics { get; init; } = [];
}

public sealed record AiProviderCapabilities(string Provider, bool IsConfigured, bool StrictStructuredOutput,
    bool SupportsSectionRevision);

public sealed record AiScenarioSectionRequest(AiScenarioGenerationRequest CatalogContext, string Section,
    string ProfessorInstruction, System.Text.Json.JsonElement CurrentSection,
    System.Text.Json.JsonElement? LearningObjectives = null,
    System.Text.Json.JsonElement? NeighboringSections = null, int Attempt = 1);

public interface IScenarioBlueprintValidationPipeline
{
    SimulationPlatform.Simulations.Core.Authoring.ScenarioBlueprintValidationReport Validate(
        SimulationPlatform.Simulations.Core.Authoring.ScenarioBlueprint blueprint);
}

public sealed record ReviseScenarioSectionRequest(string Section, string ProfessorInstruction,
    string ModelIdentifier, string ModelVersion, Guid? ProposalId = null, long? ExpectedVersion = null,
    SimulationPlatform.Simulations.Core.Authoring.ScenarioBlueprint? Blueprint = null);

public sealed record ScenarioSectionRevisionResult(string Section, long? ExpectedVersion,
    System.Text.Json.JsonElement OriginalSection, System.Text.Json.JsonElement ProposedSection,
    SimulationPlatform.Simulations.Core.Authoring.ScenarioBlueprint ProposedBlueprint,
    SimulationPlatform.Simulations.Core.Authoring.ScenarioBlueprintValidationReport Validation,
    ScenarioSemanticValidationReport SemanticValidation, IReadOnlyList<string> DependentSectionsAffected,
    GenerationMetadata Metadata, string Status = "MaterialRevision", int Attempts = 1,
    IReadOnlyList<ScenarioPlanIssue>? RevisionIssues = null)
{
    public IReadOnlyList<SimulationPlatform.Simulations.Core.Authoring.BlueprintIssue> StructuralBlockers => Validation.Blockers;
    public IReadOnlyList<SimulationPlatform.Simulations.Core.Authoring.BlueprintIssue> StructuralWarnings => Validation.Warnings;
    public IReadOnlyList<ScenarioSemanticIssue> SemanticWarnings => SemanticValidation.Warnings;
}
