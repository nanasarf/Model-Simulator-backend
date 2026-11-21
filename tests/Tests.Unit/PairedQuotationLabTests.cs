using System.Text.Json;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Simulations.Core.Contracts;
using SimulationPlatform.Simulations.Core.World;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket.World;

namespace Tests.Unit;

public sealed class PairedQuotationLabTests
{
    [Theory]
    [InlineData(100, 20, 1, 1, 60, 1, 0, 0)]
    [InlineData(20, 100, 1, 1, 0, 0, 1, 1)]
    [InlineData(44, 44, 1, 1, 44, 1, 0, 0)]
    [InlineData(0, 0, 1, 1, 0, 1, 0, 0)]
    [InlineData(100, 20, 3, 1, 60, 1, 2, 0)]
    public async Task Existing_pair_matching_and_midpoint_are_verified(int bid, int ask, int buyQuantity, int sellQuantity,
        int price, int quantity, int unmatchedBuyer, int unmatchedSeller)
    {
        var model = new CompetitiveMarketModel();
        var initial = await model.InitializeAsync(new(JsonSerializer.SerializeToElement(new MarketConfiguration()), 5), default);
        var actions = new[] { new RoundAction(MarketActions.SubmitBid, JsonSerializer.SerializeToElement(new { price = bid, quantity = buyQuantity })),
            new RoundAction(MarketActions.SubmitAsk, JsonSerializer.SerializeToElement(new { price = ask, quantity = sellQuantity })) };
        var result = await model.ExecuteRoundAsync(new(initial, actions, 5, 1), default);
        var last = result.State.GetProperty("lastResult");
        Assert.Equal(price, last.GetProperty("price").GetDecimal()); Assert.Equal(quantity, last.GetProperty("quantityExchanged").GetInt32());
        Assert.Equal(unmatchedBuyer, last.GetProperty("unmatchedDemand").GetInt32()); Assert.Equal(unmatchedSeller, last.GetProperty("unmatchedSupply").GetInt32());
        Assert.Equal(1, last.GetProperty("round").GetInt32());
        Assert.True(JsonElement.DeepEquals(result.State, (await model.ExecuteRoundAsync(new(initial, actions, 5, 1), default)).State));
        var filtered = new PairedQuotationLabPolicy().FilterVisibleState(JsonSerializer.SerializeToElement(new { round = 1, lastResult = last }));
        var projector = new CompetitiveMarketWorldProjector();
        var first = WorldSnapshotFactory.Create(Guid.Empty, Guid.Empty, "source", CompetitiveMarketWorldProjector.DefaultBinding,
            projector.Project(new(CompetitiveMarketWorldProjector.DefaultBinding, filtered)));
        var second = WorldSnapshotFactory.Create(Guid.Empty, Guid.Empty, "source", CompetitiveMarketWorldProjector.DefaultBinding,
            projector.Project(new(CompetitiveMarketWorldProjector.DefaultBinding, filtered)));
        Assert.Equal(first.ContentHash, second.ContentHash);
        var json = JsonSerializer.Serialize(filtered);
        foreach (var forbidden in new[] { "transactions", "consumerSurplus", "producerSurplus", "deadweightLoss", "causalExplanation", "inventory", "profit" })
            Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);
    }
    [Theory]
    [InlineData("[]")] [InlineData("null")] [InlineData("{\"price\":\"100\",\"quantity\":1}")]
    [InlineData("{\"price\":100,\"quantity\":1.5}")] [InlineData("{\"price\":-1,\"quantity\":1}")]
    [InlineData("{\"price\":10001,\"quantity\":1}")] [InlineData("{\"price\":100,\"quantity\":0}")]
    [InlineData("{\"price\":100,\"quantity\":1001}")]
    public async Task Malformed_or_out_of_range_orders_are_rejections_not_exceptions(string json)
    {
        var model = new CompetitiveMarketModel();
        var result = await model.ValidateActionAsync(new(JsonSerializer.SerializeToElement(new { }), MarketActions.SubmitBid,
            JsonSerializer.Deserialize<JsonElement>(json)), default);
        Assert.False(result.IsValid); Assert.Equal("market.order_invalid", result.ErrorCode);
    }
    [Fact]
    public async Task Aggregate_price_remains_the_existing_unweighted_mean_not_a_uniform_or_volume_weighted_price()
    {
        var model = new CompetitiveMarketModel();
        var initial = await model.InitializeAsync(new(JsonSerializer.SerializeToElement(new MarketConfiguration()), 2), default);
        var actions = new[] { new RoundAction(MarketActions.SubmitBid, JsonSerializer.SerializeToElement(new { price = 100, quantity = 1 })),
            new RoundAction(MarketActions.SubmitBid, JsonSerializer.SerializeToElement(new { price = 80, quantity = 3 })),
            new RoundAction(MarketActions.SubmitAsk, JsonSerializer.SerializeToElement(new { price = 20, quantity = 4 })) };
        var result = await model.ExecuteRoundAsync(new(initial, actions, 2, 1), default);
        Assert.Equal(55, result.State.GetProperty("lastResult").GetProperty("price").GetDecimal());
        Assert.Equal(4, result.State.GetProperty("lastResult").GetProperty("quantityExchanged").GetInt32());
    }
    [Fact]
    public void Legacy_role_and_manifest_json_omit_new_optional_fields()
    {
        var role = JsonSerializer.Serialize(new RoleManifest("R", "R", 0, 1, []), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.DoesNotContain("objectives", role);
        Assert.Equal(role, JsonSerializer.Serialize(JsonSerializer.Deserialize<RoleManifest>(role, new JsonSerializerOptions(JsonSerializerDefaults.Web)), new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}
