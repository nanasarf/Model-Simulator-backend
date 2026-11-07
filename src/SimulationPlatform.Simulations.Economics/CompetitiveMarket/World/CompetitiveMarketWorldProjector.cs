using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SimulationPlatform.Simulations.Core.World;

namespace SimulationPlatform.Simulations.Economics.CompetitiveMarket.World;

public sealed class CompetitiveMarketWorldProjector : IWorldProjector
{
    // This versioned definition is a bootstrap board, not a finished Honeyville map/asset pack.
    private const string Definition = "honeyville.market-foundation:1;town:0,0,2048,1536;market.hall:768,640;market-board:default";
    public static WorldBinding DefaultBinding => new("honeyville.market-foundation", "1.0.0",
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Definition))),
        "Economics.CompetitiveMarket.World", "1.0.0");

    public WorldProjectorDescriptor Descriptor => new("Economics.CompetitiveMarket.World", "1.0.0", "Economics.CompetitiveMarket", "1.0.0");
    public bool Supports(WorldBinding binding) => binding == DefaultBinding;

    public WorldProjectionResult Project(WorldProjectionContext context)
    {
        if (!Supports(context.Binding)) throw new ArgumentException("Unsupported world binding.", nameof(context));
        var indicators = new List<WorldIndicator>();
        var state = context.VisibleModelState;
        if (state.TryGetProperty("round", out var round) && round.TryGetInt32(out var number))
            indicators.Add(new("round", number.ToString(CultureInfo.InvariantCulture), "round"));
        if (state.TryGetProperty("lastResult", out var result) && result.ValueKind == JsonValueKind.Object)
        {
            // Never serialize raw result data: transactions contain private valuations and costs.
            foreach (var (property, unit) in new[] { ("price", "model-price"), ("quantityExchanged", "units"),
                ("unmatchedDemand", "units"), ("unmatchedSupply", "units") })
                if (result.TryGetProperty(property, out var value) && value.TryGetDecimal(out var amount))
                    indicators.Add(new(property, amount.ToString("G29", CultureInfo.InvariantCulture), unit));
        }
        return new([new("town", 0, 0, 2048, 1536)],
            [new("market.hall", "building", "town", new(768, 640), new("market-board", "default"), indicators)],
            []); // A bootstrap never replays historical transient cues.
    }
}
