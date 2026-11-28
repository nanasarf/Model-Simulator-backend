using System.Text.Json;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Simulations.Core.Contracts;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;

namespace Tests.Unit;

public sealed class DecisionSlotPolicyTests
{
    [Theory]
    [InlineData(2)] [InlineData(1000)]
    public async Task Fixed_units_are_v2_scenario_constraints_not_a_change_to_native_mathematics(int quantity)
    {
        var model = new CompetitiveMarketModel();
        var state = await model.InitializeAsync(new(JsonSerializer.SerializeToElement(new MarketConfiguration()), 1), default);
        var payload = JsonSerializer.SerializeToElement(new { price = 100, quantity });
        Assert.True((await model.ValidateActionAsync(new(state, MarketActions.SubmitBid, payload), default)).IsValid);
        var legacy = PairedQuotationLabPolicy.Template.Content;
        var manifest = new ScenarioManifest("Economics.CompetitiveMarket", "1.0.0", 1, JsonSerializer.SerializeToElement(legacy.Configuration),
            [], new Dictionary<string, HashSet<string>>(), [], [], [], World: legacy.World);
        new PairedQuotationLabPolicy().ValidateSubmission(manifest, MarketActions.SubmitBid, payload, 10);
        var error = Assert.Throws<DomainException>(() => new PairedQuotationLabPolicyV2().ValidateSubmission(manifest, MarketActions.SubmitBid, payload, 0));
        Assert.Equal("market.quantity_fixed", error.Code);
    }
    [Fact]
    public void Only_explicit_v2_selection_enables_confirmations_and_null_version_is_omitted()
    {
        IScenarioGameplayPolicy legacy = new PairedQuotationLabPolicy(); IScenarioGameplayPolicy current = new PairedQuotationLabPolicyV2();
        Assert.False(legacy.UsesConfirmationSlots); Assert.True(current.UsesConfirmationSlots);
        Assert.Equal(1, legacy.Binding.Version); Assert.Equal(2, current.Binding.Version);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Assert.DoesNotContain("gameplayPolicyVersion", JsonSerializer.Serialize(PairedQuotationLabPolicy.Template.Content, options));
        Assert.Contains("\"gameplayPolicyVersion\":2", JsonSerializer.Serialize(PairedQuotationLabPolicyV2.Template.Content, options));
        Assert.True(CompetitiveMarketAuthoring.ValidateContent(PairedQuotationLabPolicyV2.Template.Content).CanPublish);
        Assert.False(CompetitiveMarketAuthoring.ValidateContent(PairedQuotationLabPolicyV2.Template.Content with { GameplayPolicyVersion = 99 }).CanPublish);
        Assert.False(CompetitiveMarketAuthoring.ValidateContent(PairedQuotationLabPolicyV2.Template.Content with { PairedQuotationLaboratory = false }).CanPublish);
    }
}
