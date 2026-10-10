using SimulationPlatform.Application.Ai;
using SimulationPlatform.Application.Rules;
using SimulationPlatform.Simulations.Core.Authoring;

namespace SimulationPlatform.Simulations.Economics.Authoring;

public sealed class ScenarioBlueprintValidationPipeline(ScenarioBlueprintValidator validator,
    IAuthoringCapabilityCatalog catalogs, IScenarioRuleCompiler compiler,
    IScenarioBlueprintAdapterRegistry adapters) : IScenarioBlueprintValidationPipeline
{
    public ScenarioBlueprintValidationReport Validate(ScenarioBlueprint blueprint)
    {
        var report = validator.Validate(blueprint);
        var blockers = report.Blockers.ToList();
        var warnings = report.Warnings.ToList();
        if (blockers.Any(x => x.Code is "scenario_blueprint.invalid_schema" or "scenario_blueprint.unsupported_model" or "scenario_blueprint.sections_required" or "scenario_blueprint.size_limit")) return report;
        var catalog = catalogs.GetCatalog(blueprint.ModelIdentifier, blueprint.ModelVersion);
        var compiled = blueprint.Rules.Select(x => compiler.Compile(x, catalog, blueprint.LearningObjectives.Select(o => o.Code).ToHashSet())).ToArray();
        blockers.AddRange(compiled.SelectMany(x => x.Blockers).Select(x => new BlueprintIssue(x.Code, x.Message, $"rules/{x.RuleId}/{x.Path}", x.Severity)));
        warnings.AddRange(compiled.SelectMany(x => x.Warnings).Select(x => new BlueprintIssue(x.Code, x.Message, $"rules/{x.RuleId}/{x.Path}", x.Severity)));
        if (!adapters.TryResolve(blueprint.ModelIdentifier, blueprint.ModelVersion, out var adapter))
            blockers.Add(new("scenario_blueprint.adapter_not_found", "No exact adapter is registered.", "modelVersion", "Blocker"));
        else if (compiled.All(x => x.IsValid))
        {
            var adapted = adapter.Adapt(blueprint, compiled.Select(x => x.CompiledRule!).ToArray());
            blockers.AddRange(adapted.Blockers.Select(x => new BlueprintIssue(x.Code, x.Message, x.Path, x.Severity)));
            warnings.AddRange(adapted.Warnings.Select(x => new BlueprintIssue(x.Code, x.Message, x.Path, x.Severity)));
        }
        return new(blockers.Count == 0, blockers, warnings);
    }
}
