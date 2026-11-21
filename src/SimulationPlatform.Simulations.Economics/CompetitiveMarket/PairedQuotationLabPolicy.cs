using System.Text.Json;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Runtime;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket.World;

namespace SimulationPlatform.Simulations.Economics.CompetitiveMarket;

public sealed class PairedQuotationLabPolicy : IScenarioGameplayPolicy
{
    public static ScenarioGameplayBinding PolicyBinding => new("Honeyville.PairedQuotation", 1);
    public ScenarioGameplayBinding Binding => PolicyBinding;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public static CompetitiveMarketTemplate Template => new("HONEYVILLE_PAIRED_QUOTATION", "Honeyville Paired Quotation Laboratory",
        new("Investigate how submitted quotations match under the implemented midpoint mechanism. This is not a competitive-equilibrium or welfare experiment.",
            ["Predict whether submitted quotations match.", "Interpret the implemented price and exchanged quantity."],
            ["How does a quote differ from an independently assigned valuation?"], ["What does this mechanism not establish?"],
            new(BuyerCount: 1, SellerCount: 1, UnitsPerBuyer: 1, UnitsPerSeller: 1, MaximumRounds: 1), 1,
            [new("BUYER", true, true, ["Formulate a buyer quotation and explain the matching condition."]),
                new("SELLER", true, true, ["Formulate a seller quotation and interpret the resulting price."])],
            [MarketActions.SubmitBid, MarketActions.SubmitAsk], World: CompetitiveMarketWorldProjector.DefaultBinding, PairedQuotationLaboratory: true));
    public static readonly string[] Limitations = ["NotCompetitiveEquilibrium", "NoIndividualSettlement",
        "WelfareNotValidated", "NoPolicyExperiments", "NoShocks", "NoReasoningAssessment",
        "SubmissionPolicyRequiresReview", "MultipleQuotationsBlockLaboratoryExecution", "QuotesAreNotIndependentValuations"];

    public void ValidateManifest(ScenarioManifest manifest)
    {
        var c = manifest.ModelConfiguration.Deserialize<MarketConfiguration>(Options);
        if (manifest.ModelIdentifier != "Economics.CompetitiveMarket" || manifest.ModelVersion != "1.0.0" ||
            manifest.World != CompetitiveMarketWorldProjector.DefaultBinding || manifest.MaximumRounds != 1 ||
            c is null || c.Policy != MarketPolicyType.None || c.UnitTax != 0 || c.UnitSubsidy != 0 || c.PriceCeiling != 0 || c.PriceFloor != 0 ||
            c.ScheduledShocks is { Count: > 0 } || c.BuyerCount != 1 || c.SellerCount != 1 || c.UnitsPerBuyer != 1 || c.UnitsPerSeller != 1 ||
            c.DemandSlope <= 0 || c.SupplySlope <= 0 ||
            manifest.Roles.Count != 2 || !manifest.Roles.Any(x => x.Code == "BUYER" && x.MinimumParticipants == 1 && x.MaximumParticipants == 1 && x.Capabilities.Contains(MarketCapabilities.Bid)) ||
            !manifest.Roles.Any(x => x.Code == "SELLER" && x.MinimumParticipants == 1 && x.MaximumParticipants == 1 && x.Capabilities.Contains(MarketCapabilities.Ask)) ||
            manifest.Roles.Any(x => x.Code == "BUYER" && x.Capabilities.Contains(MarketCapabilities.Ask) || x.Code == "SELLER" && x.Capabilities.Contains(MarketCapabilities.Bid)) ||
            manifest.Actions.Count != 2 || !manifest.Actions.Any(x => x.Code == MarketActions.SubmitBid && x.RequiredCapability == MarketCapabilities.Bid && x.AvailablePhases.SetEquals(["Decision"])) ||
            !manifest.Actions.Any(x => x.Code == MarketActions.SubmitAsk && x.RequiredCapability == MarketCapabilities.Ask && x.AvailablePhases.SetEquals(["Decision"])))
            throw new DomainException("market.lab_incompatible", "The laboratory requires the Honeyville-bound v1 model, two quotation roles, one period, no policies or shocks, and one configured synthetic unit per side.");
        var expected = new Dictionary<string, string[]> { ["Briefing"] = ["Decision"], ["Decision"] = ["Locked"],
            ["Locked"] = ["Simulation"], ["Simulation"] = ["Results"], ["Results"] = ["Reflection"], ["Reflection"] = ["Briefing", "Completed"] };
        if (!manifest.Phases.SequenceEqual(["Briefing", "Decision", "Locked", "Simulation", "Results", "Reflection", "Completed"]) ||
            manifest.AllowedTransitions.Count != expected.Count || expected.Any(x => !manifest.AllowedTransitions.TryGetValue(x.Key, out var actual) || !actual.SetEquals(x.Value)) ||
            manifest.ReadinessRequiredPhases is null || !manifest.ReadinessRequiredPhases.SetEquals(["Decision"]) ||
            manifest.Roles.Any(r => r.Capabilities.Except(r.Code == "BUYER" ? new[] { MarketCapabilities.Bid, MarketCapabilities.ViewBuyerInfo } :
                new[] { MarketCapabilities.Ask, MarketCapabilities.ViewSellerInfo }).Any()))
            throw new DomainException("market.lab_incompatible", "Laboratory lifecycle and role grants must match the published structured experiment.");
    }
    public void ValidateSubmission(ScenarioManifest manifest, string action, JsonElement payload, int existingCount)
    {
        // Preserve native feasible decisions until D3 has explicit approval. No hidden last-wins policy.
        if (action is not (MarketActions.SubmitBid or MarketActions.SubmitAsk) || payload.ValueKind != JsonValueKind.Object ||
            !payload.TryGetProperty("price", out var p) || p.ValueKind != JsonValueKind.Number || !p.TryGetDecimal(out var price) || price < 0 || price > 10000 ||
            !payload.TryGetProperty("quantity", out var q) || q.ValueKind != JsonValueKind.Number || !q.TryGetInt32(out var quantity) || quantity < 1 || quantity > 1000)
            throw new DomainException("market.order_invalid", "Price must be 0–10000 and quantity an integer 1–1000.");
    }
    public void ValidateExecution(ScenarioManifest manifest, IReadOnlyList<ActionSubmission> inputs)
    {
        if (!inputs.Any(x => x.ActionCode == MarketActions.SubmitBid) || !inputs.Any(x => x.ActionCode == MarketActions.SubmitAsk))
            throw new DomainException("market.quotes_required", "Both buyer and seller quotations are required; the laboratory does not silently use synthetic fallback.");
        if (inputs.Count(x => x.ActionCode == MarketActions.SubmitBid) != 1 || inputs.Count(x => x.ActionCode == MarketActions.SubmitAsk) != 1)
            throw new DomainException("market.lab_ambiguous_quotations", "Multiple quotations require an approved amendment/opportunity policy. No first/last-submission winner is inferred.");
        foreach (var input in inputs) ValidateSubmission(manifest, input.ActionCode, input.Payload, 0);
    }
    public JsonElement FilterVisibleState(JsonElement visible)
    {
        var result = new Dictionary<string, object?>();
        if (visible.TryGetProperty("round", out var round)) result["round"] = round.Clone();
        result["lastResult"] = null;
        if (visible.TryGetProperty("lastResult", out var last) && last.ValueKind == JsonValueKind.Object)
            result["lastResult"] = new[] { "round", "price", "quantityExchanged", "unmatchedDemand", "unmatchedSupply" }
                .Where(key => last.TryGetProperty(key, out _)).ToDictionary(key => key, key => last.GetProperty(key).Clone());
        foreach (var key in new[] { "buyerInformation", "sellerInformation" })
            if (visible.TryGetProperty(key, out var information)) result[key] = information.Clone();
        return JsonSerializer.SerializeToElement(result, Options);
    }
    public IReadOnlyDictionary<string, decimal> FilterMetrics(IReadOnlyDictionary<string, decimal> metrics) =>
        metrics.Where(x => x.Key is "price" or "quantity").ToDictionary(x => x.Key, x => x.Value);
}
