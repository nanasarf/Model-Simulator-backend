using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Identity;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;

namespace Tests.Integration;

public sealed partial class WorldFoundationAcceptanceTests
{
    private static string RecoveryPath(Guid id) => $"/api/v1/sessions/{id}/state";
    private static void AssertGameplay(JsonElement state, ScenarioGameplayBinding? expected)
    {
        Assert.True(state.TryGetProperty("gameplay", out var actual));
        if (expected is null) Assert.Equal(JsonValueKind.Null, actual.ValueKind);
        else
        {
            Assert.Equal(expected.Identifier, actual.GetProperty("identifier").GetString());
            Assert.Equal(expected.Version, actual.GetProperty("version").GetInt32());
            Assert.Equal(2, actual.EnumerateObject().Count());
        }
        Assert.False(state.TryGetProperty("manifest", out _));
        Assert.False(state.TryGetProperty("modelConfiguration", out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_competitive_market_recovery_returns_null_regardless_of_world_binding(bool bound)
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var ids = await Market(seed, factory, bound);
        var before = await seed.Platform.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == ids.Session);
        using var student = await Client(factory, ids.Students[0]); using var owner = await Client(factory, ids.Instructor);
        foreach (var client in new[] { student, owner })
            AssertGameplay(await client.GetFromJsonAsync<JsonElement>(RecoveryPath(ids.Session)), null);
        var specialized = await student.GetAsync($"/api/v1/economics/competitive-market/sessions/{ids.Session}/workspace");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, specialized.StatusCode);
        Assert.Equal("market.lab_required", (await specialized.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        var after = await seed.Platform.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == ids.Session);
        Assert.Equal(before.ManifestJson, after.ManifestJson); Assert.Equal(before.ManifestHash, after.ManifestHash);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Frozen_lab_binding_recovers_for_student_and_instructor_after_host_restart(int policyVersion)
    {
        await using var seed = await database.CreateScope(); Laboratory lab;
        using (var factory = new RealJwtApiFactory(database.ConnectionString))
        {
            lab = await Lab(seed, factory, buyerPrivate: false, policyVersion: policyVersion);
            using var student = await Client(factory, lab.Students[0]); using var owner = await Client(factory, lab.Instructor);
            var state = await student.GetFromJsonAsync<JsonElement>(RecoveryPath(lab.Session));
            AssertGameplay(state, new("Honeyville.PairedQuotation", policyVersion));
            Assert.Single(state.GetProperty("participants").EnumerateArray());
            Assert.Single(state.GetProperty("roleAssignments").EnumerateArray());
            Assert.Equal(lab.Students[0], state.GetProperty("participants")[0].GetProperty("userId").GetGuid());
            Assert.Equal(lab.Teams[0], state.GetProperty("teamId").GetGuid());
            Assert.False(state.GetProperty("visibleState").TryGetProperty("buyerInformation", out var privateInfo) && privateInfo.ValueKind != JsonValueKind.Null);
            AssertGameplay(await owner.GetFromJsonAsync<JsonElement>(RecoveryPath(lab.Session)), new("Honeyville.PairedQuotation", policyVersion));
        }
        // A fresh API host/DI graph reads the same PostgreSQL data, not a cached scenario.
        using var restarted = new RealJwtApiFactory(database.ConnectionString);
        using var recoveredStudent = await Client(restarted, lab.Students[0]); using var recoveredOwner = await Client(restarted, lab.Instructor);
        foreach (var client in new[] { recoveredStudent, recoveredOwner })
            AssertGameplay(await client.GetFromJsonAsync<JsonElement>(RecoveryPath(lab.Session)), new("Honeyville.PairedQuotation", policyVersion));
    }

    [Fact]
    public async Task New_publication_does_not_change_existing_session_frozen_gameplay()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2);
        var frozen = await seed.Platform.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == lab.Session);
        using (var services = factory.Services.CreateScope())
        {
            var author = services.ServiceProvider.GetRequiredService<ICompetitiveMarketAuthoring>();
            var draft = await author.CreateAsync(lab.Instructor, lab.Definition, "Later v1 experiment", PairedQuotationLabPolicy.Template.Content, Guid.NewGuid().ToString(), default);
            var later = await author.PublishAsync(lab.Instructor, draft.Document.Id, draft.Document.Version, default);
            Assert.NotEqual(lab.Scenario, later);
            var publication = await seed.Platform.ScenarioVersions.AsNoTracking().SingleAsync(x => x.Id == later);
            Assert.Equal(1, JsonSerializer.Deserialize<ScenarioManifest>(publication.ManifestJson, JsonOptions)!.Gameplay!.Version);
        }
        using var student = await Client(factory, lab.Students[0]);
        AssertGameplay(await student.GetFromJsonAsync<JsonElement>(RecoveryPath(lab.Session)), new("Honeyville.PairedQuotation", 2));
        var unchanged = await seed.Platform.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == lab.Session);
        Assert.Equal(frozen.ManifestJson, unchanged.ManifestJson); Assert.Equal(frozen.ManifestHash, unchanged.ManifestHash);
    }

    [Fact]
    public async Task Other_registered_model_recovery_reports_its_actual_null_binding()
    {
        await using var seed = await database.CreateScope(); var ids = await seed.BuildStartedMacroSession();
        using var factory = new RealJwtApiFactory(database.ConnectionString);
        using var student = await Client(factory, ids.Students[0]); using var owner = await Client(factory, ids.Instructor);
        foreach (var client in new[] { student, owner })
        {
            var state = await client.GetFromJsonAsync<JsonElement>(RecoveryPath(ids.Session));
            Assert.Equal("Economics.ShortRunMacro", state.GetProperty("modelIdentifier").GetString());
            AssertGameplay(state, null);
        }
    }

    [Theory]
    [InlineData("Honeyville.PairedQuotation", 99)]
    [InlineData("Future.UnregisteredLaboratory", 7)]
    public async Task Unavailable_policy_is_opaque_metadata_with_disclosure_and_actions_withheld(string identifier, int version)
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var ids = await Market(seed, factory); var binding = new ScenarioGameplayBinding(identifier, version);
        // Isolated fixture only: simulate a restored session whose plugin is no longer installed.
        var frozen = await seed.Platform.SessionManifests.SingleAsync(x => x.SessionId == ids.Session);
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(frozen.ManifestJson, JsonOptions)! with { Gameplay = binding };
        frozen.ManifestJson = JsonSerializer.Serialize(manifest, JsonOptions);
        frozen.ManifestHash = SHA256.HashData(Encoding.UTF8.GetBytes(frozen.ManifestJson));
        await seed.Platform.SaveChangesAsync();
        using var student = await Client(factory, ids.Students[0]); using var owner = await Client(factory, ids.Instructor);
        foreach (var client in new[] { student, owner })
        {
            var state = await client.GetFromJsonAsync<JsonElement>(RecoveryPath(ids.Session)); AssertGameplay(state, binding);
            Assert.Equal(JsonValueKind.Null, state.GetProperty("visibleState").ValueKind);
            foreach (var field in new[] { "availableActions", "currentRoundSubmissions", "roleAssignments", "participants" })
                Assert.Empty(state.GetProperty(field).EnumerateArray());
        }
        var economic = await student.GetAsync($"/api/v1/economics/competitive-market/sessions/{ids.Session}/workspace");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, economic.StatusCode);
        Assert.Equal("scenario.gameplay_unavailable", (await economic.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        using var outsider = await Client(factory, await seed.AddUser(PlatformRoles.Student));
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(RecoveryPath(ids.Session))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(RecoveryPath(ids.Session))).StatusCode);
    }

    [Fact]
    public async Task Metadata_recovery_keeps_existing_authentication_owner_and_session_boundaries()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var ids = await Market(seed, factory); var foreign = await Market(seed, factory);
        using var anonymous = factory.CreateClient(); using var student = await Client(factory, ids.Students[0]);
        using var owner = await Client(factory, ids.Instructor); using var foreignOwner = await Client(factory, foreign.Instructor);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(RecoveryPath(ids.Session))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(RecoveryPath(foreign.Session))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(RecoveryPath(foreign.Session))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await foreignOwner.GetAsync(RecoveryPath(ids.Session))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(RecoveryPath(ids.Session) + "?view=instructor")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync(RecoveryPath(Guid.NewGuid()))).StatusCode);
    }
}
