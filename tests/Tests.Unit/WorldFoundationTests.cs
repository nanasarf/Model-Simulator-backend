using System.Globalization;
using System.Text.Json;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Infrastructure.World;
using SimulationPlatform.Simulations.Core.Contracts;
using SimulationPlatform.Simulations.Core.World;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket.World;
using SimulationPlatform.Simulations.Economics.Macroeconomics;
using SimulationPlatform.Simulations.Economics.SupplyDemand;

namespace Tests.Unit;

public sealed class WorldFoundationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task All_existing_models_execute_without_any_world_registration()
    {
        var registry = new WorldProjectorRegistry([]);
        foreach (ISimulationModel model in new ISimulationModel[] { new SupplyDemandModel(), new ShortRunMacroModel(), new CompetitiveMarketModel() })
        {
            Assert.Null(registry.Resolve(model.Descriptor.Identifier, model.Descriptor.Version, CompetitiveMarketWorldProjector.DefaultBinding));
            var initial = await model.InitializeAsync(new(JsonSerializer.SerializeToElement(new { }), 17), default);
            var result = await model.ExecuteRoundAsync(new(initial, [], 17, 1), default);
            Assert.Equal(JsonValueKind.Object, result.State.ValueKind);
            Assert.NotEmpty(result.Metrics);
        }
    }

    [Fact]
    public void Legacy_manifest_round_trips_without_adding_world_property()
    {
        const string legacy = """
            {"modelIdentifier":"test","modelVersion":"1","configurationVersion":1,"modelConfiguration":{},"phases":["Decision"],"allowedTransitions":{},"roles":[],"actions":[],"rules":[],"readinessRequiredPhases":null,"maximumRounds":null,"presentation":null}
            """;
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(legacy, JsonOptions)!;
        Assert.Null(manifest.World);
        Assert.Equal(legacy.Trim(), JsonSerializer.Serialize(manifest, JsonOptions));
        var bound = manifest with { World = CompetitiveMarketWorldProjector.DefaultBinding };
        Assert.Equal(bound.World, JsonSerializer.Deserialize<ScenarioManifest>(JsonSerializer.Serialize(bound, JsonOptions), JsonOptions)!.World);
    }

    [Fact]
    public void Registry_requires_exact_model_projector_schema_and_template_versions()
    {
        var projector = new CompetitiveMarketWorldProjector();
        var registry = new WorldProjectorRegistry([projector]);
        var binding = CompetitiveMarketWorldProjector.DefaultBinding;
        Assert.Same(projector, registry.Resolve("Economics.CompetitiveMarket", "1.0.0", binding));
        Assert.Null(registry.Resolve("Economics.ShortRunMacro", "1.0.0", binding));
        Assert.Null(registry.Resolve("Economics.CompetitiveMarket", "2.0.0", binding));
        Assert.Null(registry.Resolve("Economics.CompetitiveMarket", "1.0.0", binding with { ProjectorVersion = "2.0.0" }));
        Assert.Null(registry.Resolve("Economics.CompetitiveMarket", "1.0.0", binding with { SchemaVersion = 2 }));
        Assert.Null(registry.Resolve("Economics.CompetitiveMarket", "1.0.0", binding with { TemplateHash = new string('0', 64) }));
        Assert.Throws<ArgumentException>(() => new WorldProjectorRegistry([projector, projector]));
    }

    [Fact]
    public async Task Market_projection_is_repeatable_culture_invariant_and_excludes_private_state()
    {
        var model = new CompetitiveMarketModel();
        var state = await model.InitializeAsync(new(JsonSerializer.SerializeToElement(new MarketConfiguration()), 4), default);
        var result = await model.ExecuteRoundAsync(new(state,
            [new(MarketActions.SubmitBid, JsonSerializer.SerializeToElement(new { price = 31.25m, quantity = 2 })),
             new(MarketActions.SubmitAsk, JsonSerializer.SerializeToElement(new { price = 20m, quantity = 2 }))], 4, 1), default);
        var view = await model.GenerateVisibleStateAsync(new(result.State, new HashSet<string> { MarketCapabilities.ViewBuyerInfo }), default);
        var context = new WorldProjectionContext(CompetitiveMarketWorldProjector.DefaultBinding, view);
        var projector = new CompetitiveMarketWorldProjector();
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var first = JsonSerializer.Serialize(projector.Project(context), JsonOptions);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var second = JsonSerializer.Serialize(projector.Project(context), JsonOptions);
            Assert.Equal(first, second);
            Assert.Contains("25.625", first);
            foreach (var secret in new[] { "buyerInformation", "valuation", "sellerCost", "transactions", "configuration", "consumerSurplus" })
                Assert.DoesNotContain(secret, first, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(projector.Project(context).Cues);
        }
        finally { CultureInfo.CurrentCulture = originalCulture; }
    }

    [Fact]
    public void Snapshot_canonicalizes_unordered_components_and_preserves_decimal_contracts()
    {
        var session = Guid.NewGuid(); var team = Guid.NewGuid();
        WorldEntity Entity(string id) => new(id, "building", "town", new(1.25m, 2.5m), new("board", "default"),
            [new("z", "12345678901234567890.125", "units"), new("a", "2", "units")]);
        var a = Entity("a"); var b = Entity("b");
        var binding = CompetitiveMarketWorldProjector.DefaultBinding;
        var first = WorldSnapshotFactory.Create(session, team, "source", binding, new([new("town", 0, 0, 10, 10)], [b, a], []));
        var second = WorldSnapshotFactory.Create(session, team, "source", binding,
            new([new("town", 0, 0, 10, 10)], [a with { Indicators = a.Indicators.Reverse().ToArray() }, b], []));
        var json = JsonSerializer.Serialize(first, JsonOptions);
        Assert.Equal(json, JsonSerializer.Serialize(second, JsonOptions));
        var restored = JsonSerializer.Deserialize<WorldSnapshot>(json, JsonOptions)!;
        Assert.Equal(first.ContentHash, restored.ContentHash);
        Assert.Equal("12345678901234567890.125", restored.Entities[0].Indicators[1].Value);
        Assert.Equal(1.25m, restored.Entities[0].Transform.X);
        Assert.DoesNotContain("revision", json, StringComparison.OrdinalIgnoreCase);
        var cue = new WorldCue("cue-1", "activity", "a", 1000);
        Assert.Equal(cue, JsonSerializer.Deserialize<WorldCue>(JsonSerializer.Serialize(cue, JsonOptions), JsonOptions));
        Assert.Throws<ArgumentException>(() => WorldSnapshotFactory.Create(session, team, "source", binding,
            new([new("town", 0, 0, 10, 10)], [a, a], [])));
    }
}
