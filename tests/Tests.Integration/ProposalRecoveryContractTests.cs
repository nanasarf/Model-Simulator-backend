using System.Net;
using System.Text.Json;
using SimulationPlatform.Simulations.Core.Authoring;

namespace Tests.Integration;

public sealed class ProposalRecoveryContractTests(AiMvp1ProposalFixture fixture) : IClassFixture<AiMvp1ProposalFixture>
{
    [Theory]
    [InlineData("Economics.CompetitiveMarket")]
    [InlineData("Economics.ShortRunMacro")]
    public async Task Legacy_persistence_round_trips_nested_camelCase_and_validation_freshness(string model)
    {
        var client = fixture.Client(fixture.InstructorA);
        var blueprint = model.Contains("Macro") ? ScenarioBlueprintFixtures.ValidShortRunMacro() : ScenarioBlueprintFixtures.ValidCompetitiveMarket();
        var created = await client.ReadJsonAsync(await client.CreateAsync(blueprint));
        var id = created.GetProperty("id").GetGuid();
        // Existing persistence format intentionally remains PascalCase.
        Assert.Contains("\"LearningObjectives\"", (await fixture.Persistence.GetProposalAsync(id))!.CurrentBlueprintJson);
        var get = await client.ReadJsonAsync(await client.GetAsync(id));
        Assert.Equal(JsonValueKind.Null, get.GetProperty("validationSnapshot").ValueKind);
        var wire = get.GetProperty("blueprint");
        Assert.False(wire.TryGetProperty("Title", out _));
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(blueprint, new JsonSerializerOptions(JsonSerializerDefaults.Web)), wire));
        var restored = wire.Deserialize<ScenarioBlueprint>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var edited = restored with { Title = "Edited after reload", Roles = restored.Roles.Select(r => r with { Description = "Nested edit" }).ToArray() };
        Assert.Equal(HttpStatusCode.OK, (await client.UpdateAsync(id, 1, edited)).StatusCode);
        var reload = await client.ReadJsonAsync(await client.GetAsync(id));
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(edited, new JsonSerializerOptions(JsonSerializerDefaults.Web)), reload.GetProperty("blueprint")));
        var validation = await client.ReadJsonAsync(await client.ValidateAsync(id));
        Assert.Equal(2, validation.GetProperty("proposalVersion").GetInt64());
        Assert.True(validation.TryGetProperty("semanticWarnings", out _));
        var validated = await client.ReadJsonAsync(await client.GetAsync(id));
        Assert.True(validated.GetProperty("validationSnapshot").GetProperty("isCurrent").GetBoolean());
        await client.ApproveSectionAsync(id, "overview", 2);
        var reviewed = await client.ReadJsonAsync(await client.GetAsync(id));
        Assert.Equal("Approved", reviewed.GetProperty("sections").GetProperty("overview").GetString());
        Assert.False(reviewed.GetProperty("validationSnapshot").GetProperty("isCurrent").GetBoolean());
    }

    [Fact]
    public async Task Rules_change_persists_stale_dependencies_and_preserves_unrelated_approval()
    {
        var client = fixture.Client(fixture.InstructorA);
        var original = ScenarioBlueprintFixtures.ValidCompetitiveMarket();
        var created = await client.ReadJsonAsync(await client.CreateAsync(original));
        var id = created.GetProperty("id").GetGuid();
        await client.ApproveSectionAsync(id, "overview", 1);
        var rule = new RuleBlueprint("review-rule", "Observe", "Compare observations", "RoundEnd",
            JsonSerializer.SerializeToElement(new { }), JsonSerializer.SerializeToElement(new { }), "Observe equilibrium", ["objective-1"]);
        await client.UpdateAsync(id, 2, original with { Rules = [rule] });
        var restored = await client.ReadJsonAsync(await client.GetAsync(id));
        var states = restored.GetProperty("sections");
        Assert.Equal("Stale", states.GetProperty("shocks").GetString());
        Assert.Equal("Stale", states.GetProperty("assessment").GetString());
        Assert.Equal("NotReviewed", states.GetProperty("rules").GetString());
        Assert.Equal("Approved", states.GetProperty("overview").GetString());
    }
}
