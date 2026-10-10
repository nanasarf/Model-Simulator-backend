using System.Text.Json;
using SimulationPlatform.Simulations.Core.Contracts;

namespace SimulationPlatform.Simulations.Core.Authoring;

public interface IAuthoringCapabilityCatalog
{
    AuthoringCatalog GetCatalog(string modelIdentifier, string modelVersion);
}
public sealed record AuthoringCatalog(string ModelIdentifier, string ModelVersion, IReadOnlySet<string> Roles,
    IReadOnlySet<string> Capabilities, IReadOnlySet<string> Actions, IReadOnlySet<string> Phases,
    IReadOnlySet<string> StateVariables, IReadOnlySet<string> ShockTypes,
    IReadOnlySet<string>? Indicators = null, IReadOnlySet<string>? RuleOperators = null,
    IReadOnlySet<string>? EffectDirections = null, IReadOnlySet<string>? IntensityLevels = null,
    IReadOnlySet<string>? AssessmentDimensions = null);

public sealed class ScenarioBlueprintValidator(IAuthoringCapabilityCatalog catalogs)
{
    public ScenarioBlueprintValidationReport Validate(ScenarioBlueprint blueprint)
    {
        var errors = new List<BlueprintIssue>();
        if (blueprint.SchemaVersion is not "1.0") errors.Add(new("scenario_blueprint.invalid_schema", "Unsupported schema version.", "schemaVersion", "Blocker"));
        AuthoringCatalog catalog;
        try { catalog = catalogs.GetCatalog(blueprint.ModelIdentifier, blueprint.ModelVersion); }
        catch { errors.Add(new("scenario_blueprint.unsupported_model", "The simulation model/version is not registered.", "modelIdentifier", "Blocker")); return new(false, errors, []); }
        if (string.IsNullOrWhiteSpace(blueprint.Title)) errors.Add(new("scenario_blueprint.title_required", "Title is required.", "title", "Blocker"));
        if (blueprint.RecommendedRounds is < 1 or > 20) errors.Add(new("scenario_blueprint.rounds_invalid", "Recommended rounds must be 1–20.", "recommendedRounds", "Blocker"));
        if (blueprint.LearningObjectives is null || blueprint.Roles is null || blueprint.Decisions is null || blueprint.Rules is null || blueprint.ShockPool is null)
        { errors.Add(new("scenario_blueprint.sections_required", "Required blueprint sections cannot be null.", "$", "Blocker")); return new(false, errors, []); }
        if (blueprint.LearningObjectives.Any(x => x is null) || blueprint.Roles.Any(x => x is null || x.DecisionCodes is null || x.VisibleIndicatorCodes is null || x.Responsibilities is null) ||
            blueprint.Decisions.Any(x => x is null || x.AllowedRoleCodes is null || x.AvailablePhases is null || x.IntensityOptions is null) ||
            blueprint.Rules.Any(x => x is null || x.LearningObjectiveCodes is null) || blueprint.ShockPool.Any(x => x is null || x.LearningObjectiveCodes is null) ||
            (blueprint.AssessmentRubric is not null && (blueprint.AssessmentRubric.Dimensions is null || blueprint.AssessmentRubric.Dimensions.Any(x => x is null))))
        { errors.Add(new("scenario_blueprint.sections_required", "Nested blueprint sections cannot be null.", "$", "Blocker")); return new(false, errors, []); }
        if (blueprint.Roles.Count > 16 || blueprint.Decisions.Count > 16 || blueprint.Rules.Count > 32 || blueprint.ShockPool.Count > 16 || blueprint.LearningObjectives.Count > 16)
        { errors.Add(new("scenario_blueprint.size_limit", "Blueprint exceeds bounded authoring limits.", "$", "Blocker")); return new(false, errors, []); }
        var objectiveCodes = blueprint.LearningObjectives.Select(x => x.Code).ToHashSet();
        if (objectiveCodes.Count != blueprint.LearningObjectives.Count || blueprint.Roles.Select(x => x.Code).Distinct().Count() != blueprint.Roles.Count ||
            blueprint.Decisions.Select(x => x.Code).Distinct().Count() != blueprint.Decisions.Count || blueprint.Rules.Select(x => x.Id).Distinct().Count() != blueprint.Rules.Count)
            errors.Add(new("scenario_blueprint.duplicate_code", "Section codes/IDs must be unique.", "$", "Blocker"));
        foreach (var shock in blueprint.ShockPool)
        {
            if (!catalog.ShockTypes.Contains(shock.Type)) errors.Add(new("scenario_blueprint.unsupported_shock", "Shock type is not in the exact catalog.", "shockPool", "Blocker"));
            if (shock.Severity is not ("Mild" or "Moderate" or "Strong") || shock.SuggestedRound is < 1 || shock.SuggestedRound > blueprint.RecommendedRounds)
                errors.Add(new("scenario_blueprint.shock_invalid", "Shock timing or intensity is invalid.", "shockPool", "Blocker"));
            if (shock.LearningObjectiveCodes.Any(x => !objectiveCodes.Contains(x))) errors.Add(new("scenario_blueprint.objective_unknown", "Shock references unknown objectives.", "shockPool", "Blocker"));
        }
        foreach (var dimension in blueprint.AssessmentRubric?.Dimensions ?? [])
            if (catalog.AssessmentDimensions?.Contains(dimension.Code) != true || dimension.MaximumScore <= 0)
                errors.Add(new("scenario_blueprint.assessment_invalid", "Unsupported rubric dimension or invalid maximum.", "assessmentRubric", "Blocker"));
        foreach (var role in blueprint.Roles)
        {
            if (!catalog.Roles.Contains(role.Code)) errors.Add(new("scenario_blueprint.unsupported_role", $"Role '{role.Code}' is not supported.", "roles", "Blocker"));
            if (role.MaximumParticipants < Math.Max(1, role.MinimumParticipants)) errors.Add(new("scenario_blueprint.role_capacity_invalid", "Role capacity is invalid.", "roles", "Blocker"));
            if (role.DecisionCodes.Any(x => !blueprint.Decisions.Any(d => d.Code == x))) errors.Add(new("scenario_blueprint.decision_reference_invalid", "Role references unknown decision.", "roles", "Blocker"));
            if (role.VisibleIndicatorCodes.Any(x => catalog.Indicators?.Contains(x) != true)) errors.Add(new("scenario_blueprint.indicator_invalid", "Unsupported visible indicator.", "roles", "Blocker"));
        }
        var roleCodes = blueprint.Roles.Select(x=>x.Code).ToHashSet();
        foreach (var decision in blueprint.Decisions)
        {
            if (!catalog.Actions.Contains(decision.Code)) errors.Add(new("scenario_blueprint.unsupported_action", $"Action '{decision.Code}' is not supported.", "decisions", "Blocker"));
            if (!catalog.Capabilities.Contains(decision.RequiredCapabilityCode)) errors.Add(new("scenario_blueprint.unsupported_capability", $"Capability '{decision.RequiredCapabilityCode}' is not supported.", "decisions", "Blocker"));
            if (decision.AllowedRoleCodes.Any(x=>!roleCodes.Contains(x))) errors.Add(new("scenario_blueprint.role_reference_invalid", "Decision references an unknown role.", "decisions", "Blocker"));
            if (decision.AllowedRoleCodes.Count == 0 || decision.AvailablePhases.Any(x => !catalog.Phases.Contains(x))) errors.Add(new("scenario_blueprint.decision_invalid", "Decision requires a role and supported phases.", "decisions", "Blocker"));
        }
        return new(errors.Count == 0, errors, []);
    }
}
