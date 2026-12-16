using SimulationPlatform.Application.Classrooms;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Identity;

namespace Tests.Integration;

public sealed class ClassroomSessionLobbyTests(ClassroomDatabase database) : IClassFixture<ClassroomDatabase>
{
    private static HttpClient Client(DiscoveryApiFactory factory, Guid id, string role)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", id.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return client;
    }

    private async Task<(ClassroomScope scope, WorkflowIds ids, Guid classroom, Guid newcomer)> DraftSession(bool open)
    {
        var scope = await database.CreateScope();
        var ids = await scope.BuildStartedSession();
        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Draft";
        session.IsOpen = open;
        await scope.Platform.SaveChangesAsync();
        var newcomer = await scope.AddUser(PlatformRoles.Student);
        await scope.Workflow.EnrollAsync(ids.Instructor, session.ClassroomId, newcomer, default);
        return (scope, ids, session.ClassroomId, newcomer);
    }

    [Fact]
    public async Task Student_joins_open_session_without_a_code_only_when_enrolled_and_open()
    {
        var (scope, ids, _, newcomer) = await DraftSession(open: false);
        await using var _s = scope;
        var closed = await Assert.ThrowsAsync<DomainException>(async () => await scope.Workflow.JoinSessionAsync(newcomer, ids.Session, default));
        Assert.Equal("session.admission_closed", closed.Code);

        await scope.Workflow.SetSessionOpenAsync(ids.Instructor, ids.Session, true, default);
        var lobby = await scope.Workflow.JoinSessionAsync(newcomer, ids.Session, default);
        Assert.Equal("Active", lobby.ParticipationStatus);
        Assert.Null(lobby.Participation!.TeamId);
        Assert.False(lobby.Participation.IsReady);
        await scope.Workflow.JoinSessionAsync(newcomer, ids.Session, default);
        Assert.Equal(1, await scope.Platform.Participants.CountAsync(x => x.SessionId == ids.Session && x.UserId == newcomer));

        var outsider = await scope.AddUser(PlatformRoles.Student);
        var denied = await Assert.ThrowsAsync<DomainException>(async () => await scope.Workflow.JoinSessionAsync(outsider, ids.Session, default));
        Assert.Equal("session.not_found", denied.Code);
    }

    [Fact]
    public async Task Team_and_role_selection_enforces_capacity_and_resets_readiness_on_change()
    {
        var (scope, ids, _, newcomer) = await DraftSession(open: true);
        await using var _s = scope;
        var green = await scope.Workflow.CreateTeamAsync(ids.Instructor, ids.Session, "Green", default);
        var red = await scope.Workflow.CreateTeamAsync(ids.Instructor, ids.Session, "Red", default);
        await scope.Workflow.JoinSessionAsync(newcomer, ids.Session, default);

        var full = await Assert.ThrowsAsync<DomainException>(async () => await scope.Workflow.SelectTeamAsync(newcomer, ids.Session, ids.Team, default));
        Assert.Equal("team.full", full.Code);
        await Assert.ThrowsAsync<DomainException>(async () => await scope.Workflow.SelectRoleAsync(newcomer, ids.Session, "PRODUCER", default));

        await scope.Workflow.SelectTeamAsync(newcomer, ids.Session, green, default);
        await scope.Workflow.SelectRoleAsync(newcomer, ids.Session, "PRODUCER", default);
        await scope.Workflow.SetReadyAsync(newcomer, ids.Session, true, default);
        var ready = await scope.Workflow.GetLobbyAsync(newcomer, ids.Session, default);
        Assert.True(ready.Participation!.IsReady);
        Assert.Equal("PRODUCER", ready.Participation.RoleCode);

        var moved = await scope.Workflow.SelectTeamAsync(newcomer, ids.Session, red, default);
        Assert.Equal(red, moved.Participation!.TeamId);
        Assert.Null(moved.Participation.RoleCode);
        Assert.False(moved.Participation.IsReady);
        Assert.Equal(0, await scope.Platform.RoleAssignments.CountAsync(x => x.SessionId == ids.Session && x.UserId == newcomer && x.RevokedAt == null));
    }

    [Fact]
    public async Task Opening_requires_a_team_and_classroom_session_list_hides_closed_drafts()
    {
        var scope = await database.CreateScope();
        await using var _s = scope;
        var ids = await scope.BuildStartedSession();
        var classroom = await scope.Platform.Sessions.Where(x => x.Id == ids.Session).Select(x => x.ClassroomId).SingleAsync();
        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Draft";
        session.IsOpen = false;
        await scope.Platform.SaveChangesAsync();
        var newcomer = await scope.AddUser(PlatformRoles.Student);
        await scope.Workflow.EnrollAsync(ids.Instructor, classroom, newcomer, default);

        Assert.Empty(await scope.Workflow.ListClassroomSessionsForMemberAsync(newcomer, classroom, default));
        await scope.Workflow.SetSessionOpenAsync(ids.Instructor, ids.Session, true, default);
        var item = Assert.Single(await scope.Workflow.ListClassroomSessionsForMemberAsync(newcomer, classroom, default));
        Assert.True(item.CanJoin);
        Assert.False(item.IsReadOnly);
        await scope.Workflow.SetSessionOpenAsync(ids.Instructor, ids.Session, false, default);
        Assert.Empty(await scope.Workflow.ListClassroomSessionsForMemberAsync(newcomer, classroom, default));
    }

    [Fact]
    public async Task Completed_session_is_read_only_but_stays_visible_to_participants()
    {
        var (scope, ids, classroom, newcomer) = await DraftSession(open: true);
        await using var _s = scope;
        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Completed";
        await scope.Platform.SaveChangesAsync();

        var item = Assert.Single(await scope.Workflow.ListClassroomSessionsForMemberAsync(ids.Student, classroom, default));
        Assert.True(item.IsReadOnly);
        Assert.False(item.CanJoin);
        Assert.Empty(await scope.Workflow.ListClassroomSessionsForMemberAsync(newcomer, classroom, default));

        var lobby = await scope.Workflow.GetLobbyAsync(ids.Student, ids.Session, default);
        Assert.True(lobby.IsReadOnly);
        Assert.False(lobby.CanChangeSelection);
        await Assert.ThrowsAsync<DomainException>(async () => await scope.Workflow.SelectTeamAsync(ids.Student, ids.Session, ids.Team, default));
        await Assert.ThrowsAsync<DomainException>(async () => await scope.Workflow.SelectRoleAsync(ids.Student, ids.Session, "PRODUCER", default));
        await Assert.ThrowsAsync<DomainException>(async () => await scope.Workflow.JoinSessionAsync(newcomer, ids.Session, default));
    }

    [Fact]
    public async Task Deleting_a_classroom_with_an_active_session_is_blocked()
    {
        var (scope, ids, classroom, _) = await DraftSession(open: true);
        await using var _s = scope;
        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Running";
        await scope.Platform.SaveChangesAsync();
        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var instructor = Client(factory, ids.Instructor, "Instructor");

        var response = await instructor.DeleteAsync($"/api/v1/classrooms/{classroom}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("classroom.active_session", await response.Content.ReadAsStringAsync());
        Assert.False(await scope.Platform.Classrooms.IgnoreQueryFilters().AnyAsync(x => x.Id == classroom && x.DeletedAt != null));
    }

    [Fact]
    public async Task Deleting_a_classroom_hides_it_invalidates_its_code_and_preserves_data()
    {
        var (scope, ids, classroom, newcomer) = await DraftSession(open: true);
        await using var _s = scope;
        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var instructor = Client(factory, ids.Instructor, "Instructor");
        using var student = Client(factory, newcomer, "Student");
        var code = (await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/classrooms/{classroom}/join-code")).GetProperty("joinCode").GetString();
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync($"/api/v1/classrooms/{classroom}/sessions")).StatusCode);

        var impact = await instructor.GetFromJsonAsync<ClassroomClosureImpact>($"/api/v1/classrooms/{classroom}/closure-impact");
        using var close = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/classrooms/{classroom}/closure");
        close.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        close.Content = JsonContent.Create(new CloseClassroomRequest(impact!.ImpactToken, true, "Fixture classroom closure"));
        Assert.True((await instructor.SendAsync(close)).IsSuccessStatusCode);

        var mine = await student.GetFromJsonAsync<JsonElement>("/api/v1/me/classrooms");
        Assert.DoesNotContain(mine.EnumerateArray(), x => x.GetProperty("classroomId").GetGuid() == classroom);
        var instructorList = (await instructor.GetFromJsonAsync<JsonElement>("/api/v1/classrooms")).GetProperty("items");
        Assert.DoesNotContain(instructorList.EnumerateArray(), x => x.GetProperty("classroomId").GetGuid() == classroom);
        var reuse = await student.PostAsJsonAsync("/api/v1/classroom-join-requests", new { code });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/v1/classrooms/{classroom}/sessions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/v1/sessions/{ids.Session}/lobby")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await student.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/join", new { })).StatusCode);

        Assert.True(await scope.Platform.Classrooms.IgnoreQueryFilters().AnyAsync(x => x.Id == classroom && x.DeletedAt != null));
        Assert.True(await scope.Platform.Sessions.IgnoreQueryFilters().AnyAsync(x => x.Id == ids.Session));
        Assert.True(await scope.Platform.Participants.AnyAsync(x => x.SessionId == ids.Session && x.UserId == ids.Student));
    }

    [Fact]
    public async Task Deleting_a_classroom_with_an_active_session_is_rejected()
    {
        var scope = await database.CreateScope();
        await using var _s = scope;
        var ids = await scope.BuildStartedSession();
        var classroom = await scope.Platform.Sessions.Where(x => x.Id == ids.Session).Select(x => x.ClassroomId).SingleAsync();

        var conflict = await Assert.ThrowsAsync<DomainException>(async () =>
            await scope.Workflow.DeleteClassroomAsync(ids.Instructor, classroom, "trace", default));
        Assert.Equal("classroom.active_session", conflict.Code);
        Assert.False(await scope.Platform.Classrooms.AnyAsync(x => x.Id == classroom && x.DeletedAt != null));

        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Completed";
        session.CompletedAt = DateTimeOffset.UtcNow;
        await scope.Platform.SaveChangesAsync();

        var impact = await scope.Workflow.PreviewClosureAsync(ids.Instructor, classroom, default);
        await scope.Workflow.CloseClassroomAsync(ids.Instructor, classroom, new(impact.ImpactToken, true, "Fixture closure"), Guid.NewGuid().ToString(), "trace", default);
        Assert.True(await scope.Platform.Classrooms.IgnoreQueryFilters().AnyAsync(x => x.Id == classroom && x.DeletedAt != null));
    }

    [Fact]
    public async Task Classroom_detail_reports_member_and_session_summary_counts()
    {
        var (scope, ids, classroom, _) = await DraftSession(open: true);
        await using var _s = scope;
        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var instructor = Client(factory, ids.Instructor, "Instructor");

        var detail = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/classrooms/{classroom}");
        var summary = detail.GetProperty("summary");
        Assert.Equal(2, summary.GetProperty("members").GetInt32());
        Assert.Equal(1, summary.GetProperty("sessions").GetInt32());
        Assert.Equal(0, summary.GetProperty("completed").GetInt32());
        Assert.Equal(1, summary.GetProperty("draftOrOpen").GetInt32());
        Assert.Equal(0, summary.GetProperty("active").GetInt32());
    }

    [Fact]
    public async Task Session_codes_and_session_join_requests_are_retired()
    {
        var (scope, ids, _, newcomer) = await DraftSession(open: true);
        await using var _s = scope;
        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var instructor = Client(factory, ids.Instructor, "Instructor");
        using var student = Client(factory, newcomer, "Student");
        var response = await student.PostAsJsonAsync("/api/v1/session-join-requests", new { code = "ANY" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("session.join_code_retired", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await instructor.GetAsync($"/api/v1/sessions/{ids.Session}/join-code")).StatusCode);
    }
}
