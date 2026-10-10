using SimulationPlatform.Domain.Common;
using SimulationPlatform.Simulations.Core.Authoring;
using System.Text.Json;

namespace SimulationPlatform.Application.Ai;

public interface IAiScenarioProviderRegistry
{
    IAiScenarioProvider GetConfiguredProvider();
}

public sealed class HostedScenarioAuthoringService(IAiScenarioProviderRegistry providers,
    IModelRecommendationService recommendations, IAuthoringCapabilityCatalog catalogs,
    IScenarioPlanToBlueprintBuilder builder, IScenarioBlueprintValidationPipeline validation,
    IScenarioSemanticValidator semantics)
{
    public async Task<GenerateScenarioResult> GenerateAsync(GenerateScenarioRequest request, CancellationToken ct)
    {
        ValidateRequest(request);
        var recommendation = string.IsNullOrWhiteSpace(request.ModelIdentifier)
            ? recommendations.Recommend(request.ProfessorPrompt)
            : new ModelRecommendation(request.ModelIdentifier, request.ModelVersion ?? "1.0.0", ModelRecommendationConfidence.High, "Model explicitly selected by professor.");
        var catalog = Catalog(recommendation.ModelIdentifier, recommendation.ModelVersion);
        var generated = await providers.GetConfiguredProvider().GeneratePlanAsync(Context(catalog, request), ct);
        ScenarioPlanValidator.EnsureValid(generated.Plan, catalog);
        var blueprint = builder.Build(generated.Plan, catalog);
        var report = validation.Validate(blueprint);
        var semantic = semantics.Validate(blueprint, request.ProfessorPrompt);
        return new(Guid.NewGuid(), report.IsValid && semantic.Blockers.Count == 0 ? "ReadyForReview" : "NeedsCorrection",
            recommendation, generated.Plan, blueprint, report, semantic, generated.Metadata);
    }

    public async Task<ScenarioSectionRevisionResult> ReviseAsync(ScenarioBlueprint current, string section,
        string instruction, string modelIdentifier, string modelVersion, long? expectedVersion, CancellationToken ct)
    {
        section = ScenarioSections.Normalize(section);
        if (string.IsNullOrWhiteSpace(instruction) || instruction.Length > 2000)
            throw new DomainException("ai.request_invalid", "Revision instruction must contain 1–2000 characters.");
        if (current.ModelIdentifier != modelIdentifier || current.ModelVersion != modelVersion)
            throw new DomainException("ai.model_mismatch", "Revision must retain the professor-confirmed exact model/version.");
        var currentReport = validation.Validate(current);
        if (currentReport.Blockers.Any(x => x.Code is "scenario_blueprint.sections_required" or "scenario_blueprint.size_limit"))
            throw new DomainException("ai.request_invalid", "Current blueprint has missing or oversized sections.");
        var catalog = Catalog(modelIdentifier, modelVersion);
        var original = ScenarioSections.Read(current, section);
        if (original.GetRawText().Length > 16000) throw new DomainException("ai.section_too_large", "Section context exceeds the external-provider limit.");
        var objectives = ScenarioSections.Read(current, "learning-objectives");
        string[] neighbors = section switch
        {
            "rules" => ["shocks", "starting-world", "decisions"],
            "learning-objectives" => ["rules", "shocks", "assessment"],
            "shocks" => ["rules", "starting-world"],
            "assessment" => ["rules", "shocks"],
            "roles" => ["decisions"], "decisions" => ["roles", "rules"],
            "starting-world" => ["shocks", "rules"], _ => []
        };
        var neighborContext = neighbors.ToDictionary(s => s, s => ScenarioSections.Read(current, s));
        neighborContext["modelCapabilities"] = JsonSerializer.SerializeToElement(catalog.Capabilities.Order(StringComparer.Ordinal).ToArray());
        var neighboring = JsonSerializer.SerializeToElement(neighborContext);
        if (original.GetRawText().Length + objectives.GetRawText().Length + neighboring.GetRawText().Length > 48000)
            throw new DomainException("ai.section_too_large", "Revision context exceeds the external-provider limit.");
        var provider = providers.GetConfiguredProvider();
        GenerationMetadata? total = null;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var directedInstruction = attempt == 1 ? instruction : instruction +
                " The previous revision did not materially change the section. Make a substantive change that satisfies the professor's instruction while preserving model compatibility. Do not merely paraphrase unchanged content.";
            var generated = await provider.ReviseScenarioSectionAsync(new(
                Context(catalog, new GenerateScenarioRequest("Section revision", modelIdentifier, modelVersion, current.RecommendedRounds)),
                section, directedInstruction, original, objectives, neighboring, attempt), ct);
            total = total is null ? generated.Metadata : generated.Metadata with {
                PromptTokens = total.PromptTokens + generated.Metadata.PromptTokens,
                CompletionTokens = total.CompletionTokens + generated.Metadata.CompletionTokens,
                EstimatedCostUsd = total.EstimatedCostUsd + generated.Metadata.EstimatedCostUsd,
                Elapsed = total.Elapsed + generated.Metadata.Elapsed };
            ScenarioPlanValidator.EnsureValid(generated.Plan, catalog);
            var constructed = builder.Build(generated.Plan, catalog);
            if (section is "rules" or "shocks")
            {
                var objectiveCodes = current.LearningObjectives.Select(x => x.Code).ToArray();
                constructed = constructed with {
                    Rules = constructed.Rules.Select(x => x with { LearningObjectiveCodes = objectiveCodes }).ToArray(),
                    ShockPool = constructed.ShockPool.Select(x => x with { LearningObjectiveCodes = objectiveCodes }).ToArray() };
            }
            if (section == "learning-objectives")
                constructed = constructed with { LearningObjectives = constructed.LearningObjectives.Select((o, i) =>
                    o with { Code = i < current.LearningObjectives.Count ? current.LearningObjectives[i].Code : $"REV_OBJ_{i + 1}" }).ToArray() };
            var proposed = ScenarioSections.Merge(current, constructed, section);
            var material = ScenarioRevisionEffectiveness.IsMaterial(current, proposed, section, instruction);
            var candidateSemantic = semantics.Validate(proposed);
            if (section == "rules" && candidateSemantic.Warnings.Any(w => w.Path.StartsWith("rules/", StringComparison.Ordinal) &&
                w.Code is "semantic.shock_intensity_text_mismatch" or "semantic.shock_text_mismatch" or "semantic.shock_direction_text_mismatch"))
                material = false;
            if (!material && attempt == 1) continue;
            // An ineffective preview must never masquerade as success or invalidate unchanged approvals.
            if (!material) proposed = current;
            var report = validation.Validate(proposed);
            var semantic = semantics.Validate(proposed);
            return new(section, expectedVersion, original, ScenarioSections.Read(proposed, section), proposed,
                report, semantic, material ? ScenarioSections.Dependents(section) : [], total,
                !material ? "RevisionNotMaterial" : report.IsValid && semantic.Blockers.Count == 0 ? "MaterialRevision" : "NeedsCorrection",
                attempt, !material ? new[] { new ScenarioPlanIssue("ai.revision_not_material", "No grounded effective section change after one bounded retry; edit manually or give a more specific instruction.", section, "Warning") }
                    .Concat(candidateSemantic.Warnings.Where(w => w.Path.StartsWith("rules/", StringComparison.Ordinal) && w.Code.Contains("mismatch", StringComparison.Ordinal))
                        .Select(w => new ScenarioPlanIssue(w.Code, w.Message, w.Path, w.Severity))).ToArray() : []);
        }
        throw new InvalidOperationException("Bounded revision attempts exhausted.");
    }

    public static void ValidateRequest(GenerateScenarioRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.ProfessorPrompt) || r.ProfessorPrompt.Length > 4000 ||
            r.DesiredRounds is < 1 or > 20 || r.RecommendedRounds is < 1 or > 20 ||
            (r.DesiredRounds.HasValue && r.RecommendedRounds.HasValue && r.DesiredRounds != r.RecommendedRounds) ||
            r.ClassSize is < 1 or > 500 || r.InstructionalConstraints?.Length > 2000 ||
            r.LearningLevel?.Length > 100 || r.Complexity?.Length > 100 || r.ModelIdentifier?.Length > 100 || r.ModelVersion?.Length > 30 ||
            (string.IsNullOrWhiteSpace(r.ModelIdentifier) && !string.IsNullOrWhiteSpace(r.ModelVersion)))
            throw new DomainException("ai.request_invalid", "Teaching request is missing required fields or exceeds supported bounds.");
    }
    private AuthoringCatalog Catalog(string identifier, string version)
    {
        if (version != "1.0.0" || identifier is not ("Economics.CompetitiveMarket" or "Economics.ShortRunMacro"))
            throw new AiProviderException(AiProviderErrorKind.UnsupportedModel, "No deterministic builder for exact model/version.");
        return catalogs.GetCatalog(identifier, version);
    }
    private static AiScenarioGenerationRequest Context(AuthoringCatalog c, GenerateScenarioRequest r) => new(c.ModelIdentifier,
        c.ModelVersion, r.ProfessorPrompt, c.Roles.Order(StringComparer.Ordinal).ToArray(), c.Actions.Order(StringComparer.Ordinal).ToArray(),
        c.ShockTypes.Order(StringComparer.Ordinal).ToArray(), c.StateVariables.Order(StringComparer.Ordinal).ToArray(),
        (c.AssessmentDimensions ?? new HashSet<string>()).Order(StringComparer.Ordinal).ToArray(), r.DesiredRounds ?? r.RecommendedRounds, r.Complexity, r.LearningLevel, r.ClassSize, r.InstructionalConstraints);
}
