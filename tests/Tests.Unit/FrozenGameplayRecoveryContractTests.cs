using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using SimulationPlatform.Application.Classrooms;

namespace Tests.Unit;

public sealed class FrozenGameplayRecoveryContractTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private static SessionRecoveryView ExistingShape() => new(Guid.NewGuid(), "Running", "Briefing", 1,
        "Economics.CompetitiveMarket", "1.0.0", null, [], [], [], null, 7, []);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(99)]
    public void Gameplay_is_explicitly_null_or_an_opaque_identifier_and_version(int version)
    {
        var view = ExistingShape() with
        { Gameplay = version == 0 ? null : new(version == 99 ? "Future.Unregistered" : "Honeyville.PairedQuotation", version) };
        var json = JsonSerializer.SerializeToElement(view, Options);
        Assert.True(json.TryGetProperty("gameplay", out var gameplay));
        if (version == 0) Assert.Equal(JsonValueKind.Null, gameplay.ValueKind);
        else
        {
            Assert.Equal(2, gameplay.EnumerateObject().Count());
            Assert.Equal(view.Gameplay!.Identifier, gameplay.GetProperty("identifier").GetString());
            Assert.Equal(version, gameplay.GetProperty("version").GetInt32());
        }
        var recovered = JsonSerializer.Deserialize<SessionRecoveryView>(JsonSerializer.Serialize(view, Options), Options)!;
        Assert.Equal(view.Gameplay, recovered.Gameplay); Assert.Equal(view.SessionId, recovered.SessionId);
    }

    private sealed record OlderConsumer(Guid SessionId, string Status, string Phase, int RoundNumber, long Version);

    [Fact]
    public void Additive_field_preserves_older_json_consumers_and_pre_C1_constructor_payloads()
    {
        var original = ExistingShape(); // Original constructor call remains source-compatible.
        var current = original with { Gameplay = new("Honeyville.PairedQuotation", 2) };
        var json = JsonSerializer.Serialize(current, Options);
        var old = JsonSerializer.Deserialize<OlderConsumer>(json, Options)!;
        Assert.Equal(current.SessionId, old.SessionId); Assert.Equal(current.Phase, old.Phase);
        Assert.Equal(current.RoundNumber, old.RoundNumber); Assert.Equal(current.Version, old.Version);

        var preC1 = JsonNode.Parse(json)!.AsObject(); preC1.Remove("gameplay");
        var recovered = JsonSerializer.Deserialize<SessionRecoveryView>(preC1.ToJsonString(), Options)!;
        Assert.Null(recovered.Gameplay); Assert.Equal(original.SessionId, recovered.SessionId);
    }
}
