using System.Text.Json;
using SimulationPlatform.Simulations.Core.Authoring;
using SimulationPlatform.Domain.Common;

namespace SimulationPlatform.Application.Ai;

public static class ScenarioSections
{
    public static readonly string[] All = ["overview", "learning-objectives", "roles", "decisions", "starting-world", "rules", "shocks", "assessment"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static string Normalize(string section) => section switch
    {
        "Overview" => "overview", "LearningObjectives" => "learning-objectives", "Roles" => "roles",
        "Decisions" => "decisions", "StartingWorld" => "starting-world", "Rules" => "rules",
        "Shocks" => "shocks", "AssessmentRubric" => "assessment", _ when All.Contains(section) => section,
        _ => throw new DomainException("ai.section_invalid", "Unsupported authoring section.")
    };
    public static JsonElement Read(ScenarioBlueprint b, string section) => JsonSerializer.SerializeToElement<object?>(Normalize(section) switch
    {
        "overview" => new { b.Title, b.Summary, b.StudentBriefing, b.InstructorNotes },
        "learning-objectives" => b.LearningObjectives, "roles" => b.Roles, "decisions" => b.Decisions,
        "starting-world" => b.StartingWorld, "rules" => b.Rules, "shocks" => b.ShockPool,
        "assessment" => b.AssessmentRubric, _ => null
    }, Json);
    public static ScenarioBlueprint Merge(ScenarioBlueprint current, ScenarioBlueprint proposed, string section) => Normalize(section) switch
    {
        "overview" => current with { Title = proposed.Title, Summary = proposed.Summary, StudentBriefing = proposed.StudentBriefing, InstructorNotes = proposed.InstructorNotes },
        "learning-objectives" => current with { LearningObjectives = proposed.LearningObjectives },
        "roles" => current with { Roles = proposed.Roles }, "decisions" => current with { Decisions = proposed.Decisions },
        "starting-world" => current with { StartingWorld = proposed.StartingWorld },
        "rules" => current with { Rules = proposed.Rules }, "shocks" => current with { ShockPool = proposed.ShockPool },
        "assessment" => current with { AssessmentRubric = proposed.AssessmentRubric }, _ => current
    };
    public static IReadOnlyList<string> Dependents(string section) => Normalize(section) switch
    {
        "overview" => ["learning-objectives", "assessment"], "learning-objectives" => ["rules", "shocks", "assessment"],
        "roles" => ["decisions", "rules", "assessment"], "decisions" => ["roles", "rules", "assessment"],
        "starting-world" => ["rules", "shocks", "assessment"], "rules" => ["shocks", "assessment"],
        "shocks" => ["starting-world", "rules", "assessment"], _ => []
    };
}
