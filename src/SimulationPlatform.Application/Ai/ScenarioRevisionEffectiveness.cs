using System.Text.Json;
using System.Text.RegularExpressions;
using SimulationPlatform.Simulations.Core.Authoring;

namespace SimulationPlatform.Application.Ai;

/// <summary>Conservative bounded equivalence checks; IDs, JSON ordering and formatting do not prove effectiveness.</summary>
public static class ScenarioRevisionEffectiveness
{
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static bool Same(JsonElement a, JsonElement b) => JsonElement.DeepEquals(Canonical(a), Canonical(b));
    private static JsonElement Canonical(JsonElement element)
    {
        object? Value(JsonElement x) => x.ValueKind switch
        {
            JsonValueKind.Object => x.EnumerateObject().Where(p => p.Name != "id")
                .OrderBy(p => p.Name, StringComparer.Ordinal).ToDictionary(p => p.Name, p => Value(p.Value)),
            JsonValueKind.Array => x.EnumerateArray().Select(Value).ToArray(),
            JsonValueKind.String => Spaces.Replace(x.GetString()!.Trim().ToLowerInvariant(), " "),
            JsonValueKind.Number => x.GetDecimal(), JsonValueKind.True => true, JsonValueKind.False => false, _ => null
        };
        return JsonSerializer.SerializeToElement(Value(element));
    }
    public static bool IsMaterial(ScenarioBlueprint current, ScenarioBlueprint proposed, string section, string instruction)
    {
        section = ScenarioSections.Normalize(section);
        if (Same(ScenarioSections.Read(current, section), ScenarioSections.Read(proposed, section))) return false;
        // The compiler currently compiles conditions and triggers; effect metadata cannot change model physics.
        if (section == "rules" && Regex.IsMatch(instruction,
            @"\b(behavior|behaviour|restrict|prevent|disable|prohibit)\b|change (?:the )?(?:equilibrium|outcomes?)|only allow",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
            return !Same(JsonSerializer.SerializeToElement(current.Rules.Select(r => new { r.Trigger, r.Conditions })),
                JsonSerializer.SerializeToElement(proposed.Rules.Select(r => new { r.Trigger, r.Conditions })));
        if (section == "shocks")
        {
            var round = Regex.Match(instruction, @"\bround\s+(\d{1,2})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (round.Success && int.TryParse(round.Groups[1].Value, out var requestedRound) &&
                !proposed.ShockPool.Any(s => s.SuggestedRound == requestedRound && !current.ShockPool.Any(o => o.Code == s.Code && o.SuggestedRound == requestedRound))) return false;
            var intensity = Regex.Match(instruction, @"\b(mild|moderate|strong)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (intensity.Success && !proposed.ShockPool.Any(s => s.Severity.Equals(intensity.Value, StringComparison.OrdinalIgnoreCase))) return false;
            return !Same(JsonSerializer.SerializeToElement(current.ShockPool.Select(s => new { s.Type, s.Severity, s.SuggestedRound, s.Effects })),
                JsonSerializer.SerializeToElement(proposed.ShockPool.Select(s => new { s.Type, s.Severity, s.SuggestedRound, s.Effects })));
        }
        // Ignore reordering or paraphrase-like cosmetic churn in Rules; new observation/guidance or a
        // supported condition change may be material. Text simplification is allowed for objectives.
        if (section == "rules")
        {
            var oldText = string.Join(" ", current.Rules.Select(r => r.Description + " " + r.Explanation));
            var newText = string.Join(" ", proposed.Rules.Select(r => r.Description + " " + r.Explanation));
            HashSet<string> Words(string text) => Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{N}]+")
                .Select(m => m.Value).Where(w => w.Length > 3).ToHashSet();
            var oldWords = Words(oldText); var newWords = Words(newText);
            var union = oldWords.Union(newWords).Count();
            if (union > 0 && (double)oldWords.Intersect(newWords).Count() / union > .92 &&
                Same(JsonSerializer.SerializeToElement(current.Rules.Select(r => new { r.Trigger, r.Conditions, r.Effects })),
                     JsonSerializer.SerializeToElement(proposed.Rules.Select(r => new { r.Trigger, r.Conditions, r.Effects })))) return false;
        }
        return true;
    }
}
