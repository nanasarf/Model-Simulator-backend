using System.Text.RegularExpressions;

namespace SimulationPlatform.Domain.Authoring;

public sealed record EconomicText(string Path, string Text);
public sealed record EconomicShock(string Path, string Type, string Direction, string Severity);
public sealed record EconomicScenarioFacts(string ModelIdentifier, string? TeachingPrompt,
    IReadOnlyList<EconomicText> Texts, IReadOnlyList<EconomicShock> Shocks,
    IReadOnlyList<string> ActionCodes, string? Policy, decimal? ReferencePrice,
    decimal? PriceCeiling, decimal? PriceFloor, bool HasTaxOrSubsidy);
public sealed record EconomicReviewFinding(string Code, string Message, string Path);

/// <summary>Pure domain review of authoring claims against supplied model facts. Heuristic warnings,
/// not an economics oracle or a substitute for compiler/adapter validation. No provider or runtime access.</summary>
public sealed class EconomicSemanticReview
{
    private static bool Has(string text, string pattern) => Regex.IsMatch(text, pattern,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    public IReadOnlyList<EconomicReviewFinding> Review(EconomicScenarioFacts facts)
    {
        var findings = new List<EconomicReviewFinding>();
        void Warn(string code, string message, string path) => findings.Add(new("semantic." + code, message, path));
        var all = string.Join(" ", facts.Texts.Select(t => t.Text));
        var incomeRelevant = Has(facts.TeachingPrompt ?? all, @"\bincome\b") ||
            facts.TeachingPrompt is not null && Has(facts.TeachingPrompt, @"\b(inferior|normal) goods?\b");
        var market = facts.ModelIdentifier == "Economics.CompetitiveMarket";
        var macro = facts.ModelIdentifier == "Economics.ShortRunMacro";
        var demand = facts.Shocks.Where(s => s.Type == "demand_shock").ToArray();
        var supply = facts.Shocks.Where(s => s.Type == "supply_shock").ToArray();
        if (market && incomeRelevant && Has(facts.TeachingPrompt ?? all, @"\b(income increase|income increases|higher (?:consumer )?income|rising (?:consumer )?income)\b") &&
            (Has(all, @"\bnormal goods?\b") && demand.Any(s => s.Direction == "decrease") ||
             Has(all, @"\binferior goods?\b") && demand.Any(s => s.Direction == "increase")))
            Warn("income_direction_mismatch", "Income direction, good classification and scheduled demand direction must agree.", "shockPool");
        foreach (var text in facts.Texts)
        {
            var unqualifiedWelfareClaim = Regex.Split(text.Text, @"(?<=[.!?;])\s+|[\r\n]+")
                .Any(sentence => Has(sentence, @"deadweight[ -]?loss|\bDWL\b") &&
                    !Has(sentence, @"\b(no|not|without|limitations?|proxy|not equivalent)\b"));
            if (macro && unqualifiedWelfareClaim)
                Warn("unmodeled_welfare_claim", "ShortRunMacro does not measure deadweight loss. Remove measured-welfare claims or clearly identify an external theoretical discussion.", text.Path);
            var claimedIntensity = Regex.Match(text.Text, @"\b(mild|moderate|strong) (?:negative |positive |supply |demand )?shock\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (claimedIntensity.Success && facts.Shocks.Count > 0 &&
                !facts.Shocks.Any(s => s.Severity.Equals(claimedIntensity.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) &&
                !Has(text.Text, @"\b(if|hypothetical|compare intensities)\b"))
                Warn("shock_intensity_text_mismatch", "The text claims a shock intensity that is not configured. Presentation edits cannot silently change a neighboring shock.", text.Path);
            if ((market && !incomeRelevant || macro && !Has(facts.TeachingPrompt ?? "", @"\b(inferior|normal) goods?\b")) &&
                Has(text.Text, @"\b(normal|inferior) goods?\b|income elasticity of demand"))
                Warn("irrelevant_good_classification", "Normal/inferior-good classification is not grounded in the teaching context for this model.", text.Path);

            if (market)
            {
                if (demand.Length > 0 && Has(text.Text, @"\b(mov(?:e|es|ement|ing) along|quantity demanded (?:increases|rises) (?:because|due to) (?:higher|increased) income)\b") &&
                    !Has(text.Text, @"\b(not|rather than|distinguish|contrast|unlike)\b"))
                    Warn("movement_vs_shift", "An income/demand shock shifts the curve; distinguish that from a price-induced movement along an unchanged curve.", text.Path);

                if (supply.Length > 0 && demand.Length == 0 && Has(text.Text, @"\bdemand (?:increases|rises|shifts (?:right|outward))\b") &&
                    !Has(text.Text, @"\b(not|unlike|contrast|compare)\b"))
                    Warn("shock_text_mismatch", "This blueprint schedules a supply shock, not the demand increase claimed in the text.", text.Path);
                if (demand.Any(s => s.Direction == "decrease") && !demand.Any(s => s.Direction == "increase") &&
                    Has(text.Text, @"\bdemand (?:increases|rises|shifts (?:right|outward))\b") && !Has(text.Text, @"\b(not|unlike|contrast|compare)\b"))
                    Warn("shock_direction_text_mismatch", "Text claims rising demand, but the scheduled demand shock decreases demand.", text.Path);

                if (supply.Any(s => s.Direction == "decrease") && Has(text.Text, @"\b(higher|increased|rising) (?:production )?costs\b") &&
                    Has(text.Text, @"supply (?:increases|shifts (?:right|outward))|(?:price|prices) (?:falls?|decreases?)|(?:quantity|output) (?:rises?|increases?)") &&
                    !Has(text.Text, @"\b(not|unlike|contrast)\b"))
                    Warn("supply_cost_direction", "Higher production costs reduce supply; under the stated baseline assumptions price rises and equilibrium quantity falls.", text.Path);

                if (unqualifiedWelfareClaim)
                {
                    // A field named deadweightLoss is exposed by the finite-order engine. It is not proof
                    // of textbook inefficiency or a counterfactual welfare comparison for a cost shock.
                    if (!facts.HasTaxOrSubsidy && facts.Policy is null or "None")
                        Warn("ungrounded_deadweight_loss", "A competitive demand or supply shift alone does not establish deadweight loss. The model's finite-order welfare proxy does not measure that claimed inefficiency.", text.Path);
                    else
                        Warn("welfare_measurement_limit", "The model exposes a finite-order welfare proxy; qualify claims of measured textbook deadweight loss and specify the counterfactual.", text.Path);
                }
                if (incomeRelevant && Has(text.Text, @"\bincome (?:increase|increases|rises)|higher (?:consumer )?income\b"))
                {
                    if (Has(text.Text, @"\bnormal goods?\b") && demand.Any(s => s.Direction == "decrease") ||
                        Has(text.Text, @"\binferior goods?\b") && demand.Any(s => s.Direction == "increase"))
                        Warn("income_direction_mismatch", "For rising income, a normal good needs a demand increase and an inferior good a decrease. Review the configured direction.", text.Path);
                }
            }
            if (macro && Has(text.Text, @"(?:eliminate|solve|remove|avoid) (?:all |both |every )?(?:policy )?trade[ -]?offs|(?:reduce|lower) (?:inflation and unemployment|unemployment and inflation) simultaneously without"))
                Warn("policy_free_lunch", "Do not imply monetary/fiscal choices eliminate all supply-shock tradeoffs simultaneously.", text.Path);
        }
        if (macro && Has(all, @"\bstagflation\b"))
        {
            if (!facts.Shocks.Any(s => s.Type == "supply_disruption"))
                Warn("stagflation_supply_missing", "Stagflation design needs a negative supply disruption, or an explicit alternative mechanism.", "shockPool");
            if (!Has(all, @"inflation|price pressure") || !Has(all, @"unemployment|employment|weaker output|lower output|reduces output|output gap"))
                Warn("stagflation_pressures_missing", "Explain inflation pressure together with weaker output/employment.", "studentBriefing");
            if (!Has(all, @"trade[ -]?offs?|tension|balance") ||
                !facts.ActionCodes.Any(c => c is "SET_MONETARY_POLICY" or "SET_FISCAL_POLICY"))
                Warn("stagflation_tradeoff_missing", "Explain the competing policy objectives and provide a supported policy decision.", "decisions");
        }
        if (market && facts.ReferencePrice is { } price)
        {
            foreach (var text in facts.Texts.Where(t => Has(t.Text, @"\bbinding\b") && !Has(t.Text, @"\b(non[ -]?binding|not binding|whether|if)\b")))
            {
                if (Has(text.Text, @"price ceiling|\bceiling\b") && (facts.Policy != "PriceCeiling" || facts.PriceCeiling is not { } ceiling || ceiling <= 0 || ceiling >= price) ||
                    Has(text.Text, @"price floor|\bfloor\b") && (facts.Policy != "PriceFloor" || facts.PriceFloor is not { } floor || floor <= price))
                    Warn("price_control_binding_mismatch", "Claimed binding control conflicts with the configured baseline price relation; review shock-round conditions separately.", text.Path);
            }
        }
        return findings.DistinctBy(f => (f.Code, f.Path)).ToArray();
    }
}
