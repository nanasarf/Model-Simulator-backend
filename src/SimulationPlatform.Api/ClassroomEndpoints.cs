using System.Security.Claims;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Application.Abstractions;
using SimulationPlatform.Identity.Authorization;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Runtime;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Security.Cryptography;
using Npgsql;

namespace SimulationPlatform.Api;

public static class ClassroomEndpoints
{
    public static IEndpointRouteBuilder MapClassroomWorkflow(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1");
        api.MapGet("/classrooms", async (ClaimsPrincipal user, PlatformDbContext db, int? page, int? pageSize, CancellationToken ct) =>
        {
            var owner = UserId(user); var p = Math.Max(1, page ?? 1); var size = Math.Clamp(pageSize ?? 25, 1, 100);
            var query = db.Classrooms.AsNoTracking().Join(db.Courses, r => r.CourseId, c => c.Id, (r,c) => new { r,c }).Where(x => x.c.OwnerUserId == owner).OrderBy(x => x.r.Id);
            var total = await query.CountAsync(ct);
            var items = await query.Skip((p-1)*size).Take(size).Select(x => new { classroomId=x.r.Id, name=x.r.Name, courseId=x.c.Id, courseCode=x.c.Code, courseName=x.c.Name }).ToListAsync(ct);
            return Results.Ok(new { items, page=p, pageSize=size, totalCount=total });
        }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapGet("/classrooms/{classroomId:guid}", async (Guid classroomId, ClaimsPrincipal user, PlatformDbContext db, CancellationToken ct) =>
        {
            var owner = UserId(user); var item = await db.Classrooms.AsNoTracking().Join(db.Courses, r=>r.CourseId,c=>c.Id,(r,c)=>new {r,c}).Where(x=>x.r.Id==classroomId && x.c.OwnerUserId==owner).Select(x=>new { classroomId=x.r.Id, name=x.r.Name, courseId=x.c.Id, courseCode=x.c.Code, courseName=x.c.Name }).SingleOrDefaultAsync(ct);
            if (item is null) return Results.NotFound();
            var memberCount = await db.Enrollments.AsNoTracking().CountAsync(x => x.ClassroomId == classroomId, ct);
            var sessionStatuses = await db.Sessions.AsNoTracking().Where(x => x.ClassroomId == classroomId).Select(x => x.Status).ToListAsync(ct);
            var summary = new
            {
                members = memberCount,
                sessions = sessionStatuses.Count,
                completed = sessionStatuses.Count(s => s == "Completed"),
                draftOrOpen = sessionStatuses.Count(s => s == "Draft"),
                active = sessionStatuses.Count(s => s is "Running" or "Paused"),
            };
            return Results.Ok(new { item.classroomId, item.name, item.courseId, item.courseCode, item.courseName, summary });
        }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/classrooms/{classroomId:guid}/join-code/rotate", async (Guid classroomId, ClaimsPrincipal user, PlatformDbContext db, IClock clock, HttpContext http, CancellationToken ct) =>
        { await using var fence = await ClassroomCommandLease.AcquireAsync(db, classroomId, false, ct); var owner=UserId(user); var allowed=await db.Classrooms.Join(db.Courses,r=>r.CourseId,c=>c.Id,(r,c)=>new{r,c}).AnyAsync(x=>x.r.Id==classroomId&&x.c.OwnerUserId==owner,ct); if(!allowed)return Results.NotFound(); var active=await db.ClassroomJoinCodes.Where(x=>x.ClassroomId==classroomId&&x.IsActive).ToListAsync(ct); foreach(var old in active){old.IsActive=false;old.RevokedAt=clock.UtcNow;} ClassroomJoinCodeRow row; do { var code=GenerateJoinCode(); row=new ClassroomJoinCodeRow{Id=Guid.NewGuid(),ClassroomId=classroomId,NormalizedCode=code,IsActive=true,CreatedAt=clock.UtcNow,CreatedBy=owner}; } while(await db.ClassroomJoinCodes.AnyAsync(x=>x.NormalizedCode==row.NormalizedCode&&x.IsActive,ct)); db.ClassroomJoinCodes.Add(row); db.AuditRecords.Add(AuditFactory.Create(owner,"ClassroomJoinCodeRotated","Classroom",classroomId.ToString(),http.TraceIdentifier,clock.UtcNow)); await db.SaveChangesAsync(ct); return Results.Ok(new{classroomId,joinCode=row.NormalizedCode,active=true}); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapGet("/classrooms/{classroomId:guid}/roster", async (Guid classroomId, ClaimsPrincipal user, PlatformDbContext db, IdentityDataContext identity, CancellationToken ct) =>
        {
            var owner = UserId(user); var allowed = await db.Classrooms.Join(db.Courses,r=>r.CourseId,c=>c.Id,(r,c)=>new {r,c}).AnyAsync(x=>x.r.Id==classroomId && x.c.OwnerUserId==owner,ct); if(!allowed) return Results.NotFound();
            var enrollments = await db.Enrollments.AsNoTracking().Where(x => x.ClassroomId == classroomId).OrderBy(x => x.UserId).ToListAsync(ct);
            var ids = enrollments.Select(x => x.UserId).ToArray();
            var users = await identity.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
            var rows = enrollments.Select(e => new { participantUserId = e.UserId, email = users.TryGetValue(e.UserId, out var u) ? u.Email : null, userName = users.TryGetValue(e.UserId, out u) ? u.UserName : null, enrolledAt = e.EnrolledAt });
            return Results.Ok(rows);
        }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapGet("/classrooms/{classroomId:guid}/join-code", async (Guid classroomId, ClaimsPrincipal user, PlatformDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var owner = UserId(user);
            var owned = await db.Classrooms.Join(db.Courses, r => r.CourseId, c => c.Id, (r,c) => new { r,c })
                .AnyAsync(x => x.r.Id == classroomId && x.c.OwnerUserId == owner, ct);
            if (!owned) return Results.NotFound();
            var code = await db.ClassroomJoinCodes.AsNoTracking()
                .Where(x => x.ClassroomId == classroomId && x.IsActive).Select(x => x.NormalizedCode).SingleOrDefaultAsync(ct);
            return code is null
                ? Results.Problem(statusCode: 404, title: "classroom.join_code_missing",
                    detail: "This classroom has no active join code. Generate a class code to accept student requests.",
                    extensions: new Dictionary<string, object?> { ["errorCode"] = "classroom.join_code_missing", ["traceId"] = http.TraceIdentifier })
                : Results.Ok(new { classroomId, joinCode = code, active = true });
        }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/classroom-join-requests", async (JoinClassroomRequest request, ClaimsPrincipal user, PlatformDbContext db, IClock clock, HttpContext http, CancellationToken ct) =>
        { var code=(request.Code??"").Trim().ToUpperInvariant(); var student=UserId(user); var classroom=await db.ClassroomJoinCodes.Where(x=>x.NormalizedCode==code&&x.IsActive).Join(db.Classrooms,x=>x.ClassroomId,c=>c.Id,(x,c)=>c.Id).SingleOrDefaultAsync(ct); if(classroom==Guid.Empty)throw new DomainException("classroom.join_code_invalid","The classroom code is invalid or inactive."); await using var fence = await ClassroomCommandLease.AcquireAsync(db, classroom, false, ct); if(!await db.ClassroomJoinCodes.Join(db.Classrooms,x=>x.ClassroomId,c=>c.Id,(x,c)=>new{x,c}).AnyAsync(x=>x.c.Id==classroom&&x.x.NormalizedCode==code&&x.x.IsActive,ct))throw new DomainException("classroom.join_code_invalid","The classroom code is invalid or inactive."); if(await db.Enrollments.AnyAsync(x=>x.ClassroomId==classroom&&x.UserId==student,ct))return Results.Ok(new{status="Approved",classroomId=classroom}); var existing=await db.ClassroomJoinRequests.Where(x=>x.ClassroomId==classroom&&x.StudentUserId==student&&x.Status=="Pending").SingleOrDefaultAsync(ct); if(existing is not null)return Results.Ok(new{requestId=existing.Id,status=existing.Status,classroomId=classroom}); await using var tx=await db.Database.BeginTransactionAsync(ct); var row=new ClassroomJoinRequestRow{Id=Guid.NewGuid(),ClassroomId=classroom,StudentUserId=student,Status="Pending",RequestedAt=clock.UtcNow,Version=1}; db.ClassroomJoinRequests.Add(row); db.AuditRecords.Add(AuditFactory.Create(student,"ClassroomJoinRequested","Classroom",classroom.ToString(),http.TraceIdentifier,clock.UtcNow)); db.Outbox.Add(new OutboxMessage{Id=Guid.NewGuid(),Type="ClassroomJoinRequested",AggregateId=classroom,PayloadJson=JsonSerializer.Serialize(new{classroomId=classroom,requestId=row.Id}),OccurredAt=clock.UtcNow,NextAttemptAt=clock.UtcNow}); try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.Accepted($"/api/v1/classroom-join-requests/{row.Id}",new{requestId=row.Id,status=row.Status,classroomId=classroom}); } catch(Microsoft.EntityFrameworkCore.DbUpdateException ex) when (IsPendingJoinRequestUniqueViolation(ex)) { await tx.RollbackAsync(ct); var winner=await db.ClassroomJoinRequests.AsNoTracking().SingleAsync(x=>x.ClassroomId==classroom&&x.StudentUserId==student&&x.Status=="Pending",ct); return Results.Ok(new{requestId=winner.Id,status=winner.Status,classroomId=classroom}); } }).RequireAuthorization(PlatformPolicies.Student);
        api.MapGet("/classroom-join-requests/mine", async (ClaimsPrincipal user, PlatformDbContext db, CancellationToken ct) => { var student=UserId(user); var items=await db.ClassroomJoinRequests.AsNoTracking().Where(x=>x.StudentUserId==student).Join(db.Classrooms,x=>x.ClassroomId,c=>c.Id,(x,c)=>new { requestId=x.Id, classroomId=x.ClassroomId, classroomName=c.Name, status=x.Status, requestedAt=x.RequestedAt, resolvedAt=x.ReviewedAt }).OrderByDescending(x=>x.requestedAt).ThenByDescending(x=>x.requestId).ToListAsync(ct); return Results.Ok(items); }).RequireAuthorization(PlatformPolicies.Student);
        api.MapGet("/me/classrooms", async (ClaimsPrincipal user, PlatformDbContext db, CancellationToken ct) => { var student=UserId(user); var items=await db.Enrollments.AsNoTracking().Where(x=>x.UserId==student).Join(db.Classrooms,x=>x.ClassroomId,c=>c.Id,(x,c)=>new { classroomId=c.Id, name=c.Name, enrolledAt=x.EnrolledAt }).OrderBy(x=>x.name).ThenBy(x=>x.classroomId).ToListAsync(ct); return Results.Ok(items); }).RequireAuthorization(PlatformPolicies.Student);
        api.MapGet("/classroom-join-requests/{requestId:guid}", async (Guid requestId, ClaimsPrincipal user, PlatformDbContext db, CancellationToken ct) => { var student=UserId(user); var item=await db.ClassroomJoinRequests.AsNoTracking().Where(x=>x.Id==requestId&&x.StudentUserId==student).SingleOrDefaultAsync(ct); return item is null?Results.NotFound():Results.Ok(item); }).RequireAuthorization(PlatformPolicies.Student);
        api.MapGet("/classrooms/{classroomId:guid}/join-requests", async (Guid classroomId, ClaimsPrincipal user, PlatformDbContext db, CancellationToken ct) => { var owner=UserId(user); var ok=await db.Classrooms.Join(db.Courses,r=>r.CourseId,c=>c.Id,(r,c)=>new{r,c}).AnyAsync(x=>x.r.Id==classroomId&&x.c.OwnerUserId==owner,ct); if(!ok)return Results.NotFound(); return Results.Ok(await db.ClassroomJoinRequests.AsNoTracking().Where(x=>x.ClassroomId==classroomId&&x.Status=="Pending").OrderBy(x=>x.RequestedAt).ToListAsync(ct)); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/classrooms/{classroomId:guid}/join-requests/{requestId:guid}/approve", async (Guid classroomId, Guid requestId, ClaimsPrincipal user, PlatformDbContext db, IClock clock, HttpContext http, CancellationToken ct) => { await using var fence = await ClassroomCommandLease.AcquireAsync(db, classroomId, false, ct); var owner=UserId(user); var owns=await db.Classrooms.Join(db.Courses,r=>r.CourseId,c=>c.Id,(r,c)=>new{r,c}).AnyAsync(x=>x.r.Id==classroomId&&x.c.OwnerUserId==owner,ct); if(!owns)return Results.NotFound(); await using var tx=await db.Database.BeginTransactionAsync(ct); var req=await db.ClassroomJoinRequests.SingleOrDefaultAsync(x=>x.Id==requestId&&x.ClassroomId==classroomId,ct)??throw new DomainException("classroom.join_request_not_found","Join request was not found."); if(req.Status!="Pending")return Results.Ok(new{requestId=req.Id,status=req.Status}); req.Status="Approved";req.Version++;req.ReviewedBy=owner;req.ReviewedAt=clock.UtcNow; if(!await db.Enrollments.AnyAsync(x=>x.ClassroomId==classroomId&&x.UserId==req.StudentUserId,ct))db.Enrollments.Add(new EnrollmentRow{Id=Guid.NewGuid(),ClassroomId=classroomId,UserId=req.StudentUserId,EnrolledAt=clock.UtcNow}); db.AuditRecords.Add(AuditFactory.Create(owner,"ClassroomJoinApproved","ClassroomJoinRequest",req.Id.ToString(),http.TraceIdentifier,clock.UtcNow)); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Results.Ok(new{requestId=req.Id,status=req.Status}); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/classrooms/{classroomId:guid}/join-requests/{requestId:guid}/reject", async (Guid classroomId, Guid requestId, ClaimsPrincipal user, PlatformDbContext db, IClock clock, HttpContext http, CancellationToken ct) => { await using var fence = await ClassroomCommandLease.AcquireAsync(db, classroomId, false, ct); var owner=UserId(user); var req=await db.ClassroomJoinRequests.Join(db.Classrooms,r=>r.ClassroomId,c=>c.Id,(r,c)=>new{r,c}).Join(db.Courses,x=>x.c.CourseId,c=>c.Id,(x,c)=>new{x.r,c}).SingleOrDefaultAsync(x=>x.r.Id==requestId&&x.r.ClassroomId==classroomId&&x.c.OwnerUserId==owner,ct); if(req is null)return Results.NotFound(); if(req.r.Status=="Pending"){req.r.Status="Rejected";req.r.Version++;req.r.ReviewedBy=owner;req.r.ReviewedAt=clock.UtcNow;db.AuditRecords.Add(AuditFactory.Create(owner,"ClassroomJoinRejected","ClassroomJoinRequest",requestId.ToString(),http.TraceIdentifier,clock.UtcNow));await db.SaveChangesAsync(ct);} return Results.Ok(new{requestId,status=req.r.Status}); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapGet("/sessions", async (ClaimsPrincipal user, PlatformDbContext db, int? page, int? pageSize, Guid? classroomId, string? status, string? modelIdentifier, CancellationToken ct) =>
        {
            var owner=UserId(user); var p=Math.Max(1,page??1); var size=Math.Clamp(pageSize??25,1,100);
            var q=db.Sessions.AsNoTracking().Join(db.Classrooms,s=>s.ClassroomId,r=>r.Id,(s,r)=>new{s,r}).Join(db.Courses,x=>x.r.CourseId,c=>c.Id,(x,c)=>new{x.s,x.r,c}).Join(db.ScenarioVersions,x=>x.s.ScenarioVersionId,v=>v.Id,(x,v)=>new{x.s,x.r,x.c,v}).Where(x=>x.c.OwnerUserId==owner);
            if(classroomId.HasValue) q=q.Where(x=>x.s.ClassroomId==classroomId); if(!string.IsNullOrWhiteSpace(status)) q=q.Where(x=>x.s.Status==status); if(!string.IsNullOrWhiteSpace(modelIdentifier)) q=q.Where(x=>x.s.ModelIdentifier==modelIdentifier);
            var total=await q.CountAsync(ct); var items=await q.OrderBy(x=>x.s.Id).Skip((p-1)*size).Take(size).Select(x=>new{sessionId=x.s.Id,classroomId=x.s.ClassroomId,classroomName=x.r.Name,scenarioId=x.v.SimulationDefinitionId,scenarioTitle=x.v.Name,publishedScenarioVersion=x.v.Version,modelIdentifier=x.s.ModelIdentifier,modelVersion=x.s.ModelVersion,status=x.s.Status,currentRound=x.s.RoundNumber,currentPhase=x.s.Phase,createdAt=x.s.CreatedAt,startedAt=x.s.StartedAt,completedAt=x.s.CompletedAt,isOpen=x.s.IsOpen}).ToListAsync(ct); return Results.Ok(new{items,page=p,pageSize=size,totalCount=total});
        }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapGet("/me/sessions", async (ClaimsPrincipal user, PlatformDbContext db, CancellationToken ct) =>
        { var id=UserId(user); var episodes=await db.Participants.AsNoTracking().Where(p=>p.UserId==id).Join(db.Sessions,p=>p.SessionId,s=>s.Id,(p,s)=>new{p,s}).Join(db.Classrooms,x=>x.s.ClassroomId,r=>r.Id,(x,r)=>new{x.p,x.s,r}).Join(db.ScenarioVersions,x=>x.s.ScenarioVersionId,v=>v.Id,(x,v)=>new{x.p,x.s,x.r,v}).Select(x=>new{sessionId=x.s.Id,classroomId=x.s.ClassroomId,classroomName=x.r.Name,scenarioTitle=x.v.Name,modelIdentifier=x.s.ModelIdentifier,modelVersion=x.s.ModelVersion,status=x.s.Status,currentRound=x.s.RoundNumber,currentPhase=x.s.Phase,participationStatus=x.p.Status,teamId=x.p.Status==ParticipationStatuses.Active?x.p.TeamId:null,isReady=x.p.Status==ParticipationStatuses.Active&&x.p.IsReady,joinedAtUtc=x.p.JoinedAt,leftAtUtc=x.p.LeftAt,removedAtUtc=x.p.RemovedAt}).ToListAsync(ct); var rows=episodes.GroupBy(x=>x.sessionId).Select(g=>g.OrderByDescending(x=>x.participationStatus==ParticipationStatuses.Active).ThenByDescending(x=>x.joinedAtUtc).First()).OrderBy(x=>x.sessionId).ToArray(); return Results.Ok(rows); }).RequireAuthorization(PlatformPolicies.Student);
        api.MapGet("/sessions/{sessionId:guid}/setup", async (Guid sessionId, ClaimsPrincipal user, PlatformDbContext db, IdentityDataContext identity, CancellationToken ct) =>
        {
            var owner = UserId(user);
            var baseRow = await db.Sessions.AsNoTracking()
                .Join(db.Classrooms, s => s.ClassroomId, r => r.Id, (s, r) => new { s, r })
                .Join(db.Courses, x => x.r.CourseId, c => c.Id, (x, c) => new { x.s, x.r, c })
                .Join(db.ScenarioVersions, x => x.s.ScenarioVersionId, v => v.Id, (x, v) => new { x.s, x.r, x.c, v })
                .Where(x => x.s.Id == sessionId && x.c.OwnerUserId == owner).SingleOrDefaultAsync(ct);
            if (baseRow is null) return Results.NotFound();

            var frozenManifest = await db.SessionManifests.AsNoTracking().SingleOrDefaultAsync(x => x.SessionId == sessionId, ct)
                ?? throw new DomainException("session.manifest_missing", "The session's frozen scenario manifest is unavailable.");
            var manifest = JsonSerializer.Deserialize<ScenarioManifest>(frozenManifest.ManifestJson,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new DomainException("session.manifest_invalid", "The session's frozen scenario manifest is invalid.");
            // Keep this query rooted at SessionParticipants. Optional team/role assignment
            // must never turn an admitted participant into a missing row.
            var participantRows = await db.Participants.AsNoTracking().Where(p => p.SessionId == sessionId && p.Status == ParticipationStatuses.Active)
                .OrderBy(p => p.JoinedAt).ThenBy(p => p.Id).ToListAsync(ct);
            var userIds = participantRows.Select(p => p.UserId).Distinct().ToArray();
            var identities = await identity.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
                .Select(u => new { u.Id, u.UserName, u.Email }).ToDictionaryAsync(u => u.Id, ct);
            var teamRows = await db.Teams.AsNoTracking().Where(t => t.SessionId == sessionId)
                .OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).ToListAsync(ct);
            var validTeamIds = teamRows.Select(t => t.Id).ToHashSet();
            var participantByUser = participantRows.ToDictionary(p => p.UserId);
            var effectiveTeamByUser = participantRows.ToDictionary(p => p.UserId,
                p => p.TeamId is Guid teamId && validTeamIds.Contains(teamId) ? (Guid?)teamId : null);
            var assignmentRows = await db.RoleAssignments.AsNoTracking()
                .Where(r => r.SessionId == sessionId && r.RevokedAt == null)
                .OrderByDescending(r => r.AssignedAt).ThenBy(r => r.Id).ToListAsync(ct);
            var validAssignments = assignmentRows.Where(r => participantByUser.ContainsKey(r.UserId) &&
                effectiveTeamByUser[r.UserId] == r.TeamId && validTeamIds.Contains(r.TeamId)).ToArray();
            var activeByUser = validAssignments.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.First());
            var participants = participantRows.Select(p =>
            {
                identities.TryGetValue(p.UserId, out var account);
                activeByUser.TryGetValue(p.UserId, out var assignment);
                var displayName = account?.UserName ?? account?.Email ?? "Student";
                return new
                {
                    participantId = p.Id, userId = p.UserId, displayName, name = displayName,
                    email = account?.Email, teamId = effectiveTeamByUser[p.UserId], isReady = p.IsReady,
                    activeRoleAssignment = assignment is null ? null : new
                    {
                        assignmentId = assignment.Id, participantId = p.Id, userId = assignment.UserId,
                        teamId = assignment.TeamId, roleCode = assignment.RoleCode,
                        effectiveCapabilities = JsonSerializer.Deserialize<HashSet<string>>(assignment.CapabilitiesJson) ?? []
                    }
                };
            }).ToArray();
            var teams = teamRows.Select(t =>
            {
                var members = participantRows.Where(p => effectiveTeamByUser[p.UserId] == t.Id).ToArray();
                return new
                {
                    teamId = t.Id, name = t.Name, memberCount = members.Length,
                    capacity = (manifest.Roles ?? []).Sum(r => r.MaximumParticipants),
                    members = members.Select(p => p.UserId).ToArray(),
                    memberParticipantIds = members.Select(p => p.Id).ToArray(),
                    roleDistribution = (manifest.Roles ?? []).Select(r => new
                    {
                        code = r.Code, name = r.Name, minimum = r.MinimumParticipants, maximum = r.MaximumParticipants,
                        taken = validAssignments.Count(a => a.TeamId == t.Id && a.RoleCode == r.Code)
                    }).ToArray()
                };
            }).ToArray();
            var roles = (manifest.Roles ?? []).Select(r => new
            {
                code = r.Code, name = r.Name, minimumParticipants = r.MinimumParticipants,
                maximumParticipants = r.MaximumParticipants,
                capabilities = (r.Capabilities ?? []).OrderBy(x => x).ToArray()
            }).ToArray();
            var roleAssignments = validAssignments.Select(r => new
            {
                assignmentId = r.Id, participantId = participantByUser[r.UserId].Id, userId = r.UserId, teamId = r.TeamId,
                roleCode = r.RoleCode,
                effectiveCapabilities = JsonSerializer.Deserialize<HashSet<string>>(r.CapabilitiesJson) ?? []
            }).ToArray();
            var blockers = new List<object>();
            if (teamRows.Count == 0) blockers.Add(new { code = "session.teams.required" });
            foreach (var p in participantRows)
            {
                if (p.TeamId is Guid assignedTeam && !validTeamIds.Contains(assignedTeam))
                    blockers.Add(new { code = "session.participant.team_assignment_invalid", participantId = p.Id });
                if (effectiveTeamByUser[p.UserId] is null) blockers.Add(new { code = "session.participant.unassigned", participantId = p.Id });
                if (!activeByUser.ContainsKey(p.UserId)) blockers.Add(new { code = "session.participant.role_required", participantId = p.Id });
                if (!p.IsReady) blockers.Add(new { code = "session.participant.not_ready", participantId = p.Id });
            }
            foreach (var t in teams)
            {
                if (t.memberCount == 0) blockers.Add(new { code = "session.team.empty", teamId = t.teamId });
                foreach (var r in t.roleDistribution.Where(r => r.taken < r.minimum))
                    blockers.Add(new { code = "session.team.role_minimum_not_met", teamId = t.teamId, roleCode = r.code });
            }
            var ready = teamRows.Count > 0 && participantRows.Count > 0 && blockers.Count == 0;
            return Results.Ok(new
            {
                session = new { id = baseRow.s.Id, status = baseRow.s.Status, currentRound = baseRow.s.RoundNumber, currentPhase = baseRow.s.Phase, version = baseRow.s.Version, isOpen = baseRow.s.IsOpen, isReadOnly = baseRow.s.Status == "Completed" },
                classroom = new { id = baseRow.r.Id, name = baseRow.r.Name },
                scenario = new { id = baseRow.v.SimulationDefinitionId, title = baseRow.v.Name, publishedVersion = baseRow.v.Version },
                model = new { identifier = baseRow.s.ModelIdentifier, version = baseRow.s.ModelVersion },
                teams, participants, availableRoles = roles, roleAssignments,
                readiness = new { isReady = ready, blockers = blockers.ToArray() }
            });
        }).RequireAuthorization(PlatformPolicies.Instructor);

        api.MapGet("/sessions/{sessionId:guid}/participants", async (Guid sessionId, ClaimsPrincipal user, PlatformDbContext db, IdentityDataContext identity, CancellationToken ct) =>
        {
            var instructorId = UserId(user);
            var session = await db.Sessions.AsNoTracking().Join(db.Classrooms, s => s.ClassroomId, c => c.Id, (s, c) => new { s, c.CourseId })
                .Join(db.Courses, x => x.CourseId, c => c.Id, (x, c) => new { x.s, c.OwnerUserId })
                .Where(x => x.s.Id == sessionId && x.OwnerUserId == instructorId).Select(x => x.s).SingleOrDefaultAsync(ct);
            if (session is null) return Results.NotFound();
            var rows = await db.Participants.AsNoTracking().Where(x => x.SessionId == sessionId)
                .OrderByDescending(x => x.Status == ParticipationStatuses.Active).ThenBy(x => x.JoinedAt).ToListAsync(ct);
            var userIds = rows.Select(x => x.UserId).Distinct().ToArray();
            var accounts = await identity.Users.AsNoTracking().Where(x => userIds.Contains(x.Id))
                .Select(x => new { x.Id, x.UserName, x.Email }).ToDictionaryAsync(x => x.Id, ct);
            var teams = await db.Teams.AsNoTracking().Where(x => x.SessionId == sessionId).ToDictionaryAsync(x => x.Id, ct);
            var assignments = await db.RoleAssignments.AsNoTracking()
                .Where(x => x.SessionId == sessionId && x.RevokedAt == null).OrderByDescending(x => x.AssignedAt).ToListAsync(ct);
            var result = rows.Select(p =>
            {
                accounts.TryGetValue(p.UserId, out var account);
                var roles = p.Status == ParticipationStatuses.Active
                    ? assignments.Where(x => x.UserId == p.UserId).Select(x => new { assignmentId = x.Id, x.RoleCode, x.TeamId }).ToArray()
                    : [];
                teams.TryGetValue(p.TeamId ?? Guid.Empty, out var team);
                var displayName = string.IsNullOrWhiteSpace(account?.UserName) ? account?.Email : account.UserName;
                return new
                {
                    participantId = p.Id, userId = p.UserId,
                    displayName = displayName ?? "Student", email = account?.Email,
                    status = p.Status, teamId = p.Status == ParticipationStatuses.Active ? p.TeamId : null,
                    teamName = p.Status == ParticipationStatuses.Active ? team?.Name : null,
                    roleAssignments = roles, isReady = p.Status == ParticipationStatuses.Active && p.IsReady,
                    joinedAtUtc = p.JoinedAt, leftAtUtc = p.LeftAt, removedAtUtc = p.RemovedAt,
                    removalReason = p.Status == ParticipationStatuses.Removed ? p.RemovalReason : null,
                    version = p.Version
                };
            }).ToArray();
            return Results.Ok(result);
        }).RequireAuthorization(PlatformPolicies.Instructor);

        api.MapPost("/sessions/{sessionId:guid}/leave", async (Guid sessionId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        {
            await workflow.LeaveSessionAsync(UserId(user), sessionId, ct);
            return Results.NoContent();
        }).RequireAuthorization(PlatformPolicies.Student);
        api.MapPost("/sessions/{sessionId:guid}/participants/{participantId:guid}/remove", async (Guid sessionId, Guid participantId,
            RemoveParticipantRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, HttpContext http, CancellationToken ct) =>
        {
            await workflow.RemoveParticipantAsync(UserId(user), sessionId, participantId, request.Reason, http.TraceIdentifier, ct);
            return Results.NoContent();
        }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/courses", async (NamedCourseRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Created("/api/v1/courses", new { id = await workflow.CreateCourseAsync(UserId(user), request.Code, request.Name, ct) }))
            .RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/courses/{courseId:guid}/classrooms", async (Guid courseId, NameRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Created("/api/v1/classrooms", new { id = await workflow.CreateClassroomAsync(UserId(user), courseId, request.Name, ct) }))
            .RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/classrooms/{classroomId:guid}/enrollments", async (Guid classroomId, UserRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.EnrollAsync(UserId(user), classroomId, request.UserId, ct); return Results.NoContent(); })
            .RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/simulation-definitions", async (NameRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Created("/api/v1/simulation-definitions", new { id = await workflow.CreateDefinitionAsync(UserId(user), request.Name, ct) }))
            .RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/simulation-definitions/{definitionId:guid}/scenarios", async (Guid definitionId, PublishScenarioRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Created("/api/v1/scenarios", new { id = await workflow.PublishScenarioAsync(UserId(user), definitionId, request.Name, request.Manifest, ct) }))
            .RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/classrooms/{classroomId:guid}/sessions", async (Guid classroomId, CreateSessionRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Created("/api/v1/sessions", new { id = await workflow.CreateSessionAsync(UserId(user), classroomId, request.ScenarioVersionId, request.Seed, ct) }))
            .RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/teams", async (Guid sessionId, NameRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Created($"/api/v1/sessions/{sessionId}/setup", new { id = await workflow.CreateTeamAsync(UserId(user), sessionId, request.Name, ct) }))
            .RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/teams/{teamId:guid}/members", async (Guid sessionId, Guid teamId, UserRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.AddTeamMemberAsync(UserId(user), sessionId, teamId, request.UserId, ct); return Results.NoContent(); })
            .RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/role-assignments", async (Guid sessionId, AssignRoleRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Created("/api/v1/role-assignments", new { id = await workflow.AssignRoleAsync(UserId(user), sessionId, request.TeamId, request.UserId, request.RoleCode, ct) }))
            .RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/teams/{teamId:guid}/rename", async (Guid sessionId, Guid teamId, CorrectionNameRequest request, ClaimsPrincipal user, HttpRequest http, IClassroomWorkflow workflow, CancellationToken ct) => { await workflow.RenameTeamAsync(UserId(user),sessionId,teamId,request.Name,request.ExpectedVersion,http.Headers["Idempotency-Key"].ToString(),ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/teams/{teamId:guid}/delete", async (Guid sessionId, Guid teamId, SessionVersionRequest request, ClaimsPrincipal user, HttpRequest http, IClassroomWorkflow workflow, CancellationToken ct) => { await workflow.DeleteTeamAsync(UserId(user),sessionId,teamId,request.ExpectedVersion,http.Headers["Idempotency-Key"].ToString(),ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/teams/{teamId:guid}/members/{studentId:guid}/remove", async (Guid sessionId, Guid teamId, Guid studentId, SessionVersionRequest request, ClaimsPrincipal user, HttpRequest http, IClassroomWorkflow workflow, CancellationToken ct) => { await workflow.RemoveTeamMemberAsync(UserId(user),sessionId,teamId,studentId,request.ExpectedVersion,http.Headers["Idempotency-Key"].ToString(),ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/participants/{studentId:guid}/move", async (Guid sessionId, Guid studentId, MoveMemberRequest request, ClaimsPrincipal user, HttpRequest http, IClassroomWorkflow workflow, CancellationToken ct) => { await workflow.MoveTeamMemberAsync(UserId(user),sessionId,studentId,request.TargetTeamId,request.ExpectedVersion,http.Headers["Idempotency-Key"].ToString(),ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/role-assignments/{assignmentId:guid}/unassign", async (Guid sessionId, Guid assignmentId, SessionVersionRequest request, ClaimsPrincipal user, HttpRequest http, IClassroomWorkflow workflow, CancellationToken ct) => { await workflow.UnassignRoleAsync(UserId(user),sessionId,assignmentId,request.ExpectedVersion,http.Headers["Idempotency-Key"].ToString(),ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPut("/sessions/{sessionId:guid}/participants/me/readiness", async (Guid sessionId, ReadinessRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.SetReadyAsync(UserId(user), sessionId, request.Ready, ct); return Results.NoContent(); })
            .RequireAuthorization(PlatformPolicies.Student);
        api.MapPut("/sessions/{sessionId:guid}/rounds/current/readiness", async (Guid sessionId, ReadinessRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.SetRoundReadyAsync(UserId(user), sessionId, request.Ready, ct); return Results.NoContent(); })
            .RequireAuthorization(PlatformPolicies.Student);
        api.MapPost("/sessions/{sessionId:guid}/commands/start", async (Guid sessionId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.StartSessionAsync(UserId(user), sessionId, ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/commands/pause", async (Guid sessionId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.PauseSessionAsync(UserId(user), sessionId, ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/commands/resume", async (Guid sessionId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.ResumeSessionAsync(UserId(user), sessionId, ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/commands/advance-phase", async (Guid sessionId, AdvancePhaseRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.AdvancePhaseAsync(UserId(user), sessionId, request.TargetPhase, ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapGet("/sessions/{sessionId:guid}/workflow", async (Guid sessionId, string? view, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.GetWorkflowAsync(UserId(user), InstructorView(user, view), sessionId, ct))).RequireAuthorization();
        api.MapGet("/classrooms/{classroomId:guid}/closure-impact", async (Guid classroomId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.PreviewClosureAsync(UserId(user), classroomId, ct))).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapGet("/classrooms/{classroomId:guid}/closure", async (Guid classroomId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.GetClosureAsync(UserId(user), classroomId, ct))).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/classrooms/{classroomId:guid}/closure", async (Guid classroomId, CloseClassroomRequest request, ClaimsPrincipal user, HttpContext http, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.CloseClassroomAsync(UserId(user), classroomId, request, http.Request.Headers["Idempotency-Key"].ToString(), http.TraceIdentifier, ct))).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapGet("/sessions/{sessionId:guid}/state", async (Guid sessionId, string? view, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.RecoverAsync(UserId(user), InstructorView(user, view), sessionId, ct))).RequireAuthorization();
        api.MapGet("/sessions/{sessionId:guid}/history", async (Guid sessionId, string? view, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.HistoryAsync(UserId(user), InstructorView(user, view), sessionId, ct))).RequireAuthorization();
        api.MapPost("/sessions/{sessionId:guid}/open", async (Guid sessionId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.SetSessionOpenAsync(UserId(user), sessionId, true, ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapPost("/sessions/{sessionId:guid}/close", async (Guid sessionId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
        { await workflow.SetSessionOpenAsync(UserId(user), sessionId, false, ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapDelete("/classrooms/{classroomId:guid}", async (Guid classroomId, ClaimsPrincipal user, IClassroomWorkflow workflow, HttpContext http, CancellationToken ct) =>
        { await workflow.DeleteClassroomAsync(UserId(user), classroomId, http.TraceIdentifier, ct); return Results.NoContent(); }).RequireAuthorization(PlatformPolicies.Instructor);
        api.MapGet("/classrooms/{classroomId:guid}/sessions", async (Guid classroomId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.ListClassroomSessionsForMemberAsync(UserId(user), classroomId, ct))).RequireAuthorization(PlatformPolicies.Student);
        api.MapGet("/sessions/{sessionId:guid}/lobby", async (Guid sessionId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.GetLobbyAsync(UserId(user), sessionId, ct))).RequireAuthorization(PlatformPolicies.Student);
        api.MapPost("/sessions/{sessionId:guid}/join", async (Guid sessionId, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.JoinSessionAsync(UserId(user), sessionId, ct))).RequireAuthorization(PlatformPolicies.Student);
        api.MapPut("/sessions/{sessionId:guid}/participants/me/team", async (Guid sessionId, SelectTeamRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.SelectTeamAsync(UserId(user), sessionId, request.TeamId, ct))).RequireAuthorization(PlatformPolicies.Student);
        api.MapPut("/sessions/{sessionId:guid}/participants/me/role", async (Guid sessionId, SelectRoleRequest request, ClaimsPrincipal user, IClassroomWorkflow workflow, CancellationToken ct) =>
            Results.Ok(await workflow.SelectRoleAsync(UserId(user), sessionId, request.RoleCode, ct))).RequireAuthorization(PlatformPolicies.Student);
        api.MapPost("/session-join-requests", RejectLegacySessionJoin).RequireAuthorization(PlatformPolicies.Student);
        api.MapPost("/session-joins", RejectLegacySessionJoin).RequireAuthorization(PlatformPolicies.Student);
        return endpoints;
    }

    private static bool InstructorView(ClaimsPrincipal user, string? view)
    {
        var instructor = user.IsInRole("Instructor") || user.IsInRole("PlatformAdministrator");
        if (view == "student") { if (!user.IsInRole("Student")) throw new DomainException("authorization.forbidden", "Student access is required."); return false; }
        if (view is not null && view != "instructor") throw new DomainException("validation.view", "Unknown runtime view.");
        if (view == "instructor" && !instructor) throw new DomainException("authorization.forbidden", "Instructor access is required.");
        return instructor;
    }

    private static bool IsPendingJoinRequestUniqueViolation(Microsoft.EntityFrameworkCore.DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_classroom_join_requests_ClassroomId_StudentUserId" };

    private static Guid UserId(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out var id)
        ? id : throw new UnauthorizedAccessException("Authenticated subject is missing.");
    private static ValueTask<IResult> RejectLegacySessionJoin() => ValueTask.FromException<IResult>(
        new DomainException("session.join_code_retired", "Session codes are no longer used. Join the classroom, then join the session from the classroom page."));
    private static string GenerateJoinCode() { const string alphabet="ABCDEFGHJKMNPQRSTUVWXYZ23456789"; Span<byte> bytes=stackalloc byte[8]; RandomNumberGenerator.Fill(bytes); Span<char> chars=stackalloc char[8]; for(var i=0;i<chars.Length;i++) chars[i]=alphabet[bytes[i]%alphabet.Length]; return new string(chars); }
}

public sealed record NamedCourseRequest(string Code, string Name);
public sealed record NameRequest(string Name);
public sealed record UserRequest(Guid UserId);
public sealed record PublishScenarioRequest(string Name, ScenarioManifest Manifest);
public sealed record CreateSessionRequest(Guid ScenarioVersionId, int Seed);
public sealed record AssignRoleRequest(Guid TeamId, Guid UserId, string RoleCode);
public sealed record ReadinessRequest(bool Ready);
public sealed record AdvancePhaseRequest(string TargetPhase);
public sealed record SelectTeamRequest(Guid TeamId);
public sealed record SelectRoleRequest(string RoleCode);
public sealed record JoinClassroomRequest(string Code);
public sealed record SessionVersionRequest(long ExpectedVersion);
public sealed record CorrectionNameRequest(string Name, long ExpectedVersion);
public sealed record MoveMemberRequest(Guid TargetTeamId, long ExpectedVersion);
public sealed record RemoveParticipantRequest(string? Reason);
