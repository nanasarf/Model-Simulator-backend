using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimulationPlatform.Application.Actions;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Application.Runtime;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket.World;
using SimulationPlatform.Simulations.Core.World;

namespace Tests.Integration;

public sealed partial class WorldFoundationAcceptanceTests(ClassroomDatabase database) : IClassFixture<ClassroomDatabase>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static async Task<HttpClient> Client(WebApplicationFactory<Program> factory, Guid userId)
    {
        using var services = factory.Services.CreateScope();
        var users = services.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        var token = await services.ServiceProvider.GetRequiredService<ITokenService>()
            .IssueAsync(user, (await users.GetRolesAsync(user)).ToArray(), default);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return client;
    }

    private sealed record MarketIds(Guid Instructor, Guid Session, Guid Scenario, Guid[] Teams, Guid[] Students, Guid[] Assignments);

    private static async Task<MarketIds> Market(ClassroomScope seed, RealJwtApiFactory factory, bool bound = true)
    {
        var existing = await seed.BuildTwoTeamSession();
        using var services = factory.Services.CreateScope();
        var workflow = services.ServiceProvider.GetRequiredService<IClassroomWorkflow>();
        var classroom = await seed.Platform.Sessions.Where(x => x.Id == existing.Session).Select(x => x.ClassroomId).SingleAsync();
        var definition = await workflow.CreateDefinitionAsync(existing.Instructor, "World foundation fixture", default);
        var manifest = new ScenarioManifest("Economics.CompetitiveMarket", "1.0.0", 1,
            JsonSerializer.SerializeToElement(new MarketConfiguration()),
            ["Briefing", "Decision", "Locked", "Simulation", "Results", "Reflection", "Completed"],
            new() { ["Briefing"] = ["Decision"], ["Decision"] = ["Locked"], ["Locked"] = ["Simulation"],
                ["Simulation"] = ["Results"], ["Results"] = ["Reflection"], ["Reflection"] = ["Completed"] },
            [new("BUYER", "Buyer", 0, 10, [MarketCapabilities.Bid, MarketCapabilities.ViewBuyerInfo])],
            [new(MarketActions.SubmitBid, MarketCapabilities.Bid, ["Decision"])], [],
            World: bound ? CompetitiveMarketWorldProjector.DefaultBinding : null);
        var scenario = await workflow.PublishScenarioAsync(existing.Instructor, definition, "Bound market", manifest, default);
        var session = await workflow.CreateSessionAsync(existing.Instructor, classroom, scenario, 17, default);
        foreach (var student in existing.Students)
            seed.Platform.Participants.Add(new ParticipantRow { Id = Guid.NewGuid(), SessionId = session, UserId = student, JoinedAt = DateTimeOffset.UtcNow });
        await seed.Platform.SaveChangesAsync();
        var teams = new Guid[2]; var assignments = new Guid[2];
        for (var index = 0; index < 2; index++)
        {
            teams[index] = await workflow.CreateTeamAsync(existing.Instructor, session, "Market " + index, default);
            await workflow.AddTeamMemberAsync(existing.Instructor, session, teams[index], existing.Students[index], default);
            assignments[index] = await workflow.AssignRoleAsync(existing.Instructor, session, teams[index], existing.Students[index], "BUYER", default);
            await workflow.SetReadyAsync(existing.Students[index], session, true, default);
        }
        await workflow.StartSessionAsync(existing.Instructor, session, default);
        return new(existing.Instructor, session, scenario, teams, existing.Students, assignments);
    }

    [Fact]
    public async Task Bootstrap_is_authenticated_team_scoped_deterministic_and_read_only()
    {
        await using var seed = await database.CreateScope();
        using var factory = new RealJwtApiFactory(database.ConnectionString);
        var ids = await Market(seed, factory);
        using var student = await Client(factory, ids.Students[0]);
        using var anonymous = factory.CreateClient();
        var url = $"/api/v1/sessions/{ids.Session}/world/bootstrap";
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(url)).StatusCode);
        var snapshots = await seed.Platform.Snapshots.CountAsync(); var events = await seed.Platform.Events.CountAsync();
        var response = await student.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        var first = await response.Content.ReadAsStringAsync();
        Assert.Equal(first, await student.GetStringAsync(url));
        var body = JsonSerializer.Deserialize<JsonElement>(first);
        Assert.Equal("ready", body.GetProperty("status").GetString());
        Assert.Equal(ids.Teams[0], body.GetProperty("snapshot").GetProperty("teamId").GetGuid());
        Assert.DoesNotContain(ids.Teams[1].ToString(), first);
        Assert.DoesNotContain("buyerInformation", first);
        Assert.DoesNotContain("transactions", first);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(url + $"?teamId={ids.Teams[1]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/v1/sessions/{Guid.NewGuid()}/world/bootstrap")).StatusCode);
        using var outsider = await Client(factory, await seed.AddUser(PlatformRoles.Student));
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(url)).StatusCode);
        using var owner = await Client(factory, ids.Instructor);
        Assert.Equal("team-required", (await owner.GetFromJsonAsync<JsonElement>(url)).GetProperty("status").GetString());
        Assert.Equal("ready", (await owner.GetFromJsonAsync<JsonElement>(url + $"?teamId={ids.Teams[1]}")).GetProperty("status").GetString());
        using var otherInstructor = await Client(factory, await seed.AddUser(PlatformRoles.Instructor));
        Assert.Equal(HttpStatusCode.NotFound, (await otherInstructor.GetAsync(url + $"?teamId={ids.Teams[0]}")).StatusCode);
        Assert.Equal(snapshots, await seed.Platform.Snapshots.CountAsync());
        Assert.Equal(events, await seed.Platform.Events.CountAsync());
    }

    [Fact]
    public async Task Bootstrap_uses_frozen_binding_and_never_exposes_unreleased_or_other_team_results()
    {
        await using var seed = await database.CreateScope();
        using var factory = new RealJwtApiFactory(database.ConnectionString);
        var ids = await Market(seed, factory);
        var frozen = await seed.Platform.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == ids.Session);
        var published = await seed.Platform.ScenarioVersions.SingleAsync(x => x.Id == ids.Scenario);
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(published.ManifestJson, JsonOptions)!;
        published.ManifestJson = JsonSerializer.Serialize(manifest with { World = null }, JsonOptions);
        var model = new CompetitiveMarketModel();
        foreach (var (team, price) in new[] { (ids.Teams[0], 111m), (ids.Teams[1], 999m) })
        {
            var initial = await model.InitializeAsync(new(manifest.ModelConfiguration, 17), default);
            var executed = await model.ExecuteRoundAsync(new(initial,
                [new(MarketActions.SubmitBid, JsonSerializer.SerializeToElement(new { price, quantity = 2 }))], 17, 1), default);
            seed.Platform.Snapshots.Add(new SnapshotRow { Id = Guid.NewGuid(), SessionId = ids.Session, TeamId = team,
                RoundNumber = 1, ModelIdentifier = manifest.ModelIdentifier, ModelVersion = manifest.ModelVersion,
                StateJson = executed.State.GetRawText(), CreatedAt = DateTimeOffset.UtcNow });
        }
        await seed.Platform.SaveChangesAsync();
        using var student = await Client(factory, ids.Students[0]);
        var url = $"/api/v1/sessions/{ids.Session}/world/bootstrap";
        var before = await student.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal("ready", before.GetProperty("status").GetString());
        var indicators = before.GetProperty("snapshot").GetProperty("entities")[0].GetProperty("indicators");
        Assert.DoesNotContain(indicators.EnumerateArray(), x => x.GetProperty("key").GetString() == "price");
        var session = await seed.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Phase = "Results"; await seed.Platform.SaveChangesAsync();
        var released = await student.GetFromJsonAsync<JsonElement>(url);
        Assert.NotEqual(before.GetProperty("snapshot").GetProperty("sourceStamp").GetString(), released.GetProperty("snapshot").GetProperty("sourceStamp").GetString());
        var source = await seed.Platform.Snapshots.SingleAsync(x => x.SessionId == ids.Session && x.TeamId == ids.Teams[0] && x.RoundNumber == 1);
        var expectedPrice = JsonSerializer.Deserialize<JsonElement>(source.StateJson).GetProperty("lastResult").GetProperty("price").GetDecimal();
        var priceIndicator = released.GetProperty("snapshot").GetProperty("entities")[0].GetProperty("indicators")
            .EnumerateArray().Single(x => x.GetProperty("key").GetString() == "price");
        Assert.Equal(expectedPrice, decimal.Parse(priceIndicator.GetProperty("value").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(frozen.ManifestJson, (await seed.Platform.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == ids.Session)).ManifestJson);
    }

    [Fact]
    public async Task Optional_and_unavailable_binding_do_not_change_existing_execution()
    {
        await using var seed = await database.CreateScope();
        var ids = await seed.BuildStartedSession();
        using var factory = new RealJwtApiFactory(database.ConnectionString);
        using var student = await Client(factory, ids.Student);
        Assert.Equal("not-bound", (await student.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/world/bootstrap")).GetProperty("status").GetString());
        await seed.Workflow.AdvancePhaseAsync(ids.Instructor, ids.Session, "Decision", default);
        await seed.Submit.HandleAsync(new(ids.Session, ids.Team, ids.Student, ids.Assignment, "CHANGE_OUTPUT",
            JsonSerializer.SerializeToElement(new { direction = "increase" }), "world-independent"), default);
        await seed.Workflow.AdvancePhaseAsync(ids.Instructor, ids.Session, "Locked", default);
        var executed = await seed.Execute.HandleAsync(new(ids.Session, ids.Team, ids.Instructor, Guid.NewGuid(), "world-independent"), default);
        Assert.Equal(45m, executed.Metrics["marketPrice"]);

        // A well-formed but unavailable optional projector does not prevent the simulation from running.
        var frozen = await seed.Platform.SessionManifests.SingleAsync(x => x.SessionId == ids.Session);
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(frozen.ManifestJson, JsonOptions)!;
        frozen.ManifestJson = JsonSerializer.Serialize(manifest with { World = CompetitiveMarketWorldProjector.DefaultBinding }, JsonOptions);
        await seed.Platform.SaveChangesAsync();
        Assert.Equal("projector-unavailable", (await student.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/world/bootstrap")).GetProperty("status").GetString());
        Assert.Equal("Results", (await student.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/state")).GetProperty("phase").GetString());
    }

    [Fact]
    public async Task Market_bid_attribution_is_exact_and_malformed_bindings_cannot_publish()
    {
        await using var seed = await database.CreateScope();
        using var factory = new RealJwtApiFactory(database.ConnectionString);
        var ids = await Market(seed, factory);
        using var services = factory.Services.CreateScope();
        var workflow = services.ServiceProvider.GetRequiredService<IClassroomWorkflow>();
        await workflow.AdvancePhaseAsync(ids.Instructor, ids.Session, "Decision", default);
        var payload = JsonSerializer.SerializeToElement(new { price = 37.125m, quantity = 2 });
        var receipt = await services.ServiceProvider.GetRequiredService<SubmitActionHandler>().HandleAsync(
            new(ids.Session, ids.Teams[0], ids.Students[0], ids.Assignments[0], MarketActions.SubmitBid, payload, "market-attribution"), default);
        using var student = await Client(factory, ids.Students[0]);
        var attribution = await student.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/decisions/me");
        var decision = Assert.Single(attribution.GetProperty("items").EnumerateArray());
        Assert.Equal(receipt.Id, decision.GetProperty("submissionId").GetGuid());
        Assert.Equal("BUYER", decision.GetProperty("roleCodeAtDecision").GetString());
        Assert.Equal(37.125m, decision.GetProperty("payload").GetProperty("price").GetDecimal());

        var published = await seed.Platform.ScenarioVersions.SingleAsync(x => x.Id == ids.Scenario);
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(published.ManifestJson, JsonOptions)!;
        var invalid = manifest with { World = manifest.World! with { SchemaVersion = 99 } };
        var count = await seed.Platform.ScenarioVersions.CountAsync(x => x.SimulationDefinitionId == published.SimulationDefinitionId);
        var error = await Assert.ThrowsAsync<DomainException>(() => workflow.PublishScenarioAsync(ids.Instructor,
            published.SimulationDefinitionId, "Invalid world", invalid, default).AsTask());
        Assert.Equal("manifest.world_invalid", error.Code);
        Assert.Equal(count, await seed.Platform.ScenarioVersions.CountAsync(x => x.SimulationDefinitionId == published.SimulationDefinitionId));

        // A real foreign session is not accessible even though the requesting account is a valid student elsewhere.
        var foreign = await seed.BuildStartedSession();
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/v1/sessions/{foreign.Session}/world/bootstrap")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/v1/sessions/{foreign.Session}/decisions/me")).StatusCode);
    }

    [Fact]
    public async Task Optional_projector_failure_returns_unavailable_without_changing_model_state()
    {
        await using var seed = await database.CreateScope();
        using var factory = new RealJwtApiFactory(database.ConnectionString);
        var ids = await Market(seed, factory);
        var original = await seed.Platform.Snapshots.AsNoTracking().Where(x => x.SessionId == ids.Session)
            .OrderBy(x => x.TeamId).Select(x => x.StateJson).ToArrayAsync();
        using var failing = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IWorldProjectorRegistry>(new BrokenRegistry())));
        using var student = await Client(failing, ids.Students[0]);
        var response = await student.GetAsync($"/api/v1/sessions/{ids.Session}/world/bootstrap");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("projection-unavailable", body.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("snapshot").ValueKind);
        Assert.DoesNotContain("PRIVATE_FAILURE", body.ToString());
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync($"/api/v1/sessions/{ids.Session}/state")).StatusCode);
        Assert.Equal(original, await seed.Platform.Snapshots.AsNoTracking().Where(x => x.SessionId == ids.Session)
            .OrderBy(x => x.TeamId).Select(x => x.StateJson).ToArrayAsync());
    }

    private sealed class BrokenRegistry : IWorldProjectorRegistry
    {
        public IWorldProjector? Resolve(string modelIdentifier, string modelVersion, WorldBinding binding) => new BrokenProjector();
    }
    private sealed class BrokenProjector : IWorldProjector
    {
        public WorldProjectorDescriptor Descriptor => new("broken", "1", "test", "1");
        public bool Supports(WorldBinding binding) => true;
        public WorldProjectionResult Project(WorldProjectionContext context) => throw new InvalidOperationException("PRIVATE_FAILURE");
    }

    [Fact]
    public async Task Attribution_is_self_scoped_uses_historical_assignments_and_abstains_from_quality_claims()
    {
        await using var seed = await database.CreateScope();
        var ids = await seed.BuildTwoTeamSession();
        await seed.Workflow.AdvancePhaseAsync(ids.Instructor, ids.Session, "Decision", default);
        var payload = JsonSerializer.SerializeToElement(new { direction = "increase" });
        var first = await seed.Submit.HandleAsync(new(ids.Session, ids.Teams[0], ids.Students[0], ids.Assignments[0], "CHANGE_OUTPUT", payload, "attribution-retry"), default);
        var retry = await seed.Submit.HandleAsync(new(ids.Session, ids.Teams[0], ids.Students[0], ids.Assignments[0], "CHANGE_OUTPUT", payload, "attribution-retry"), default);
        Assert.Equal(first.Id, retry.Id);
        await seed.Submit.HandleAsync(new(ids.Session, ids.Teams[1], ids.Students[1], ids.Assignments[1], "CHANGE_OUTPUT", payload, "other-person"), default);
        var historical = await seed.Platform.RoleAssignments.SingleAsync(x => x.Id == ids.Assignments[0]);
        historical.RevokedAt = first.SubmittedAt.AddSeconds(1);
        seed.Platform.RoleAssignments.Add(new RoleAssignmentRow { Id = Guid.NewGuid(), SessionId = ids.Session,
            TeamId = ids.Teams[0], UserId = ids.Students[0], RoleDefinitionId = Guid.NewGuid(), RoleCode = "NEW_ROLE",
            CapabilitiesJson = "[]", AssignedAt = first.SubmittedAt.AddSeconds(2) });
        await seed.Platform.SaveChangesAsync();
        using var factory = new RealJwtApiFactory(database.ConnectionString);
        using var student = await Client(factory, ids.Students[0]);
        var url = $"/api/v1/sessions/{ids.Session}/decisions/me";
        var response = await student.GetAsync(url);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, result.GetProperty("totalCount").GetInt32());
        var item = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal(first.Id, item.GetProperty("submissionId").GetGuid());
        Assert.Equal(ids.Students[0], item.GetProperty("actorUserId").GetGuid());
        Assert.Equal("PRODUCER", item.GetProperty("roleCodeAtDecision").GetString());
        Assert.Equal("submitting-account", item.GetProperty("attribution").GetString());
        Assert.Equal("round-context-only", item.GetProperty("consequenceLink").GetString());
        Assert.Equal("missing", item.GetProperty("contextStatus").GetString());
        Assert.Contains(item.GetProperty("missingEvidenceCodes").EnumerateArray(), x => x.GetString() == "DecisionTimeInformationNotCaptured");
        foreach (var unsupported in new[] { "score", "rank", "approvedBy", "authoredBy", "profit" })
            Assert.False(item.TryGetProperty(unsupported, out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync($"/api/v1/sessions/{ids.Session}/decisions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/v1/sessions/{Guid.NewGuid()}/decisions/me")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await student.GetAsync(url + "?page=0")).StatusCode);
        using var owner = await Client(factory, ids.Instructor);
        Assert.Equal(2, (await owner.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/decisions")).GetProperty("totalCount").GetInt32());
        using var outsider = await Client(factory, await seed.AddUser(PlatformRoles.Student));
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(url)).StatusCode);
        using var otherInstructor = await Client(factory, await seed.AddUser(PlatformRoles.Instructor));
        Assert.Equal(HttpStatusCode.NotFound, (await otherInstructor.GetAsync($"/api/v1/sessions/{ids.Session}/decisions")).StatusCode);
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(url)).StatusCode);
        Assert.Equal(1, (await owner.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/decisions?subjectId={ids.Students[1]}")).GetProperty("totalCount").GetInt32());
        var participant = await seed.Platform.Participants.SingleAsync(x => x.SessionId == ids.Session && x.UserId == ids.Students[0]);
        participant.Status = "Left"; await seed.Platform.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(url)).StatusCode);
        Assert.Equal(2, (await owner.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/decisions")).GetProperty("totalCount").GetInt32());

        var row = await seed.Platform.ActionSubmissions.SingleAsync(x => x.Id == first.Id);
        row.RoleAssignmentId = Guid.NewGuid(); // Exercise a legacy orphan; never infer the replacement role.
        await seed.Platform.SaveChangesAsync();
        var historicalPage = await owner.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/decisions?subjectId={ids.Students[0]}");
        var orphan = Assert.Single(historicalPage.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, orphan.GetProperty("roleCodeAtDecision").ValueKind);
        Assert.Contains(orphan.GetProperty("missingEvidenceCodes").EnumerateArray(), x => x.GetString() == "HistoricalAssignmentUnavailable");
    }
}
