using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;

namespace Tests.Integration;

public sealed class SessionSetupConsistencyTests(ClassroomDatabase database) : IClassFixture<ClassroomDatabase>
{
    private static HttpClient Client(DiscoveryApiFactory factory, Guid id, string role)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", id.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return client;
    }

    [Fact]
    public async Task Approved_participants_with_no_team_or_role_are_in_setup_and_team_mutations_round_trip()
    {
        await using var scope = await database.CreateScope();
        var ids = await scope.BuildStartedSession();
        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var instructor = Client(factory, ids.Instructor, "Instructor");
        var classroomId = await scope.Platform.Sessions.Where(x => x.Id == ids.Session).Select(x => x.ClassroomId).SingleAsync();
        var students = new[] { NewUser("setup-a"), NewUser("setup-b") };

        await using (var identity = new IdentityDataContext(new DbContextOptionsBuilder<IdentityDataContext>()
            .UseNpgsql(database.ConnectionString).Options))
        {
            identity.Users.AddRange(students.Select(x => new ApplicationUser
            {
                Id = x.Id, UserName = x.Name, NormalizedUserName = x.Name.ToUpperInvariant(),
                Email = x.Name, NormalizedEmail = x.Name.ToUpperInvariant(), IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow, SecurityStamp = Guid.NewGuid().ToString()
            }));
            await identity.SaveChangesAsync();
        }
        foreach (var student in students)
        {
            await scope.Platform.Enrollments.AddAsync(new EnrollmentRow
            { Id = Guid.NewGuid(), ClassroomId = classroomId, UserId = student.Id, EnrolledAt = DateTimeOffset.UtcNow });
        }
        await scope.Platform.SaveChangesAsync();

        var codeResponse = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/join-code");
        var code = codeResponse.GetProperty("joinCode").GetString();
        Assert.False(string.IsNullOrWhiteSpace(code));
        foreach (var student in students)
        {
            using var studentClient = Client(factory, student.Id, "Student");
            var request = await studentClient.PostAsJsonAsync("/api/v1/session-join-requests", new { code });
            Assert.Equal(HttpStatusCode.Accepted, request.StatusCode);
            var requestId = (await request.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("requestId").GetGuid();
            Assert.Equal(HttpStatusCode.OK, (await instructor.PostAsJsonAsync(
                $"/api/v1/sessions/{ids.Session}/join-requests/{requestId}/approve", new { })).StatusCode);
        }

        // Admission creates only the SessionParticipant; setup must not require a team or role join.
        scope.Platform.ChangeTracker.Clear();
        var admittedParticipants = await scope.Platform.Participants.AsNoTracking().Where(x => x.SessionId == ids.Session && students.Select(s => s.Id).Contains(x.UserId)).ToListAsync();
        Assert.Equal(2, admittedParticipants.Count);
        Assert.All(admittedParticipants, participant => Assert.Null(participant.TeamId));
        Assert.Equal(0, await scope.Platform.RoleAssignments.CountAsync(x => x.SessionId == ids.Session && students.Select(s => s.Id).Contains(x.UserId)));

        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Draft";
        await scope.Platform.SaveChangesAsync();

        using var firstCreate = await instructor.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/teams", new { name = "  Blue  " }).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(HttpStatusCode.Created, firstCreate.StatusCode);
        var firstCreateBody = await firstCreate.Content.ReadFromJsonAsync<JsonElement>();
        var teamA = firstCreateBody.GetProperty("id").GetGuid();
        using var retryCreate = await instructor.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/teams", new { name = "Blue" }).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(HttpStatusCode.Created, retryCreate.StatusCode);
        Assert.Equal(teamA, (await retryCreate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        using var secondCreate = await instructor.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/teams", new { name = "Green" });
        Assert.Equal(HttpStatusCode.Created, secondCreate.StatusCode);
        var teamB = (await secondCreate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var concurrentCreates = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            instructor.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/teams", new { name = "Concurrent" })));
        Assert.All(concurrentCreates, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var concurrentIds = await Task.WhenAll(concurrentCreates.Select(async response =>
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid()));
        Assert.Equal(concurrentIds[0], concurrentIds[1]);
        foreach (var response in concurrentCreates) response.Dispose();

        var initial = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/setup");
        Assert.Equal(2, initial.GetProperty("participants").EnumerateArray().Count(x => students.Any(s => s.Id == x.GetProperty("userId").GetGuid() && x.GetProperty("teamId").ValueKind == JsonValueKind.Null)));
        Assert.Contains(initial.GetProperty("participants").EnumerateArray(), x => x.GetProperty("userId").GetGuid() == students[0].Id && x.GetProperty("displayName").GetString() == students[0].Name);
        Assert.All(initial.GetProperty("participants").EnumerateArray().Where(x => students.Any(s => s.Id == x.GetProperty("userId").GetGuid())),
            x => Assert.Equal(JsonValueKind.Null, x.GetProperty("activeRoleAssignment").ValueKind));
        Assert.NotEmpty(initial.GetProperty("availableRoles").EnumerateArray());

        Assert.Equal(HttpStatusCode.NoContent, (await instructor.PostAsJsonAsync(
            $"/api/v1/sessions/{ids.Session}/teams/{teamA}/members", new { userId = students[0].Id })).StatusCode);
        var assigned = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/setup");
        Assert.Equal(teamA, assigned.GetProperty("participants").EnumerateArray().Single(x => x.GetProperty("userId").GetGuid() == students[0].Id).GetProperty("teamId").GetGuid());

        var version = assigned.GetProperty("session").GetProperty("version").GetInt64();
        var concurrentMoves = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => instructor.PostAsJsonAsync(
            $"/api/v1/sessions/{ids.Session}/participants/{students[0].Id}/move", new { targetTeamId = teamB, expectedVersion = version })));
        Assert.All(concurrentMoves, response => Assert.True(response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Conflict,
            $"Unexpected concurrent move response {(int)response.StatusCode}: {response.Content.ReadAsStringAsync().GetAwaiter().GetResult()}"));
        foreach (var response in concurrentMoves) response.Dispose();
        var moved = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/setup");
        Assert.Equal(teamB, moved.GetProperty("participants").EnumerateArray().Single(x => x.GetProperty("userId").GetGuid() == students[0].Id).GetProperty("teamId").GetGuid());

        using var assignRole = await instructor.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/role-assignments",
            new { teamId = teamB, userId = students[0].Id, roleCode = "PRODUCER" });
        Assert.Equal(HttpStatusCode.Created, assignRole.StatusCode);
        var roleId = (await assignRole.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var roleState = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/setup");
        Assert.Equal("PRODUCER", roleState.GetProperty("participants").EnumerateArray().Single(x => x.GetProperty("userId").GetGuid() == students[0].Id).GetProperty("activeRoleAssignment").GetProperty("roleCode").GetString());

        version = roleState.GetProperty("session").GetProperty("version").GetInt64();
        Assert.Equal(HttpStatusCode.NoContent, (await instructor.PostAsJsonAsync(
            $"/api/v1/sessions/{ids.Session}/role-assignments/{roleId}/unassign", new { expectedVersion = version })).StatusCode);
        var unassignedRole = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/setup");
        Assert.Equal(JsonValueKind.Null, unassignedRole.GetProperty("participants").EnumerateArray().Single(x => x.GetProperty("userId").GetGuid() == students[0].Id).GetProperty("activeRoleAssignment").ValueKind);

        using var reassignRole = await instructor.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/role-assignments",
            new { teamId = teamB, userId = students[0].Id, roleCode = "PRODUCER" });
        Assert.Equal(HttpStatusCode.Created, reassignRole.StatusCode);
        var final = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/setup");
        version = final.GetProperty("session").GetProperty("version").GetInt64();
        Assert.Equal(HttpStatusCode.NoContent, (await instructor.PostAsJsonAsync(
            $"/api/v1/sessions/{ids.Session}/teams/{teamB}/members/{students[0].Id}/remove", new { expectedVersion = version })).StatusCode);
        var recovered = await instructor.GetFromJsonAsync<JsonElement>($"/api/v1/sessions/{ids.Session}/setup");
        Assert.Equal(JsonValueKind.Null, recovered.GetProperty("participants").EnumerateArray().Single(x => x.GetProperty("userId").GetGuid() == students[0].Id).GetProperty("teamId").ValueKind);
        Assert.Equal(2, recovered.GetProperty("readiness").GetProperty("blockers").EnumerateArray().Count(x => x.GetProperty("code").GetString() == "session.participant.unassigned"));
        Assert.All(new[] { "participants", "teams", "availableRoles", "roleAssignments" }, property => Assert.Equal(JsonValueKind.Array, recovered.GetProperty(property).ValueKind));
        Assert.Equal(JsonValueKind.Array, recovered.GetProperty("readiness").GetProperty("blockers").ValueKind);
    }

    [Fact]
    public async Task Team_assignment_cannot_create_participant_from_classroom_enrollment_alone()
    {
        await using var scope = await database.CreateScope();
        var ids = await scope.BuildStartedSession();
        using var factory = new DiscoveryApiFactory(database.ConnectionString);
        using var instructor = Client(factory, ids.Instructor, "Instructor");
        var session = await scope.Platform.Sessions.SingleAsync(x => x.Id == ids.Session);
        session.Status = "Draft";
        await scope.Platform.SaveChangesAsync();
        var notAdmitted = Guid.NewGuid();
        scope.Platform.Enrollments.Add(new EnrollmentRow { Id = Guid.NewGuid(), ClassroomId = session.ClassroomId, UserId = notAdmitted, EnrolledAt = DateTimeOffset.UtcNow });
        await scope.Platform.SaveChangesAsync();
        var response = await instructor.PostAsJsonAsync($"/api/v1/sessions/{ids.Session}/teams/{ids.Team}/members", new { userId = notAdmitted });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.False(await scope.Platform.Participants.AnyAsync(x => x.SessionId == ids.Session && x.UserId == notAdmitted));
    }

    private static (Guid Id, string Name) NewUser(string prefix)
    {
        var name = $"{prefix}-{Guid.NewGuid():N}@test.local";
        return (Guid.NewGuid(), name);
    }
}
