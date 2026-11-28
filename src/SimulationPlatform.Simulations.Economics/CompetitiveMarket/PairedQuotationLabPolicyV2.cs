using System.Text.Json;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Simulations.Economics.CompetitiveMarket;

public sealed class PairedQuotationLabPolicyV2 : IScenarioGameplayPolicy
{
    private readonly PairedQuotationLabPolicy baseline = new();
    public static ScenarioGameplayBinding PolicyBinding => new("Honeyville.PairedQuotation", 2);
    public ScenarioGameplayBinding Binding => PolicyBinding;
    public bool UsesConfirmationSlots => true;
    public static CompetitiveMarketTemplate Template => new("HONEYVILLE_PAIRED_QUOTATION_V2", "Honeyville Paired Quotation Laboratory — Confirmed Units",
        PairedQuotationLabPolicy.Template.Content with { GameplayPolicyVersion = 2,
            Briefing = "Confirm one unit quotation for your designated side. Confirmation is binding; only an instructor may reopen it before execution, with an audited reason. Concurrent conflicting confirmations from your account are commit-order dependent." });
    public void ValidateManifest(ScenarioManifest manifest)
    {
        baseline.ValidateManifest(manifest);
        if (manifest.Rules.Count != 0)
            throw new DomainException("market.lab_incompatible", "The introductory confirmation policy does not accept additional rules that could invalidate reopened opportunities.");
    }
    public void ValidateSubmission(ScenarioManifest manifest, string action, JsonElement payload, int existingCount)
    {
        baseline.ValidateSubmission(manifest, action, payload, 0);
        if (payload.GetProperty("quantity").GetInt32() != 1)
            throw new DomainException("market.quantity_fixed", "This introductory policy requires quantity exactly one.");
        // Effective-slot occupancy is enforced transactionally, not by historical row count.
    }
    public void ValidateExecution(ScenarioManifest manifest, IReadOnlyList<ActionSubmission> inputs)
    {
        baseline.ValidateExecution(manifest, inputs);
        foreach (var input in inputs) ValidateSubmission(manifest, input.ActionCode, input.Payload, 0);
    }
    public JsonElement FilterVisibleState(JsonElement visible) => baseline.FilterVisibleState(visible);
    public IReadOnlyDictionary<string, decimal> FilterMetrics(IReadOnlyDictionary<string, decimal> metrics) => baseline.FilterMetrics(metrics);
}
