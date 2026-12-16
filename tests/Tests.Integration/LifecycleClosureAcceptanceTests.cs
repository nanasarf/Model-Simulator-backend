using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Infrastructure.World;

namespace Tests.Integration;

public sealed partial class WorldFoundationAcceptanceTests
{
    private static async Task<HttpResponseMessage> Close(HttpClient owner, Guid classroom, ClassroomClosureImpact impact, string key, string reason = "Isolated fixture closure", bool confirm = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/classrooms/{classroom}/closure");
        request.Headers.Add("Idempotency-Key", key);
        request.Content = JsonContent.Create(new CloseClassroomRequest(impact.ImpactToken, confirm, reason));
        return await owner.SendAsync(request);
    }

    [Theory]
    [InlineData("Running", 1)] [InlineData("Paused", 2)] [InlineData("Draft", 2)] [InlineData("Completed", 1)]
    public async Task Confirmed_closure_preserves_history_revokes_access_and_recovers_receipt(string status, int policy)
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: policy);
        if (status == "Completed")
        {
            await Advance(factory, lab, "Decision");
            for (var i = 0; i < 4; i++)
            {
                using var student = await Client(factory, lab.Students[i]);
                Assert.Equal(HttpStatusCode.Accepted, (await Quote(student, lab, i, new { price = i % 2 == 0 ? 80 : 20, quantity = 1 }, Guid.NewGuid().ToString())).StatusCode);
                await MarkReady(factory, lab, i);
            }
            await Advance(factory, lab, "Locked");
            using var instructor = await Client(factory, lab.Instructor);
            foreach (var team in lab.Teams)
                Assert.Equal(HttpStatusCode.OK, (await instructor.PostAsJsonAsync($"/api/v1/sessions/{lab.Session}/rounds/current/execute", new { teamId = team, executionId = Guid.NewGuid() })).StatusCode);
            await Advance(factory, lab, "Reflection"); await Advance(factory, lab, "Completed");
        }
        else await seed.Platform.Sessions.Where(x => x.Id == lab.Session).ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, status));
        var historicalResults = await seed.Platform.Snapshots.AsNoTracking().Where(x => x.SessionId == lab.Session).OrderBy(x => x.Id).Select(x => x.StateJson).ToArrayAsync();
        using var owner = await Client(factory, lab.Instructor); using var buyer = await Client(factory, lab.Students[0]);
        using var stranger = await Client(factory, await seed.AddUser(PlatformRoles.Instructor));
        var previewPath = $"/api/v1/classrooms/{lab.Classroom}/closure-impact";
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.GetAsync(previewPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(previewPath)).StatusCode);
        var impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>(previewPath))!;
        Assert.True(impact.ActiveParticipations >= 4); Assert.True(impact.Sessions.Count >= 2);
        var key = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Close(owner, lab.Classroom, impact, key, confirm: false)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Close(owner, lab.Classroom, impact, key, reason: " ")).StatusCode);
        var response = await Close(owner, lab.Classroom, impact, key); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var receipt = (await response.Content.ReadFromJsonAsync<ClassroomClosureReceipt>())!;
        Assert.Equal(receipt.OperationId, (await (await Close(owner, lab.Classroom, impact, key)).Content.ReadFromJsonAsync<ClassroomClosureReceipt>())!.OperationId);
        Assert.Equal(receipt.OperationId, (await owner.GetFromJsonAsync<ClassroomClosureReceipt>($"/api/v1/classrooms/{lab.Classroom}/closure"))!.OperationId);
        Assert.Equal(HttpStatusCode.Conflict, (await Close(owner, lab.Classroom, impact, key, "Different content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/classrooms/{lab.Classroom}/closure")).StatusCode);
        foreach (var client in new[] { owner, buyer })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/sessions/{lab.Session}/state")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/sessions/{lab.Session}/workflow")).StatusCode);
        }
        seed.Platform.ChangeTracker.Clear();
        var stored = await seed.Platform.Sessions.IgnoreQueryFilters().SingleAsync(x => x.Id == lab.Session);
        Assert.Equal(status == "Completed" ? "Completed" : "Cancelled", stored.Status);
        Assert.Equal(lab.Classroom, stored.ClassroomId); Assert.Equal(status == "Completed" ? "Completed" : "Briefing", stored.Phase);
        Assert.Equal(historicalResults, await seed.Platform.Snapshots.AsNoTracking().Where(x => x.SessionId == lab.Session).OrderBy(x => x.Id).Select(x => x.StateJson).ToArrayAsync());
        if (status == "Completed") Assert.NotNull(stored.CompletedAt);
        Assert.All(await seed.Platform.Participants.Where(x => x.SessionId == lab.Session).ToListAsync(), x => { Assert.Equal("Closed", x.Status); Assert.NotNull(x.TeamId); Assert.False(x.IsReady); });
        Assert.False(await seed.Platform.RoleAssignments.AnyAsync(x => x.SessionId == lab.Session && x.RevokedAt == null));
        Assert.True(await seed.Platform.SessionManifests.AnyAsync(x => x.SessionId == lab.Session));
        Assert.Equal(impact.PreservedSnapshots, await seed.Platform.Snapshots.CountAsync(x => impact.Sessions.Select(s => s.SessionId).Contains(x.SessionId)));
        Assert.Equal(1, await seed.Platform.AuditRecords.CountAsync(x => x.Action == "Classroom.Closed" && x.ResourceId == lab.Classroom.ToString()));
    }

    [Theory] [InlineData(1)] [InlineData(2)]
    public async Task Workflow_projects_frozen_transitions_readiness_and_instructor_commands(int version)
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: version);
        using var owner = await Client(factory, lab.Instructor); using var buyer = await Client(factory, lab.Students[0]);
        var path = $"/api/v1/sessions/{lab.Session}/workflow";
        var student = (await buyer.GetFromJsonAsync<SessionWorkflowView>(path))!;
        Assert.False(student.Participant!.RoundReadinessAccepted); Assert.Equal("readiness.phase_not_required", Assert.Single(student.Participant.SetReady.Blockers).Code);
        Assert.Null(student.Instructor); Assert.Null(student.Progress.ActiveParticipants);
        var instructor = (await owner.GetFromJsonAsync<SessionWorkflowView>(path))!;
        Assert.True(instructor.Instructor!.Pause.CanInvoke); Assert.False(instructor.Instructor.Start.CanInvoke);
        Assert.Contains(instructor.NextTransitions, x => x.TargetPhase == "Decision" && x.Permission.CanInvoke);
        using (var scope = factory.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<IClassroomWorkflow>().AdvancePhaseAsync(lab.Instructor, lab.Session, "Decision", default);
        student = (await buyer.GetFromJsonAsync<SessionWorkflowView>(path))!;
        Assert.True(student.Participant!.RoundReadinessAccepted); Assert.True(student.Participant.MustSubmitBeforeReady); Assert.False(student.Participant.SetReady.CanInvoke);
        Assert.True(student.Participant.SetNotReady.CanInvoke);
        Assert.Equal(HttpStatusCode.Accepted, (await Quote(buyer, lab, 0, new { price = 80, quantity = 1 }, Guid.NewGuid().ToString(), generation: version == 2 ? 0 : null)).StatusCode);
        student = (await buyer.GetFromJsonAsync<SessionWorkflowView>(path))!; Assert.True(student.Participant!.SetReady.CanInvoke);
        Assert.Equal(HttpStatusCode.NoContent, (await buyer.PutAsJsonAsync($"/api/v1/sessions/{lab.Session}/rounds/current/readiness", new { ready = true })).StatusCode);
        Assert.True((await buyer.GetFromJsonAsync<SessionWorkflowView>(path))!.Participant!.CurrentRoundReady);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/v1/sessions/{lab.Session}/commands/pause", null)).StatusCode);
        Assert.False((await buyer.GetFromJsonAsync<SessionWorkflowView>(path))!.Participant!.RoundReadinessAccepted);
        Assert.True((await owner.GetFromJsonAsync<SessionWorkflowView>(path))!.Instructor!.Resume.CanInvoke);
        using var stranger = await Client(factory, await seed.AddUser(PlatformRoles.Student));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Closure_blocks_stale_preview_and_racing_confirmations_without_losing_accepted_evidence()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2);
        using var owner = await Client(factory, lab.Instructor); using var buyer = await Client(factory, lab.Students[0]);
        var impactPath = $"/api/v1/classrooms/{lab.Classroom}/closure-impact";
        var old = (await owner.GetFromJsonAsync<ClassroomClosureImpact>(impactPath))!;
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/v1/sessions/{lab.Session}/commands/advance-phase", new { targetPhase = "Decision" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Close(owner, lab.Classroom, old, Guid.NewGuid().ToString())).StatusCode);
        var impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>(impactPath))!;
        var confirm = Quote(buyer, lab, 0, new { price = 80, quantity = 1 }, Guid.NewGuid().ToString(), generation: 0);
        var close = Close(owner, lab.Classroom, impact, Guid.NewGuid().ToString());
        await Task.WhenAll(confirm, close);
        var confirmed = await confirm; var closed = await close;
        if (confirmed.StatusCode == HttpStatusCode.Accepted)
        {
            Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
            Assert.Equal(1, await seed.Platform.ActionSubmissions.CountAsync(x => x.SessionId == lab.Session));
            impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>(impactPath))!;
            Assert.Equal(HttpStatusCode.OK, (await Close(owner, lab.Classroom, impact, Guid.NewGuid().ToString())).StatusCode);
            Assert.Equal(1, await seed.Platform.ActionSubmissions.CountAsync(x => x.SessionId == lab.Session));
        }
        else { Assert.Equal(HttpStatusCode.OK, closed.StatusCode); Assert.Equal(HttpStatusCode.NotFound, confirmed.StatusCode); }
    }

    [Fact]
    public async Task Closure_rollback_leaves_no_partial_cancellation_or_committed_receipt()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2);
        using var owner = await Client(factory, lab.Instructor);
        var impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>($"/api/v1/classrooms/{lab.Classroom}/closure-impact"))!;
        using var failing = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddDbContext<PlatformDbContext>(options => options.AddInterceptors(new ClosureFailure()))));
        using var client = await Client(failing, lab.Instructor);
        var key = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.InternalServerError, (await Close(client, lab.Classroom, impact, key)).StatusCode);
        Assert.True(await seed.Platform.Classrooms.AnyAsync(x => x.Id == lab.Classroom));
        Assert.Equal("Running", await seed.Platform.Sessions.Where(x => x.Id == lab.Session).Select(x => x.Status).SingleAsync());
        Assert.False(await seed.Platform.AuditRecords.AnyAsync(x => x.Action == "Classroom.Closed" && x.ResourceId == lab.Classroom.ToString()));
        Assert.False(await seed.Platform.Outbox.AnyAsync(x => x.Type == "SessionAccessClosed" && x.AggregateId == lab.Session));
        Assert.False(await seed.Platform.IdempotencyRecords.AnyAsync(x => x.Key == key));
        Assert.Equal(HttpStatusCode.OK, (await Close(owner, lab.Classroom, impact, key)).StatusCode);
    }
    [Fact]
    public async Task Workflow_uses_frozen_native_graph_and_returns_opaque_unknown_policy_without_secrets()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var native = await Market(seed, factory, false);
        using var owner = await Client(factory, native.Instructor); using var student = await Client(factory, native.Students[0]);
        var manifestRow = await seed.Platform.SessionManifests.SingleAsync(x => x.SessionId == native.Session);
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(manifestRow.ManifestJson, JsonOptions)!;
        // Fixture-only graph deliberately differs from the generic phase sequence.
        manifest = manifest with { AllowedTransitions = new() { ["Briefing"] = ["Reflection"] } };
        manifestRow.ManifestJson = JsonSerializer.Serialize(manifest, JsonOptions);
        await seed.Platform.SaveChangesAsync();
        var view = (await student.GetFromJsonAsync<SessionWorkflowView>($"/api/v1/sessions/{native.Session}/workflow"))!;
        Assert.Null(view.Gameplay); Assert.Equal("Reflection", Assert.Single(view.NextTransitions).TargetPhase);
        var published = await seed.Platform.ScenarioVersions.SingleAsync(x => x.Id == native.Scenario);
        published.ManifestJson = JsonSerializer.Serialize(manifest with { AllowedTransitions = new() }, JsonOptions);
        await seed.Platform.SaveChangesAsync();
        Assert.Single((await owner.GetFromJsonAsync<SessionWorkflowView>($"/api/v1/sessions/{native.Session}/workflow"))!.NextTransitions);
        manifestRow.ManifestJson = JsonSerializer.Serialize(manifest with { Gameplay = new("Future.PrivatePolicy", 77) }, JsonOptions);
        await seed.Platform.SaveChangesAsync();
        using var restarted = new RealJwtApiFactory(database.ConnectionString);
        using var recovered = await Client(restarted, native.Instructor);
        var json = await recovered.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{native.Session}/workflow");
        Assert.Equal(77, json.GetProperty("gameplay").GetProperty("version").GetInt32());
        Assert.False(json.GetProperty("nextTransitions")[0].GetProperty("permission").GetProperty("canInvoke").GetBoolean());
        Assert.False(json.TryGetProperty("modelConfiguration", out _)); Assert.False(json.TryGetProperty("manifest", out _));
    }

    [Fact]
    public async Task Concurrent_join_and_repeated_closure_are_fenced_and_preserve_other_memberships()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2);
        using var owner = await Client(factory, lab.Instructor);
        var additional = await seed.AddUser(PlatformRoles.Student);
        using (var scope = factory.Services.CreateScope())
        {
            var workflow = scope.ServiceProvider.GetRequiredService<IClassroomWorkflow>();
            await workflow.EnrollAsync(lab.Instructor, lab.Classroom, additional, default);
            var draft = await workflow.CreateSessionAsync(lab.Instructor, lab.Classroom, lab.Scenario, 12, default);
            var team = await workflow.CreateTeamAsync(lab.Instructor, draft, "Fresh lobby", default);
            var renameVersion = await seed.Platform.Sessions.AsNoTracking().Where(x => x.Id == draft).Select(x => x.Version).SingleAsync();
            var renameKey = Guid.NewGuid().ToString();
            await workflow.RenameTeamAsync(lab.Instructor, draft, team, "Reviewed lobby", renameVersion, renameKey, default);
            await workflow.SetSessionOpenAsync(lab.Instructor, draft, true, default);
            var impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>($"/api/v1/classrooms/{lab.Classroom}/closure-impact"))!;
            using var member = await Client(factory, additional);
            var join = member.PostAsync($"/api/v1/sessions/{draft}/join", null);
            var key = Guid.NewGuid().ToString();
            var first = Close(owner, lab.Classroom, impact, key);
            var second = Close(owner, lab.Classroom, impact, key);
            await Task.WhenAll(join, first, second);
            var joined = await join; var closed = await first; var retried = await second;
            if (joined.IsSuccessStatusCode)
            {
                Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode); Assert.Equal(HttpStatusCode.Conflict, retried.StatusCode);
                impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>($"/api/v1/classrooms/{lab.Classroom}/closure-impact"))!;
                Assert.Equal(HttpStatusCode.OK, (await Close(owner, lab.Classroom, impact, Guid.NewGuid().ToString())).StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.NotFound, joined.StatusCode);
                Assert.Equal(HttpStatusCode.OK, closed.StatusCode); Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
                Assert.Equal((await closed.Content.ReadFromJsonAsync<ClassroomClosureReceipt>())!.OperationId,
                    (await retried.Content.ReadFromJsonAsync<ClassroomClosureReceipt>())!.OperationId);
            }
            Assert.False(await seed.Platform.Participants.AnyAsync(x => x.SessionId == draft && x.Status == "Active"));
            var denied = await Assert.ThrowsAsync<DomainException>(async () => await workflow.RenameTeamAsync(lab.Instructor, draft, team, "Reviewed lobby", renameVersion, renameKey, default));
            Assert.Equal("session.not_found", denied.Code);
        }
    }

    [Fact]
    public async Task Correction_and_closure_race_preserves_original_confirmation_and_correction_audit()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2); await Advance(factory, lab, "Decision");
        using var owner = await Client(factory, lab.Instructor); using var buyer = await Client(factory, lab.Students[0]);
        Assert.Equal(HttpStatusCode.Accepted, (await Quote(buyer, lab, 0, new { price = 80, quantity = 1 }, Guid.NewGuid().ToString(), generation: 0)).StatusCode);
        var path = $"/api/v1/classrooms/{lab.Classroom}/closure-impact";
        var impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>(path))!;
        var reopening = Reopen(owner, lab, Guid.NewGuid().ToString());
        var closing = Close(owner, lab.Classroom, impact, Guid.NewGuid().ToString());
        await Task.WhenAll(reopening, closing);
        var reopened = await reopening; var closed = await closing;
        if (reopened.IsSuccessStatusCode)
        {
            Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
            impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>(path))!;
            Assert.Equal(1, impact.PreservedCorrections);
            Assert.Equal(HttpStatusCode.OK, (await Close(owner, lab.Classroom, impact, Guid.NewGuid().ToString())).StatusCode);
            Assert.Single(await seed.Platform.DecisionSlotCorrections.Where(x => x.SessionId == lab.Session).ToListAsync());
        }
        else { Assert.Equal(HttpStatusCode.NotFound, reopened.StatusCode); Assert.Equal(HttpStatusCode.OK, closed.StatusCode); }
        Assert.Single(await seed.Platform.ActionSubmissions.Where(x => x.SessionId == lab.Session).ToListAsync());
        Assert.Empty(await seed.Platform.Executions.Where(x => x.SessionId == lab.Session).ToListAsync());
    }

    [Fact]
    public async Task Partial_execution_projection_and_closure_race_preserve_committed_results()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2); await Advance(factory, lab, "Decision");
        using var owner = await Client(factory, lab.Instructor);
        for (var i = 0; i < 4; i++)
        {
            using var student = await Client(factory, lab.Students[i]);
            Assert.Equal(HttpStatusCode.Accepted, (await Quote(student, lab, i, new { price = i % 2 == 0 ? 80 : 20, quantity = 1 }, Guid.NewGuid().ToString(), generation: 0)).StatusCode);
            await MarkReady(factory, lab, i);
        }
        await Advance(factory, lab, "Locked");
        var workflowPath = $"/api/v1/sessions/{lab.Session}/workflow";
        var executionPath = $"/api/v1/sessions/{lab.Session}/rounds/current/execute";
        Assert.All((await owner.GetFromJsonAsync<SessionWorkflowView>(workflowPath))!.Instructor!.TeamExecutions, x => Assert.True(x.Execute.CanInvoke));
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync(executionPath, new { teamId = lab.Teams[0], executionId = Guid.NewGuid() })).StatusCode);
        var projection = (await owner.GetFromJsonAsync<SessionWorkflowView>(workflowPath))!;
        Assert.Equal("Simulation", projection.Phase); Assert.Equal(1, projection.Progress.ExecutedTeams);
        Assert.False(projection.Instructor!.TeamExecutions.Single(x => x.TeamId == lab.Teams[0]).Execute.CanInvoke);
        Assert.True(projection.Instructor.TeamExecutions.Single(x => x.TeamId == lab.Teams[1]).Execute.CanInvoke);
        var snapshot = (await seed.Platform.Snapshots.AsNoTracking().SingleAsync(x => x.SessionId == lab.Session && x.TeamId == lab.Teams[0] && x.RoundNumber == 1)).StateJson;
        var path = $"/api/v1/classrooms/{lab.Classroom}/closure-impact";
        var impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>(path))!;
        var executing = owner.PostAsJsonAsync(executionPath, new { teamId = lab.Teams[1], executionId = Guid.NewGuid() });
        var closing = Close(owner, lab.Classroom, impact, Guid.NewGuid().ToString());
        await Task.WhenAll(executing, closing);
        var executed = await executing; var closed = await closing;
        if (executed.IsSuccessStatusCode)
        {
            Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
            impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>(path))!;
            Assert.Equal(HttpStatusCode.OK, (await Close(owner, lab.Classroom, impact, Guid.NewGuid().ToString())).StatusCode);
        }
        else { Assert.Equal(HttpStatusCode.NotFound, executed.StatusCode); Assert.Equal(HttpStatusCode.OK, closed.StatusCode); }
        Assert.Equal(snapshot, (await seed.Platform.Snapshots.AsNoTracking().SingleAsync(x => x.SessionId == lab.Session && x.TeamId == lab.Teams[0] && x.RoundNumber == 1)).StateJson);
        Assert.Equal(4, await seed.Platform.ActionSubmissions.CountAsync(x => x.SessionId == lab.Session));
    }

    [Fact]
    public async Task Closure_cancels_pending_admission_and_preserves_identity_enrollment_and_empty_delete_compatibility()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 1);
        using var owner = await Client(factory, lab.Instructor); var applicantId = await seed.AddUser(PlatformRoles.Student); using var applicant = await Client(factory, applicantId);
        var code = (await owner.GetFromJsonAsync<JsonElement>($"/api/v1/classrooms/{lab.Classroom}/join-code")).GetProperty("joinCode").GetString();
        Assert.Equal(HttpStatusCode.Accepted, (await applicant.PostAsJsonAsync("/api/v1/classroom-join-requests", new { code })).StatusCode);
        var impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>($"/api/v1/classrooms/{lab.Classroom}/closure-impact"))!;
        Assert.Equal(1, impact.PendingAdmissions);
        Assert.Equal(HttpStatusCode.OK, (await Close(owner, lab.Classroom, impact, Guid.NewGuid().ToString())).StatusCode);
        var admission = await seed.Platform.ClassroomJoinRequests.SingleAsync(x => x.ClassroomId == lab.Classroom && x.StudentUserId == applicantId);
        Assert.Equal("Cancelled", admission.Status); Assert.Equal(lab.Instructor, admission.ReviewedBy);
        Assert.False(await seed.Platform.ClassroomJoinCodes.AnyAsync(x => x.ClassroomId == lab.Classroom && x.IsActive));
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
        Assert.NotNull(await users.FindByIdAsync(applicantId.ToString()));
        var workflow = scope.ServiceProvider.GetRequiredService<IClassroomWorkflow>();
        var course = await workflow.CreateCourseAsync(lab.Instructor, "EMPTY-" + Guid.NewGuid(), "Empty deletion", default);
        var empty = await workflow.CreateClassroomAsync(lab.Instructor, course, "Empty", default);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/classrooms/{empty}")).StatusCode);
    }

    [Fact]
    public async Task Execution_projection_respects_frozen_graph_and_initialized_team_state()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var native = await Market(seed, factory, false);
        using var owner = await Client(factory, native.Instructor);
        await seed.Platform.Sessions.Where(x => x.Id == native.Session).ExecuteUpdateAsync(x => x.SetProperty(s => s.Phase, "Locked"));
        var row = await seed.Platform.SessionManifests.SingleAsync(x => x.SessionId == native.Session);
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(row.ManifestJson, JsonOptions)!;
        manifest = manifest with { AllowedTransitions = new() };
        row.ManifestJson = JsonSerializer.Serialize(manifest, JsonOptions); await seed.Platform.SaveChangesAsync();
        var view = (await owner.GetFromJsonAsync<SessionWorkflowView>($"/api/v1/sessions/{native.Session}/workflow"))!;
        Assert.Empty(view.NextTransitions);
        Assert.All(view.Instructor!.TeamExecutions, x => Assert.Equal("round.invalid_transition", Assert.Single(x.Execute.Blockers).Code));
        manifest = manifest with { AllowedTransitions = new() { ["Locked"] = ["Simulation"], ["Simulation"] = ["Results"] } };
        row.ManifestJson = JsonSerializer.Serialize(manifest, JsonOptions); await seed.Platform.SaveChangesAsync();
        view = (await owner.GetFromJsonAsync<SessionWorkflowView>($"/api/v1/sessions/{native.Session}/workflow"))!;
        Assert.All(view.Instructor!.TeamExecutions, x => Assert.True(x.Execute.CanInvoke));
        var missingStateTeam = Guid.NewGuid();
        seed.Platform.Teams.Add(new TeamRow { Id = missingStateTeam, SessionId = native.Session, Name = "Uninitialized isolated fixture", CreatedAt = DateTimeOffset.UtcNow });
        await seed.Platform.SaveChangesAsync();
        view = (await owner.GetFromJsonAsync<SessionWorkflowView>($"/api/v1/sessions/{native.Session}/workflow"))!;
        Assert.Equal("state.not_initialized", Assert.Single(view.Instructor!.TeamExecutions.Single(x => x.TeamId == missingStateTeam).Execute.Blockers).Code);
    }

    private sealed class ClosureFailure : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data, int result, CancellationToken ct = default)
        {
            if (data.Context!.ChangeTracker.Entries<AuditRow>().Any(x => x.Entity.Action == "Classroom.Closed")) throw new InvalidOperationException("Injected closure failure before commit");
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task Closure_invalidates_existing_world_connections_and_keeps_other_classrooms_available()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var market = await Market(seed, factory); var other = await Market(seed, factory);
        using var owner = await Client(factory, market.Instructor); using var buyer = await Client(factory, market.Students[0]);
        await using var wire = await PresenceWire.Connect(factory, buyer);
        await wire.Call("EnterWorld", market.Session);
        await using var sessionWire = await PresenceWire.Connect(factory, buyer, "/hubs/sessions");
        await sessionWire.Call("JoinSession", market.Session);
        var classroom = await seed.Platform.Sessions.Where(x => x.Id == market.Session).Select(x => x.ClassroomId).SingleAsync();
        var impact = (await owner.GetFromJsonAsync<ClassroomClosureImpact>($"/api/v1/classrooms/{classroom}/closure-impact"))!;
        Assert.Equal(HttpStatusCode.OK, (await Close(owner, classroom, impact, Guid.NewGuid().ToString())).StatusCode);
        // Reproduce the real race: authorization cleanup runs before outbox dispatch.
        using (var services = factory.Services.CreateScope())
        {
            var cleanup = new WorldPresenceCleanup(factory.Services.GetRequiredService<IServiceScopeFactory>(), factory.Services.GetRequiredService<WorldPresenceStore>(),
                factory.Services.GetRequiredService<WorldPresenceDelivery>(), services.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<WorldPresenceCleanup>>());
            await cleanup.Sweep(default);
        }
        Assert.Empty(factory.Services.GetRequiredService<WorldPresenceStore>().Members());
        Assert.NotEmpty(factory.Services.GetRequiredService<SessionConnectionRegistry>().ForSession(market.Session));
        using (var services = factory.Services.CreateScope())
        {
            var db = services.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var publisher = services.ServiceProvider.GetRequiredService<SimulationPlatform.Infrastructure.Outbox.IIntegrationEventPublisher>();
            foreach (var message in await db.Outbox.Where(x => x.Type == "SessionAccessClosed" && x.AggregateId == market.Session).ToListAsync())
                await publisher.PublishAsync(message.Id, message.Type, message.PayloadJson, default);
        }
        Assert.Equal("Closed", (await sessionWire.Event("SessionAccessRevoked")).GetProperty("status").GetString());
        Assert.Equal("Closed", (await wire.Event("WorldAccessRevoked")).GetProperty("status").GetString());
        Assert.Empty(factory.Services.GetRequiredService<SessionConnectionRegistry>().ForSession(market.Session));
        Assert.Empty(factory.Services.GetRequiredService<WorldPresenceStore>().Members());
        Assert.Contains("not_found", await sessionWire.Error("JoinSession", market.Session));
        Assert.Contains("not_found", await wire.Error("RecoverWorld", new { protocolVersion = 1, sessionId = market.Session }));
        using (var services = factory.Services.CreateScope())
        {
            var cleanup = new WorldPresenceCleanup(factory.Services.GetRequiredService<IServiceScopeFactory>(), factory.Services.GetRequiredService<WorldPresenceStore>(),
                factory.Services.GetRequiredService<WorldPresenceDelivery>(), services.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<WorldPresenceCleanup>>());
            await cleanup.Sweep(default);
        }
        Assert.Empty(factory.Services.GetRequiredService<WorldPresenceStore>().Members());
        using var unaffected = await Client(factory, other.Students[0]);
        Assert.Equal(HttpStatusCode.OK, (await unaffected.GetAsync($"/api/v1/sessions/{other.Session}/workflow")).StatusCode);
    }
}
