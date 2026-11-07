using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Domain.Runtime;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;

namespace Tests.Integration;

public sealed class ParticipantLifecycleTests(ClassroomDatabase database) : IClassFixture<ClassroomDatabase>
{
    private static HttpClient Client(DiscoveryApiFactory factory, Guid id, string role)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", id.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return client;
    }

    [Fact]
    public async Task Instructor_roster_distinguishes_active_participants_pending_requests_and_eligible_enrollments()
    {
        await using var scope = await database.CreateScope();
        var ids = await scope.BuildStartedSession();
        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Draft";
        var eligibleUserId = Guid.NewGuid();
        var email = $"eligible-{Guid.NewGuid():N}@test.local";
        await using (var identity = new IdentityDataContext(new DbContextOptionsBuilder<IdentityDataContext>()
            .UseNpgsql(database.ConnectionString).Options))
        {
            var studentRole = await identity.Roles.SingleOrDefaultAsync(x => x.Name == PlatformRoles.Student);
            if (studentRole is null)
            {
                studentRole = new ApplicationRole { Id = Guid.NewGuid(), Name = PlatformRoles.Student, NormalizedName = PlatformRoles.Student.ToUpperInvariant() };
                identity.Roles.Add(studentRole);
            }
            identity.Users.Add(new ApplicationUser { Id = eligibleUserId, UserName = email, NormalizedUserName = email.ToUpperInvariant(),
                Email = email, NormalizedEmail = email.ToUpperInvariant(), IsActive = true, CreatedAt = DateTimeOffset.UtcNow,
                SecurityStamp = Guid.NewGuid().ToString() });
            identity.UserRoles.Add(new IdentityUserRole<Guid> { UserId = eligibleUserId, RoleId = studentRole.Id });
            await identity.SaveChangesAsync();
        }
        await scope.Workflow.EnrollAsync(ids.Instructor, session.ClassroomId, eligibleUserId, default);

        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var instructor = Client(factory, ids.Instructor, "Instructor");
        using var eligibleStudent = Client(factory, eligibleUserId, "Student");
        var active = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/participants");
        var current = Assert.Single(active.EnumerateArray());
        Assert.Equal(ids.Student, current.GetProperty("userId").GetGuid());
        Assert.Equal("Active", current.GetProperty("status").GetString());
        Assert.NotEmpty(current.GetProperty("roleAssignments").EnumerateArray());

        using var eligibleSessions = await eligibleStudent.GetAsync($"/api/v1/classrooms/{scope.Platform.Sessions.Single(x => x.Id == ids.Session).ClassroomId}/sessions");
        Assert.Equal(HttpStatusCode.OK, eligibleSessions.StatusCode);
    }

    [Fact]
    public async Task Leave_is_idempotent_revokes_setup_and_action_access_and_student_can_rejoin_open_session()
    {
        await using var scope = await database.CreateScope();
        var ids = await scope.BuildStartedSession();
        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Draft";
        session.IsOpen = true;
        await scope.Platform.SaveChangesAsync();
        var participant = await scope.Platform.Participants.SingleAsync(x => x.SessionId == ids.Session && x.UserId == ids.Student);
        var originalParticipantId = participant.Id;
        var classroomId = session.ClassroomId;

        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var student = Client(factory, ids.Student, "Student");
        using var instructor = Client(factory, ids.Instructor, "Instructor");
        Assert.Equal(HttpStatusCode.NoContent, (await student.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/leave", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await student.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/leave", new { })).StatusCode);

        scope.Platform.ChangeTracker.Clear();
        participant = await scope.Platform.Participants.SingleAsync(x => x.Id == originalParticipantId);
        Assert.Equal(ParticipationStatuses.Left, participant.Status);
        Assert.Null(participant.TeamId);
        Assert.False(participant.IsReady);
        Assert.NotNull(participant.LeftAt);
        Assert.Equal(0, await scope.Platform.RoleAssignments.CountAsync(x => x.SessionId == ids.Session && x.UserId == ids.Student && x.RevokedAt == null));
        Assert.Single(await scope.Platform.Outbox.Where(x => x.Type == "SessionParticipantLeft" && x.AggregateId == ids.Session).ToListAsync());

        var ownSessions = await student.GetFromJsonAsync<JsonElement>("/api/v1/me/sessions");
        Assert.Equal("Left", ownSessions.EnumerateArray().Single().GetProperty("participationStatus").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/v1/sessions/{ids.Session}/state?view=student")).StatusCode);
        var action = await student.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/actions", new
        {
            teamId = ids.Team, roleAssignmentId = ids.Assignment, actionCode = "PRODUCE", payload = new { }
        });
        Assert.Equal(HttpStatusCode.NotFound, action.StatusCode);

        var rejoin = await student.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/join", new { });
        Assert.Equal(HttpStatusCode.OK, rejoin.StatusCode);

        scope.Platform.ChangeTracker.Clear();
        var episodes = await scope.Platform.Participants.Where(x => x.SessionId == ids.Session && x.UserId == ids.Student)
            .OrderBy(x => x.JoinedAt).ToListAsync();
        var reactivated = episodes.Single(x => x.Status == ParticipationStatuses.Active);
        Assert.NotEqual(originalParticipantId, reactivated.Id);
        Assert.Equal(ParticipationStatuses.Left, episodes.Single(x => x.Id == originalParticipantId).Status);
        Assert.Null(reactivated.TeamId);
        Assert.False(reactivated.IsReady);
        Assert.Equal(2, episodes.Count);
        Assert.Equal(1, await scope.Platform.Participants.CountAsync(x => x.SessionId == ids.Session && x.UserId == ids.Student && x.Status == ParticipationStatuses.Active));
        Assert.Equal(1, (await student.GetFromJsonAsync<JsonElement>("/api/v1/me/sessions")).GetArrayLength());
        Assert.Equal(0, await scope.Platform.RoleAssignments.CountAsync(x => x.SessionId == ids.Session && x.UserId == ids.Student && x.RevokedAt == null));
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync($"/api/v1/sessions/{ids.Session}/state?view=student")).StatusCode);
        Assert.Equal(1, await scope.Platform.Enrollments.CountAsync(x => x.ClassroomId == classroomId && x.UserId == ids.Student));
    }

    [Fact]
    public async Task Instructor_removal_is_scoped_and_removed_student_cannot_self_rejoin()
    {
        await using var scope = await database.CreateScope();
        var ids = await scope.BuildStartedSession();
        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Draft";
        session.IsOpen = true;
        await scope.Platform.SaveChangesAsync();
        var participantId = await scope.Platform.Participants.Where(x => x.SessionId == ids.Session && x.UserId == ids.Student).Select(x => x.Id).SingleAsync();

        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var instructor = Client(factory, ids.Instructor, "Instructor");
        using var otherInstructor = Client(factory, ids.OtherInstructor, "Instructor");
        using var student = Client(factory, ids.Student, "Student");
        var route = $"/api/v1/sessions/{ids.Session}/participants/{participantId}/remove";
        Assert.Equal(HttpStatusCode.NotFound, (await otherInstructor.PostAsJsonAsync(route, new { reason = "wrong session" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsJsonAsync(route, new { reason = "wrong session" })).StatusCode);

        var removed = await instructor.PostAsJsonAsync(route, new { reason = "Student joined the wrong session" });
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        scope.Platform.ChangeTracker.Clear();
        var participant = await scope.Platform.Participants.SingleAsync(x => x.Id == participantId);
        Assert.Equal(ParticipationStatuses.Removed, participant.Status);
        Assert.Equal(ids.Instructor, participant.RemovedByUserId);
        Assert.Equal("Student joined the wrong session", participant.RemovalReason);
        Assert.NotNull(participant.RemovedAt);
        Assert.Null(participant.TeamId);
        Assert.False(participant.IsReady);
        Assert.Equal(0, await scope.Platform.RoleAssignments.CountAsync(x => x.SessionId == ids.Session && x.UserId == ids.Student && x.RevokedAt == null));
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/v1/sessions/{ids.Session}/state?view=student")).StatusCode);

        var rejoin = await student.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/join", new { });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejoin.StatusCode);
        Assert.Equal(ParticipationStatuses.Removed, (await scope.Platform.Participants.AsNoTracking().SingleAsync(x => x.Id == participantId)).Status);
        Assert.Equal(0, await scope.Platform.Participants.CountAsync(x => x.SessionId == ids.Session && x.UserId == ids.Student && x.Status == ParticipationStatuses.Active));
    }

    [Fact]
    public async Task Leave_and_remove_are_blocked_after_session_starts()
    {
        await using var scope = await database.CreateScope();
        var ids = await scope.BuildStartedSession();
        var participantId = await scope.Platform.Participants.Where(x => x.SessionId == ids.Session && x.UserId == ids.Student).Select(x => x.Id).SingleAsync();
        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var instructor = Client(factory, ids.Instructor, "Instructor");
        using var student = Client(factory, ids.Student, "Student");
        Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/leave", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await instructor.PostAsJsonAsync(
            $"/api/v1/sessions/{ids.Session}/participants/{participantId}/remove", new { reason = "not mid-game" })).StatusCode);
        Assert.Equal(ParticipationStatuses.Active, (await scope.Platform.Participants.AsNoTracking().SingleAsync(x => x.Id == participantId)).Status);
    }
}
