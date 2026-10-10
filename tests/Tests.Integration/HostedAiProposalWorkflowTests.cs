using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Simulations.Core.Authoring;

namespace Tests.Integration;

public sealed class HostedAiProposalWorkflowTests(AiMvp1ProposalFixture fixture) : IClassFixture<AiMvp1ProposalFixture>
{
    [Theory]
    [InlineData("Economics.CompetitiveMarket")]
    [InlineData("Economics.ShortRunMacro")]
    public async Task Generated_blueprint_saves_validates_and_approves_into_normal_draft_without_losing_shocks(string model)
    {
        using var factory = new HostedFactory(fixture.ConnectionString);
        using var http = Instructor(factory, fixture.InstructorA);
        var generated = await http.PostAsJsonAsync("/api/v1/ai/scenarios/generate", new
        { professorPrompt = model.Contains("Macro") ? "Teach stagflation" : "Teach consumer income demand shifts", modelIdentifier = model, modelVersion = "1.0.0" });
        Assert.Equal(HttpStatusCode.OK, generated.StatusCode);
        var result = await generated.Content.ReadFromJsonAsync<GenerateScenarioResult>();
        Assert.True(result!.StructuralValidation.IsValid);
        var client = fixture.Client(fixture.InstructorA);
        var created = await client.CreateAsync(result.Blueprint);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await client.ReadJsonAsync(created)).GetProperty("id").GetGuid();
        var reloaded = await client.ReadJsonAsync(await client.GetAsync(id));
        Assert.Equal(JsonValueKind.Null, reloaded.GetProperty("validationSnapshot").ValueKind);
        var recoveredBlueprint = reloaded.GetProperty("blueprint").Deserialize<ScenarioBlueprint>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(result.Blueprint, new JsonSerializerOptions(JsonSerializerDefaults.Web)), reloaded.GetProperty("blueprint")));
        var edited = recoveredBlueprint with { InstructorNotes = recoveredBlueprint.InstructorNotes + " Professor reviewed this generated scenario." };
        Assert.Equal(HttpStatusCode.OK, (await client.UpdateAsync(id, 1, edited)).StatusCode);
        var editedReload = await client.ReadJsonAsync(await client.GetAsync(id));
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(edited, new JsonSerializerOptions(JsonSerializerDefaults.Web)), editedReload.GetProperty("blueprint")));
        var validated = await client.ValidateAsync(id);
        Assert.True((await client.ReadJsonAsync(validated)).GetProperty("isValid").GetBoolean());
        Assert.True((await client.ReadJsonAsync(await client.GetAsync(id))).GetProperty("validationSnapshot").GetProperty("isCurrent").GetBoolean());
        var key = Guid.NewGuid().ToString();
        var approved = await client.ApproveAsync(id, 2, key);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var body = await client.ReadJsonAsync(approved);
        var draftId = body.GetProperty("scenarioDraftId").GetGuid();
        var terminal = await client.ReadJsonAsync(await client.GetAsync(id));
        Assert.Equal("ConvertedToScenario", terminal.GetProperty("status").GetString());
        Assert.Equal(draftId, terminal.GetProperty("linkedDraftId").GetGuid());
        var draft = model.Contains("Macro") ? await client.GetMacroDraftAsync(draftId) : await client.GetMarketDraftAsync(draftId);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var draftBody = await client.ReadJsonAsync(draft);
        Assert.Equal("Draft", draftBody.GetProperty("document").GetProperty("status").GetString());
        var content = draftBody.GetProperty("content");
        var shocks = model.Contains("Macro") ? content.GetProperty("scheduledShocks") : content.GetProperty("configuration").GetProperty("scheduledShocks");
        Assert.Single(shocks.EnumerateArray());
        Assert.Equal(model.Contains("Macro") ? "supply_disruption" : "demand_increase", shocks[0].GetProperty("type").GetString());
        var draftValidation = model.Contains("Macro") ? await client.ValidateMacroDraftAsync(draftId) : await client.ValidateMarketDraftAsync(draftId);
        Assert.True((await client.ReadJsonAsync(draftValidation)).GetProperty("canPublish").GetBoolean());
        var retry = await client.ApproveAsync(id, 2, key);
        Assert.Equal(body.GetRawText(), (await client.ReadJsonAsync(retry)).GetRawText());
    }

    [Fact]
    public async Task Revision_preview_is_owned_version_checked_and_does_not_persist()
    {
        var client = fixture.Client(fixture.InstructorA);
        var create = await client.CreateAsync(ScenarioBlueprintFixtures.ValidCompetitiveMarket());
        var id = (await client.ReadJsonAsync(create)).GetProperty("id").GetGuid();
        using var factory = new HostedFactory(fixture.ConnectionString);
        using var owner = Instructor(factory, fixture.InstructorA);
        object Request(long expectedVersion) => new { proposalId = id, expectedVersion, section = "StartingWorld",
            professorInstruction = "Make a binding price ceiling", modelIdentifier = "Economics.CompetitiveMarket", modelVersion = "1.0.0" };
        var revised = await owner.PostAsJsonAsync("/api/v1/ai/scenarios/revise-section", Request(1));
        Assert.Equal(HttpStatusCode.OK, revised.StatusCode);
        Assert.Equal(1L, (await fixture.Persistence.GetProposalAsync(id))!.Version);
        Assert.Equal(1, (await fixture.Persistence.GetProposalAsync(id))!.CurrentRevisionNumber);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/v1/ai/scenarios/revise-section", Request(0))).StatusCode);
        using var other = Instructor(factory, fixture.InstructorB);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync("/api/v1/ai/scenarios/revise-section", Request(1))).StatusCode);
    }

    [Fact]
    public async Task Changed_roles_mark_approved_decisions_stale_without_rewriting_them()
    {
        var client = fixture.Client(fixture.InstructorA);
        var original = ScenarioBlueprintFixtures.ValidCompetitiveMarket();
        var create = await client.CreateAsync(original);
        var id = (await client.ReadJsonAsync(create)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await client.ApproveSectionAsync(id, "decisions", 1)).StatusCode);
        var updated = original with { Roles = original.Roles.Select(r => r with { Description = "Professor revised responsibilities" }).ToArray() };
        Assert.Equal(HttpStatusCode.OK, (await client.UpdateAsync(id, 2, updated)).StatusCode);
        var states = (await client.ReadJsonAsync(await client.SectionReviewsAsync(id))).GetProperty("sections");
        Assert.Equal("NotReviewed", states.GetProperty("roles").GetString());
        Assert.Equal("Stale", states.GetProperty("decisions").GetString());
        var current = (await client.ReadJsonAsync(await client.GetAsync(id))).GetProperty("blueprint");
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(original.Decisions, new JsonSerializerOptions(JsonSerializerDefaults.Web)), current.GetProperty("decisions")));
    }

    private static HttpClient Instructor(HostedFactory factory, Guid actor)
    {
        var client = factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Test-Role", "Instructor");
        client.DefaultRequestHeaders.Add("X-Test-User", actor.ToString()); return client;
    }
    private sealed class HostedFactory(string connection) : SecureApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("ConnectionStrings:Platform", connection);
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            { ["AiGeneration:Provider"] = "fake", ["AiGeneration:Model"] = "fake-model" }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAiScenarioProvider>();
                services.AddSingleton<IAiScenarioProvider>(new FakeAiScenarioProvider
                {
                    OnGenerate = r =>
                    {
                        var response = FakeAiScenarioProvider.DefaultResponse(r);
                        return response with { Plan = response.Plan with {
                            EconomicMechanism = r.ModelIdentifier.Contains("Macro") ? "NegativeSupplyShock" : "DemandIncrease",
                            ShockCodes = [r.ModelIdentifier.Contains("Macro") ? "supply_disruption" : "demand_shock"] } };
                    }
                });
            });
        }
    }
}
