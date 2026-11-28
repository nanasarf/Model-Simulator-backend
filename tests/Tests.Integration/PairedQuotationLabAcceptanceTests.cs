using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket.World;

namespace Tests.Integration;

public sealed partial class WorldFoundationAcceptanceTests
{
    private sealed record Laboratory(Guid Instructor, Guid Session, Guid Scenario, Guid Definition, Guid Classroom, Guid[] Students, Guid[] Teams, Guid[] Assignments);
    private async Task<Laboratory> Lab(ClassroomScope seed, RealJwtApiFactory factory, bool buyerPrivate = true, int policyVersion = 1)
    {
        var existing = await seed.BuildTwoTeamSession();
        var students = new[] { existing.Students[0], existing.Students[1], await seed.AddUser(PlatformRoles.Student), await seed.AddUser(PlatformRoles.Student) };
        using var services = factory.Services.CreateScope();
        var workflow = services.ServiceProvider.GetRequiredService<IClassroomWorkflow>();
        var author = services.ServiceProvider.GetRequiredService<ICompetitiveMarketAuthoring>();
        var classroom = await seed.Platform.Sessions.Where(x => x.Id == existing.Session).Select(x => x.ClassroomId).SingleAsync();
        var definition = await workflow.CreateDefinitionAsync(existing.Instructor, "Paired laboratory", default);
        var content = policyVersion == 2 ? PairedQuotationLabPolicyV2.Template.Content : PairedQuotationLabPolicy.Template.Content;
        content = content with { Roles = content.Roles.Select(x => x.Code == "BUYER" ? x with { SeePrivateInformation = buyerPrivate } : x).ToList() };
        var draft = await author.CreateAsync(existing.Instructor, definition, "Honeyville quotation lab", content, Guid.NewGuid().ToString(), default);
        var scenario = await author.PublishAsync(existing.Instructor, draft.Document.Id, draft.Document.Version, default);
        var session = await workflow.CreateSessionAsync(existing.Instructor, classroom, scenario, 12, default);
        foreach (var student in students) seed.Platform.Participants.Add(new ParticipantRow { Id = Guid.NewGuid(), SessionId = session, UserId = student });
        await seed.Platform.SaveChangesAsync();
        var teams = new Guid[2]; var assignments = new Guid[4];
        for (var i = 0; i < 2; i++)
        {
            teams[i] = await workflow.CreateTeamAsync(existing.Instructor, session, "Pair " + i, default);
            for (var j = 0; j < 2; j++)
            {
                var index = i * 2 + j;
                await workflow.AddTeamMemberAsync(existing.Instructor, session, teams[i], students[index], default);
                assignments[index] = await workflow.AssignRoleAsync(existing.Instructor, session, teams[i], students[index], j == 0 ? "BUYER" : "SELLER", default);
                await workflow.SetReadyAsync(students[index], session, true, default);
            }
        }
        await workflow.StartSessionAsync(existing.Instructor, session, default);
        return new(existing.Instructor, session, scenario, definition, classroom, students, teams, assignments);
    }
    private static async Task<HttpResponseMessage> Quote(HttpClient client, Laboratory lab, int index, object payload, string key,
        string? code = null, int? expectedRound = 1, string? expectedPhase = "Decision", Guid? team = null, long? generation = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/sessions/{lab.Session}/actions");
        request.Headers.Add("Idempotency-Key", key);
        request.Content = JsonContent.Create(new { teamId = team ?? lab.Teams[index / 2], roleAssignmentId = lab.Assignments[index],
            actionCode = code ?? (index % 2 == 0 ? MarketActions.SubmitBid : MarketActions.SubmitAsk), payload, expectedRound, expectedPhase, expectedSlotGeneration = generation });
        return await client.SendAsync(request);
    }
    [Fact]
    public async Task Laboratory_runs_via_HTTP_without_presence_and_releases_correct_results_through_reflection()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, false);
        using var services = factory.Services.CreateScope(); var workflow = services.ServiceProvider.GetRequiredService<IClassroomWorkflow>();
        async Task Advance(string phase)
        {
            using var fresh = factory.Services.CreateScope();
            await fresh.ServiceProvider.GetRequiredService<IClassroomWorkflow>().AdvancePhaseAsync(lab.Instructor, lab.Session, phase, default);
        }
        using var owner = await Client(factory, lab.Instructor);
        var clients = new List<HttpClient>(); foreach (var id in lab.Students) clients.Add(await Client(factory, id));
        try
        {
            string workspace = $"/api/v1/economics/competitive-market/sessions/{lab.Session}/workspace";
            var initial = await clients[0].GetFromJsonAsync<MarketWorkspace>(workspace);
            Assert.Equal(lab.Scenario, initial!.ScenarioVersionId); Assert.Equal("BUYER", Assert.Single(initial.Roles).Code);
            Assert.NotEmpty(initial.Roles[0].Objectives!); Assert.Null(initial.BuyerInformation); Assert.Null(initial.SellerInformation);
            Assert.False(Assert.Single(initial.Actions).CanSubmit); Assert.Null(initial.ReleasedResult);
            Assert.NotNull((await clients[1].GetFromJsonAsync<MarketWorkspace>(workspace))!.SellerInformation);
            await workflow.AdvancePhaseAsync(lab.Instructor, lab.Session, "Decision", default);
            var denied = await Quote(clients[0], lab, 0, new { price = 100, quantity = 1 }, "cross-role", MarketActions.SubmitAsk);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, denied.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Quote(clients[0], lab, 0, new { price = 100, quantity = 1 }, "cross-team", team: lab.Teams[1])).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await Quote(clients[0], lab, 0, new { price = 100, quantity = 1 }, "stale", expectedRound: 2)).StatusCode);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Quote(clients[0], lab, 0, new { price = 100, quantity = 1 }, "no-context", expectedRound: null)).StatusCode);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Quote(clients[0], lab, 0, new { price = "100", quantity = 1 }, "bad-input")).StatusCode);
            Guid receipt = Guid.Empty;
            for (var i = 0; i < 4; i++)
            {
                var response = await Quote(clients[i], lab, i, new { price = i switch { 0 => 100, 1 => 20, 2 => 50, _ => 80 }, quantity = 1 }, "quote-" + i);
                Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
                if (i == 0) receipt = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
                await workflow.SetRoundReadyAsync(lab.Students[i], lab.Session, true, default);
            }
            var duplicate = await Quote(clients[0], lab, 0, new { price = 100, quantity = 1 }, "quote-0");
            Assert.Equal(receipt, (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
            Assert.Equal(HttpStatusCode.Conflict, (await Quote(clients[0], lab, 0, new { price = 101, quantity = 1 }, "quote-0")).StatusCode);
            await workflow.AdvancePhaseAsync(lab.Instructor, lab.Session, "Locked", default);
            await workflow.PauseSessionAsync(lab.Instructor, lab.Session, default);
            var executeUrl = $"/api/v1/sessions/{lab.Session}/rounds/current/execute";
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.PostAsJsonAsync(executeUrl, new { teamId = lab.Teams[0], executionId = Guid.NewGuid() })).StatusCode);
            await workflow.ResumeSessionAsync(lab.Instructor, lab.Session, default);
            var first = await owner.PostAsJsonAsync(executeUrl, new { teamId = lab.Teams[0], executionId = Guid.NewGuid() });
            Assert.Equal(HttpStatusCode.OK, first.StatusCode); Assert.DoesNotContain("Surplus", await first.Content.ReadAsStringAsync());
            var waiting = (await clients[0].GetFromJsonAsync<MarketWorkspace>(workspace))!;
            Assert.Equal("executed", waiting.ExecutionStatus); Assert.Equal("awaiting-release", waiting.ReleaseStatus); Assert.Null(waiting.ReleasedResult);
            Assert.DoesNotContain("SimulationExecuted", await clients[0].GetStringAsync($"/api/v1/sessions/{lab.Session}/history"));
            var unreleased = await clients[0].GetStringAsync($"/api/v1/sessions/{lab.Session}/world/bootstrap"); Assert.DoesNotContain("quantityExchanged", unreleased);
            var exception = await Assert.ThrowsAsync<DomainException>(() => Advance("Results"));
            Assert.Equal("round.not_executed", exception.Code);
            Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync(executeUrl, new { teamId = lab.Teams[1], executionId = Guid.NewGuid() })).StatusCode);
            var result = (await clients[0].GetFromJsonAsync<MarketWorkspace>(workspace))!;
            Assert.Equal("current-period-released", result.ReleaseStatus); Assert.Equal("60", result.ReleasedResult!.Price);
            Assert.Equal(1, result.ReleasedResult.Period); Assert.Equal(1, result.ReleasedResult.QuantityExchanged);
            var noTrade = (await clients[2].GetFromJsonAsync<MarketWorkspace>(workspace))!.ReleasedResult!;
            Assert.Equal("no-trade", noTrade.MatchStatus); Assert.Null(noTrade.Price);
            foreach (var phase in new[] { "Reflection", "Completed" })
            {
                await Advance(phase);
                var reflected = (await clients[0].GetFromJsonAsync<MarketWorkspace>(workspace))!;
                Assert.Equal(phase.ToLowerInvariant(), reflected.DecisionStatus); Assert.Equal("60", reflected.ReleasedResult!.Price);
                var state = await clients[0].GetStringAsync($"/api/v1/sessions/{lab.Session}/state");
                var board = await clients[0].GetStringAsync($"/api/v1/sessions/{lab.Session}/world/bootstrap");
                Assert.Contains("quantityExchanged", board); Assert.DoesNotContain("consumerSurplus", state); Assert.DoesNotContain("transactions", state);
                Assert.DoesNotContain("buyerInformation", state); Assert.DoesNotContain("sellerInformation", state);
                Assert.DoesNotContain("inventory", board); Assert.DoesNotContain("Surplus", board);
            }
        }
        finally { foreach (var client in clients) client.Dispose(); }
    }
    [Fact]
    public async Task Binding_catalog_authoring_validation_frozen_objectives_and_privacy_are_enforced()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory);
        using var owner = await Client(factory, lab.Instructor); using var student = await Client(factory, lab.Students[0]); using var anonymous = factory.CreateClient();
        var catalog = "/api/v1/world/templates?modelIdentifier=Economics.CompetitiveMarket&modelVersion=1.0.0";
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(catalog)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(catalog)).StatusCode);
        Assert.Contains("honeyville.market-foundation", await owner.GetStringAsync(catalog));
        Assert.Equal("[]", await owner.GetStringAsync(catalog.Replace("1.0.0", "9.0.0")));
        using var services = factory.Services.CreateScope(); var author = services.ServiceProvider.GetRequiredService<ICompetitiveMarketAuthoring>();
        var content = PairedQuotationLabPolicy.Template.Content;
        foreach (var invalid in new[] { content with { World = content.World! with { TemplateVersion = "9.0.0" } },
            content with { Configuration = content.Configuration with { UnitTax = 1 } },
            content with { Configuration = content.Configuration with { ScheduledShocks = [new(1, "demand_increase", MarketIntensity.Mild)] } } })
        {
            Assert.False(author.Validate(invalid).CanPublish);
            var draft = await author.CreateAsync(lab.Instructor, lab.Definition, "Invalid", invalid, Guid.NewGuid().ToString(), default);
            await Assert.ThrowsAsync<DomainException>(() => author.PublishAsync(lab.Instructor, draft.Document.Id, draft.Document.Version, default).AsTask());
        }
        var workflow = services.ServiceProvider.GetRequiredService<IClassroomWorkflow>();
        var newer = await author.CreateAsync(lab.Instructor, lab.Definition, "New unbound version", content with { World = null, PairedQuotationLaboratory = false }, Guid.NewGuid().ToString(), default);
        await author.PublishAsync(lab.Instructor, newer.Document.Id, newer.Document.Version, default);
        var frozen = JsonSerializer.Deserialize<ScenarioManifest>((await seed.Platform.SessionManifests.SingleAsync(x => x.SessionId == lab.Session)).ManifestJson, JsonOptions)!;
        Assert.Equal(CompetitiveMarketWorldProjector.DefaultBinding, frozen.World); Assert.Equal(PairedQuotationLabPolicy.PolicyBinding, frozen.Gameplay);
        Assert.NotEmpty(frozen.Roles.Single(x => x.Code == "BUYER").Objectives!);
        var endpoint = $"/api/v1/economics/competitive-market/sessions/{lab.Session}/workspace";
        using var outsider = await Client(factory, await seed.AddUser(PlatformRoles.Student));
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(endpoint)).StatusCode);
        var own = (await student.GetFromJsonAsync<MarketWorkspace>(endpoint))!;
        Assert.NotNull(own.BuyerInformation); Assert.Null(own.SellerInformation); Assert.Empty(own.Submissions);
        Assert.Contains("private", (await student.GetAsync(endpoint)).Headers.CacheControl!.ToString());
    }
    [Fact]
    public async Task Concurrent_retry_commits_once_and_ambiguous_distinct_quotes_cannot_gain_an_outcome()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory);
        using (var setup = factory.Services.CreateScope())
            await setup.ServiceProvider.GetRequiredService<IClassroomWorkflow>().AdvancePhaseAsync(lab.Instructor, lab.Session, "Decision", default);
        using var buyer = await Client(factory, lab.Students[0]);
        var concurrent = await Task.WhenAll(Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "simultaneous"),
            Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "simultaneous"));
        Assert.All(concurrent, x => Assert.Contains(x.StatusCode, new[] { HttpStatusCode.Accepted, HttpStatusCode.Conflict }));
        Assert.Equal(HttpStatusCode.Accepted, (await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "simultaneous")).StatusCode);
        Assert.Equal(1, await seed.Platform.ActionSubmissions.CountAsync(x => x.SessionId == lab.Session));
        Assert.Equal(HttpStatusCode.Accepted, (await Quote(buyer, lab, 0, new { price = 90, quantity = 1 }, "distinct-unresolved-intent")).StatusCode);
        for (var i = 1; i < 4; i++)
        {
            using var client = await Client(factory, lab.Students[i]);
            Assert.Equal(HttpStatusCode.Accepted, (await Quote(client, lab, i, new { price = 50, quantity = 1 }, "quote-" + i)).StatusCode);
        }
        using var services = factory.Services.CreateScope(); var workflow = services.ServiceProvider.GetRequiredService<IClassroomWorkflow>();
        foreach (var student in lab.Students) await workflow.SetRoundReadyAsync(student, lab.Session, true, default);
        var error = await Assert.ThrowsAsync<DomainException>(() => workflow.AdvancePhaseAsync(lab.Instructor, lab.Session, "Locked", default).AsTask());
        Assert.Equal("market.lab_ambiguous_quotations", error.Code);
        Assert.Empty(await seed.Platform.Executions.Where(x => x.SessionId == lab.Session).ToListAsync());
        var state = (await buyer.GetFromJsonAsync<MarketWorkspace>($"/api/v1/economics/competitive-market/sessions/{lab.Session}/workspace"))!;
        Assert.Null(state.ReleasedResult); Assert.Contains("SubmissionPolicyRequiresReview", state.Limitations);
    }
}
