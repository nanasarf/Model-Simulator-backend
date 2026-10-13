using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Identity;
using SimulationPlatform.Identity.Authorization;
using SimulationPlatform.Infrastructure.Persistence;

namespace Tests.Integration;

public sealed class RuntimeRoleIsolationTests(ClassroomDatabase database) : IClassFixture<ClassroomDatabase>
{
    private async Task<HttpClient> Client(RealJwtApiFactory factory, Guid id, string[]? claimedRoles = null)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(id.ToString()))!;
        var tokens = await scope.ServiceProvider.GetRequiredService<ITokenService>().IssueAsync(user, claimedRoles ?? (await users.GetRolesAsync(user)).ToArray(), default);
        var client = factory.CreateClient(); client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken); return client;
    }
    [Fact]
    public async Task Real_student_JWT_even_with_forged_platform_claim_is_denied_every_instructor_endpoint()
    {
        await using var scope = await database.CreateScope(); var ids = await scope.BuildStartedMacroSession();
        var assignment = await scope.Platform.RoleAssignments.SingleAsync(x => x.Id == ids.Assignments[0]);
        var caps = JsonSerializer.Deserialize<HashSet<string>>(assignment.CapabilitiesJson)!; caps.Add("MACRO_VIEW_ALL"); caps.Add("MACRO_TRIGGER_SHOCK"); assignment.CapabilitiesJson = JsonSerializer.Serialize(caps); await scope.Platform.SaveChangesAsync();
        using var factory = new RealJwtApiFactory(database.ConnectionString);
        // Includes the dangerous simulation title and a stale/incorrect Instructor claim: Identity DB wins.
        using var student = await Client(factory, ids.Students[0], ["Student", "Instructor"]);
        var me = await student.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal(new[] { "Student" }, me.GetProperty("platformRoles").EnumerateArray().Select(x => x.GetString()).ToArray());
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == PlatformPolicies.Instructor)).ToArray();
        Assert.True(endpoints.Length > 30);
        foreach (var endpoint in endpoints)
        {
            var route = Regex.Replace(endpoint.RoutePattern.RawText!, @"\{([^}:]+)(?::[^}]+)?\}", m => m.Value.Contains(":int") || m.Value.Contains(":long") ? "1" : m.Groups[1].Value == "sessionId" ? ids.Session.ToString() : Guid.NewGuid().ToString());
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), route) { Content = method is "GET" ? null : JsonContent.Create(new { }) };
                var response = await student.SendAsync(request);
                Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {route}: {(int)response.StatusCode}");
            }
        }
        var state = await student.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/state?view=student");
        Assert.Equal("GOVERNMENT", state.GetProperty("roleAssignments")[0].GetProperty("roleCode").GetString());
        Assert.Single(state.GetProperty("participants").EnumerateArray());
        Assert.DoesNotContain("MACRO_VIEW_ALL", state.ToString()); Assert.DoesNotContain("MACRO_TRIGGER_SHOCK", state.ToString()); Assert.DoesNotContain("scheduledShocks", state.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", state.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.True((int)(await student.GetAsync($"/api/v1/sessions/{ids.Session}/state?view=instructor")).StatusCode >= 400);
    }
    [Fact]
    public async Task Student_recovery_and_history_exclude_other_team_and_unreleased_unscoped_secrets()
    {
        await using var scope = await database.CreateScope(); var ids = await scope.BuildTwoTeamSession();
        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        scope.Platform.ActionSubmissions.Add(new ActionSubmissionRow { Id=Guid.NewGuid(),SessionId=ids.Session,TeamId=ids.Teams[1],UserId=ids.Students[1],RoleAssignmentId=ids.Assignments[1],RoundNumber=session.RoundNumber,ActionCode="CHANGE_OUTPUT",PayloadJson="{\"privateValue\":\"OTHER_TEAM_SECRET\"}",IdempotencyKey=Guid.NewGuid().ToString(),SubmittedAt=DateTimeOffset.UtcNow,SubmittedPhase="Decision" });
        foreach (var type in new[] { "FutureShockScheduled", "InstructorAssessment", "SessionStarted" }) scope.Platform.Events.Add(new EventRow { Id=Guid.NewGuid(),SessionId=ids.Session,RoundNumber=1,Type=type,OccurredAt=DateTimeOffset.UtcNow,DataJson="{\"private\":\"UNRELEASED_SECRET\"}" });
        await scope.Platform.SaveChangesAsync();
        using var f = new RealJwtApiFactory(database.ConnectionString); using var a = await Client(f, ids.Students[0]);
        var state = await a.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/state");
        Assert.Single(state.GetProperty("participants").EnumerateArray());
        Assert.Equal(ids.Students[0],state.GetProperty("participants")[0].GetProperty("userId").GetGuid());
        Assert.Empty(state.GetProperty("currentRoundSubmissions").EnumerateArray());
        Assert.DoesNotContain(ids.Teams[1].ToString(),state.ToString()); Assert.DoesNotContain(ids.Students[1].ToString(),state.ToString());
        Assert.DoesNotContain("OTHER_TEAM_SECRET",state.ToString()); Assert.False(state.TryGetProperty("seed",out _)); Assert.False(state.TryGetProperty("manifest",out _));
        var history = await a.GetStringAsync($"/api/v1/sessions/{ids.Session}/history"); Assert.DoesNotContain("UNRELEASED_SECRET",history); Assert.DoesNotContain("FutureShockScheduled",history); Assert.DoesNotContain("InstructorAssessment",history);
        using var request=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/sessions/{ids.Session}/actions") { Content=JsonContent.Create(new {teamId=ids.Teams[1],roleAssignmentId=ids.Assignments[1],actionCode="CHANGE_OUTPUT",payload=new{delta=1}}) };request.Headers.Add("Idempotency-Key",Guid.NewGuid().ToString());Assert.Equal(HttpStatusCode.NotFound,(await a.SendAsync(request)).StatusCode);
    }
    [Fact]
    public async Task Real_student_can_submit_only_own_role_actions_in_current_phase()
    {
        await using var scope = await database.CreateScope(); var ids = await scope.BuildStartedSession();
        using var f = new RealJwtApiFactory(database.ConnectionString); using var student = await Client(f, ids.Student);
        async Task<HttpResponseMessage> Submit(Guid assignment, string actionCode) {
            using var r = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/sessions/{ids.Session}/actions") { Content = JsonContent.Create(new { teamId = ids.Team, roleAssignmentId = assignment, actionCode, payload = new { direction = "increase" } }) };
            r.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString()); return await student.SendAsync(r);
        }
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Submit(ids.Assignment, "CHANGE_OUTPUT")).StatusCode);
        await scope.Workflow.AdvancePhaseAsync(ids.Instructor, ids.Session, "Decision", default);
        Assert.Equal(HttpStatusCode.NotFound, (await Submit(Guid.NewGuid(), "CHANGE_OUTPUT")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Submit(ids.Assignment, "INSTRUCTOR_SHOCK")).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await Submit(ids.Assignment, "CHANGE_OUTPUT")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await student.PutAsJsonAsync($"/api/v1/sessions/{ids.Session}/participants/me/readiness",new { ready = true })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await student.PutAsJsonAsync($"/api/v1/sessions/{ids.Session}/rounds/current/readiness",new { ready = true })).StatusCode);
    }
    [Fact]
    public async Task Competitive_market_private_information_and_unreleased_results_are_team_isolated()
    {
        await using var scope = await database.CreateScope(); var ids = await scope.BuildTwoTeamSession();
        using var f = new RealJwtApiFactory(database.ConnectionString); using var services = f.Services.CreateScope();
        var workflow = services.ServiceProvider.GetRequiredService<SimulationPlatform.Application.Classrooms.IClassroomWorkflow>();
        var classroom = await scope.Platform.Sessions.Where(x=>x.Id==ids.Session).Select(x=>x.ClassroomId).SingleAsync();
        var definition = await workflow.CreateDefinitionAsync(ids.Instructor,"Private market fixture",default);
        var manifest = new SimulationPlatform.Application.Classrooms.ScenarioManifest("Economics.CompetitiveMarket","1.0.0",1,
            JsonSerializer.SerializeToElement(new SimulationPlatform.Simulations.Economics.CompetitiveMarket.MarketConfiguration()),
            ["Briefing","Decision","Locked","Results"], new() { ["Briefing"]=["Decision"],["Decision"]=["Locked"],["Locked"]=["Results"],["Results"]=["Briefing"] },
            [new("BUYER","Buyer",0,10,["MARKET_VIEW_BUYER_INFO","MARKET_SUBMIT_BID"])],
            [new("SUBMIT_BUYER_BID","MARKET_SUBMIT_BID",["Decision"])], []);
        var version = await workflow.PublishScenarioAsync(ids.Instructor,definition,"Privacy fixture",manifest,default);
        var session = await workflow.CreateSessionAsync(ids.Instructor,classroom,version,7,default);
        foreach (var studentId in ids.Students)
            scope.Platform.Participants.Add(new ParticipantRow { Id=Guid.NewGuid(), SessionId=session, UserId=studentId, JoinedAt=DateTimeOffset.UtcNow });
        await scope.Platform.SaveChangesAsync();
        var teams = new Guid[2];
        for(var index=0;index<2;index++) { teams[index]=await workflow.CreateTeamAsync(ids.Instructor,session,"Private team "+index,default);await workflow.AddTeamMemberAsync(ids.Instructor,session,teams[index],ids.Students[index],default);await workflow.AssignRoleAsync(ids.Instructor,session,teams[index],ids.Students[index],"BUYER",default);await workflow.SetReadyAsync(ids.Students[index],session,true,default); }
        await workflow.StartSessionAsync(ids.Instructor,session,default);
        var b = await scope.Platform.Snapshots.SingleAsync(x=>x.SessionId==session&&x.TeamId==teams[1]);
        var bState = System.Text.Json.Nodes.JsonNode.Parse(b.StateJson)!; bState["buyers"]![0]!["valuation"]=54321; b.StateJson=bState.ToJsonString();
        var a = await scope.Platform.Snapshots.SingleAsync(x=>x.SessionId==session&&x.TeamId==teams[0]);
        var next = System.Text.Json.Nodes.JsonNode.Parse(a.StateJson)!; next["buyers"]![0]!["valuation"]=98765;
        scope.Platform.Snapshots.Add(new SnapshotRow { Id=Guid.NewGuid(),SessionId=session,TeamId=teams[0],RoundNumber=1,ModelIdentifier="Economics.CompetitiveMarket",ModelVersion="1.0.0",StateJson=next.ToJsonString(),CreatedAt=DateTimeOffset.UtcNow }); await scope.Platform.SaveChangesAsync();
        using var student = await Client(f,ids.Students[0]); var state=await student.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{session}/state?view=student");
        Assert.DoesNotContain("54321",state.ToString());Assert.DoesNotContain("98765",state.ToString());Assert.DoesNotContain("sellerInformation",state.ToString());Assert.DoesNotContain(teams[1].ToString(),state.ToString());
        Assert.True(state.GetProperty("visibleState").TryGetProperty("buyerInformation",out _));
        var row=await scope.Platform.Sessions.SingleAsync(x=>x.Id==session);row.Phase="Results";await scope.Platform.SaveChangesAsync();
        var released=await student.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{session}/state?view=student");Assert.Contains("98765",released.ToString());Assert.DoesNotContain("54321",released.ToString());
    }
    [Fact]
    public async Task Instructor_ownership_and_student_lobby_history_remain_enforced()
    {
        await using var scope=await database.CreateScope();var ids=await scope.BuildStartedSession();using var f=new RealJwtApiFactory(database.ConnectionString);using var owner=await Client(f,ids.Instructor);using var other=await Client(f,ids.OtherInstructor);using var student=await Client(f,ids.Student);
        Assert.Equal(HttpStatusCode.OK,(await owner.GetAsync($"/api/v1/sessions/{ids.Session}/state?view=instructor")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync($"/api/v1/sessions/{ids.Session}/state?view=instructor")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync($"/api/v1/sessions/{ids.Session}/setup")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/commands/pause",new{})).StatusCode);
        await owner.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/commands/pause",new{});
        using var action=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/sessions/{ids.Session}/actions") {Content=JsonContent.Create(new{teamId=ids.Team,roleAssignmentId=ids.Assignment,actionCode="CHANGE_OUTPUT",payload=new{delta=1}})};action.Headers.Add("Idempotency-Key",Guid.NewGuid().ToString());Assert.Equal(HttpStatusCode.UnprocessableEntity,(await student.SendAsync(action)).StatusCode);
        var participant=await scope.Platform.Participants.SingleAsync(x=>x.SessionId==ids.Session&&x.UserId==ids.Student);participant.TeamId=null;await scope.Platform.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.OK,(await student.GetAsync($"/api/v1/sessions/{ids.Session}/history?view=student")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await student.GetAsync($"/api/v1/sessions/{ids.Session}/state?view=student")).StatusCode);
    }
}
public sealed class RealJwtApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Platform", connectionString);
        builder.UseSetting("Authentication:Jwt:Issuer", "SimulationPlatform");
        builder.UseSetting("Authentication:Jwt:Audience", "SimulationPlatform.Client");
        builder.UseSetting("Authentication:Jwt:SigningKey", SecureApiFactory.Key);
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string,string?> { ["ConnectionStrings:Platform"]=connectionString,["Authentication:Jwt:Issuer"]="SimulationPlatform",["Authentication:Jwt:Audience"]="SimulationPlatform.Client",["Authentication:Jwt:SigningKey"]=SecureApiFactory.Key }));
        builder.ConfigureServices(s=> { foreach(var d in s.Where(x=>x.ServiceType==typeof(IHostedService)).ToArray())s.Remove(d); });
    }
}
