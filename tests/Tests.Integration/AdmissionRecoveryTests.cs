using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Infrastructure.Persistence;

namespace Tests.Integration;

public sealed class AdmissionRecoveryTests(ClassroomDatabase database) : IClassFixture<ClassroomDatabase>
{
    private static HttpClient Client(DiscoveryApiFactory factory, Guid actor, string role)
    { var http=factory.CreateClient();http.DefaultRequestHeaders.Add("X-Test-User",actor.ToString());http.DefaultRequestHeaders.Add("X-Test-Role",role);return http; }
    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Owned_legacy_classroom_missing_code_is_distinguished_without_mutating_on_get()
    {
        await using var scope=await database.CreateScope();var ids=await scope.BuildStartedSession();
        var classroom=await scope.Platform.Sessions.Where(x=>x.Id==ids.Session).Select(x=>x.ClassroomId).SingleAsync();
        scope.Platform.ClassroomJoinCodes.RemoveRange(await scope.Platform.ClassroomJoinCodes.Where(x=>x.ClassroomId==classroom).ToListAsync());await scope.Platform.SaveChangesAsync();
        using var factory=new DiscoveryApiFactory(database.ConnectionString);using var owner=Client(factory,ids.Instructor,"Instructor");using var other=Client(factory,Guid.NewGuid(),"Instructor");
        Assert.Equal(HttpStatusCode.OK,(await owner.GetAsync($"/api/v1/classrooms/{classroom}")).StatusCode);
        var missing=await owner.GetAsync($"/api/v1/classrooms/{classroom}/join-code");Assert.Equal(HttpStatusCode.NotFound,missing.StatusCode);
        var problem=await Json(missing);Assert.Equal("classroom.join_code_missing",problem.GetProperty("title").GetString());Assert.True(problem.TryGetProperty("traceId",out _));
        Assert.Equal(0,await scope.Platform.ClassroomJoinCodes.CountAsync(x=>x.ClassroomId==classroom));
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync($"/api/v1/classrooms/{classroom}/join-code")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.PostAsJsonAsync($"/api/v1/classrooms/{classroom}/join-code/rotate",new{})).StatusCode);
        var created=await owner.PostAsJsonAsync($"/api/v1/classrooms/{classroom}/join-code/rotate",new{});Assert.Equal(HttpStatusCode.OK,created.StatusCode);
        var code=(await Json(created)).GetProperty("joinCode").GetString();
        Assert.Equal(code,(await Json(await owner.GetAsync($"/api/v1/classrooms/{classroom}/join-code"))).GetProperty("joinCode").GetString());
        Assert.Equal(1,await scope.Platform.ClassroomJoinCodes.CountAsync(x=>x.ClassroomId==classroom&&x.IsActive));
    }

    [Fact]
    public async Task Classroom_creation_persists_code_and_rotated_code_rejects_the_previous_value()
    {
        await using var scope=await database.CreateScope();var ids=await scope.BuildStartedSession();
        var course=await scope.Platform.Sessions.Join(scope.Platform.Classrooms,x=>x.ClassroomId,x=>x.Id,(s,c)=>new{s,c}).Where(x=>x.s.Id==ids.Session).Select(x=>x.c.CourseId).SingleAsync();
        using var f=new DiscoveryApiFactory(database.ConnectionString);using var owner=Client(f,ids.Instructor,"Instructor");using var student=Client(f,Guid.NewGuid(),"Student");
        var create=await owner.PostAsJsonAsync($"/api/v1/courses/{course}/classrooms",new{name="Fresh admission classroom"});Assert.Equal(HttpStatusCode.Created,create.StatusCode);var classroom=(await Json(create)).GetProperty("id").GetGuid();
        var code=(await Json(await owner.GetAsync($"/api/v1/classrooms/{classroom}/join-code"))).GetProperty("joinCode").GetString()!;
        Assert.Equal(1,await scope.Platform.ClassroomJoinCodes.CountAsync(x=>x.ClassroomId==classroom&&x.IsActive));
        await owner.PostAsJsonAsync($"/api/v1/classrooms/{classroom}/join-code/rotate",new{});
        var invalid=await student.PostAsJsonAsync("/api/v1/classroom-join-requests",new{code});Assert.Equal(HttpStatusCode.UnprocessableEntity,invalid.StatusCode);Assert.Equal("classroom.join_code_invalid",(await Json(invalid)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Classroom_then_session_admission_is_scoped_idempotent_and_creates_no_team_role_or_readiness()
    {
        await using var scope=await database.CreateScope();var ids=await scope.BuildStartedSession();var classroom=await scope.Platform.Sessions.Where(x=>x.Id==ids.Session).Select(x=>x.ClassroomId).SingleAsync();
        using var f=new DiscoveryApiFactory(database.ConnectionString);using var owner=Client(f,ids.Instructor,"Instructor");var actor=Guid.NewGuid();using var student=Client(f,actor,"Student");
        var sessionCode=(await Json(await owner.GetAsync($"/api/v1/sessions/{ids.Session}/join-code"))).GetProperty("joinCode").GetString()!;
        var rejected=await student.PostAsJsonAsync("/api/v1/session-join-requests",new{code=sessionCode});Assert.Equal(HttpStatusCode.UnprocessableEntity,rejected.StatusCode);Assert.Equal("session.classroom_membership_required",(await Json(rejected)).GetProperty("title").GetString());
        var unrelated=new ClassroomRow{Id=Guid.NewGuid(),CourseId=await scope.Platform.Classrooms.Where(x=>x.Id==classroom).Select(x=>x.CourseId).SingleAsync(),Name="Other classroom"};scope.Platform.Classrooms.Add(unrelated);scope.Platform.Enrollments.Add(new EnrollmentRow{Id=Guid.NewGuid(),ClassroomId=unrelated.Id,UserId=actor,EnrolledAt=DateTimeOffset.UtcNow});await scope.Platform.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.UnprocessableEntity,(await student.PostAsJsonAsync("/api/v1/session-join-requests",new{code=sessionCode})).StatusCode);
        var code=(await Json(await owner.GetAsync($"/api/v1/classrooms/{classroom}/join-code"))).GetProperty("joinCode").GetString()!;
        var pending=await student.PostAsJsonAsync("/api/v1/classroom-join-requests",new{code=" "+code.ToLowerInvariant()+" "});Assert.Equal(HttpStatusCode.Accepted,pending.StatusCode);var request=(await Json(pending)).GetProperty("requestId").GetGuid();
        var repeat=await student.PostAsJsonAsync("/api/v1/classroom-join-requests",new{code});Assert.Equal(HttpStatusCode.OK,repeat.StatusCode);Assert.Equal(request,(await Json(repeat)).GetProperty("requestId").GetGuid());
        var approve=$"/api/v1/classrooms/{classroom}/join-requests/{request}/approve";Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(approve,new{})).StatusCode);Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(approve,new{})).StatusCode);
        Assert.Equal("Approved",(await Json(await student.PostAsJsonAsync("/api/v1/classroom-join-requests",new{code}))).GetProperty("status").GetString());
        var sessionPending=await student.PostAsJsonAsync("/api/v1/session-join-requests",new{code=sessionCode});Assert.Equal(HttpStatusCode.Accepted,sessionPending.StatusCode);var sid=(await Json(sessionPending)).GetProperty("requestId").GetGuid();
        Assert.Equal(sid,(await Json(await student.PostAsJsonAsync("/api/v1/session-join-requests",new{code=sessionCode}))).GetProperty("requestId").GetGuid());
        var sApprove=$"/api/v1/sessions/{ids.Session}/join-requests/{sid}/approve";Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(sApprove,new{})).StatusCode);Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(sApprove,new{})).StatusCode);
        Assert.Equal("Approved",(await Json(await student.PostAsJsonAsync("/api/v1/session-join-requests",new{code=sessionCode}))).GetProperty("status").GetString());
        Assert.Single((await Json(await student.GetAsync("/api/v1/me/sessions"))).EnumerateArray());
        var participant=await scope.Platform.Participants.AsNoTracking().SingleAsync(x=>x.SessionId==ids.Session&&x.UserId==actor);Assert.Null(participant.TeamId);Assert.False(participant.IsReady);
        Assert.Equal(0,await scope.Platform.RoleAssignments.CountAsync(x=>x.SessionId==ids.Session&&x.UserId==actor));Assert.Equal(1,await scope.Platform.Enrollments.CountAsync(x=>x.ClassroomId==classroom&&x.UserId==actor));
    }
}
