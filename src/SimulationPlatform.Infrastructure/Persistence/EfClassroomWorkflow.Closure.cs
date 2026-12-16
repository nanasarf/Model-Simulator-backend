using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Infrastructure.Persistence;

public sealed partial class EfClassroomWorkflow
{
    private const string ClosureOperation = "Classroom.Close";
    private async Task<ClassroomRow> OwnedHistoricalClassroom(Guid actor, Guid id, CancellationToken ct) =>
        await db.Classrooms.IgnoreQueryFilters().Join(db.Courses, r => r.CourseId, c => c.Id, (r, c) => new { r, c.OwnerUserId })
            .Where(x => x.r.Id == id && x.OwnerUserId == actor).Select(x => x.r).SingleOrDefaultAsync(ct)
        ?? throw Error("classroom.not_found", "Classroom was not found.");

    public ValueTask<ClassroomClosureImpact> PreviewClosureAsync(Guid actor, Guid classroomId, CancellationToken ct) => Tx(async () =>
    {
        await OwnedClassroom(actor, classroomId, ct);
        return await ClosureImpact(classroomId, ct);
    }, ct, classroomId: classroomId, exclusiveClassroom: true);

    public async ValueTask<ClassroomClosureReceipt> GetClosureAsync(Guid actor, Guid classroomId, CancellationToken ct)
    {
        await OwnedHistoricalClassroom(actor, classroomId, ct);
        var json = await db.AuditRecords.AsNoTracking().Where(x => x.Action == "Classroom.Closed" && x.ResourceId == classroomId.ToString())
            .Select(x => x.MetadataJson).SingleOrDefaultAsync(ct) ?? throw Error("classroom.closure_not_found", "No committed closure is available.");
        return JsonSerializer.Deserialize<ClassroomClosureReceipt>(json, JsonOptions)!;
    }

    public ValueTask<ClassroomClosureReceipt> CloseClassroomAsync(Guid actor, Guid classroomId, CloseClassroomRequest request,
        string idempotencyKey, string traceId, CancellationToken ct)
    {
        if (!request.Confirm) throw Error("classroom.confirmation_required", "Explicit impact confirmation is required.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 2000)
            throw Error("classroom.reason_required", "A closure reason of 1 to 2000 characters is required.");
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 200)
            throw Error("idempotency.key_required", "Provide an Idempotency-Key of 1 to 200 characters.");
        var normalized = request with { Reason = request.Reason.Trim() };
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { classroomId, request = normalized }, JsonOptions));
        return Tx(async () =>
        {
            var classroom = await OwnedHistoricalClassroom(actor, classroomId, ct);
            var prior = await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == actor && x.Operation == ClosureOperation && x.Key == idempotencyKey, ct);
            if (prior is not null)
            {
                if (!CryptographicOperations.FixedTimeEquals(prior.RequestHash, hash)) throw Error("idempotency.conflict", "The key was used with different closure content.");
                return JsonSerializer.Deserialize<ClassroomClosureReceipt>(prior.ResponseBody!, JsonOptions)!;
            }
            if (classroom.DeletedAt is not null) throw Error("classroom.closed", "Classroom is already closed. Recover its committed closure receipt.");
            var impact = await ClosureImpact(classroomId, ct);
            if (!impact.Closure.CanInvoke) throw Error("classroom.lifecycle_unsupported", "An unsupported session status prevents safe closure.");
            if (request.ImpactToken != impact.ImpactToken) throw Error("classroom.impact_changed", "Classroom activity changed. Refresh and confirm the new impact.");
            var now = clock.UtcNow;
            var ids = impact.Sessions.Select(s => s.SessionId).ToArray();
            foreach (var session in await db.Sessions.Where(x => ids.Contains(x.Id)).ToListAsync(ct))
            {
                if (session.Status is "Draft" or "Ready" or "Running" or "Paused") session.Status = "Cancelled";
                session.IsOpen = false;
                session.Version++;
                Event(session.Id, session.RoundNumber, actor, "ClassroomParticipationClosed", new { classroomId, status = session.Status });
                // Distinct from SessionClosed, which only closes draft admission.
                Message("SessionAccessClosed", session.Id, new { sessionId = session.Id, classroomId, status = "Closed" });
            }
            foreach (var participant in await db.Participants.Where(x => ids.Contains(x.SessionId) && x.Status == ParticipationStatuses.Active).ToListAsync(ct))
            {
                participant.Status = "Closed"; participant.IsReady = false; participant.ReadyAt = null; participant.Version++;
                participant.RemovedAt = now; participant.RemovedByUserId = actor; participant.RemovalReason = normalized.Reason;
                // TeamId is historical attribution and deliberately remains attached.
            }
            foreach (var role in await db.RoleAssignments.Where(x => ids.Contains(x.SessionId) && x.RevokedAt == null).ToListAsync(ct)) role.RevokedAt = now;
            var currentPeriods = impact.Sessions.ToDictionary(x => x.SessionId, x => x.RoundNumber);
            foreach (var ready in await db.RoundReadiness.Where(x => ids.Contains(x.SessionId) && x.IsReady).ToListAsync(ct))
                if (ready.RoundNumber == currentPeriods[ready.SessionId]) { ready.IsReady = false; ready.ChangedAt = now; }
            foreach (var code in await db.ClassroomJoinCodes.Where(x => x.ClassroomId == classroomId && x.IsActive).ToListAsync(ct))
            { code.IsActive = false; code.RevokedAt = now; }
            foreach (var code in await db.SessionJoinCodes.Where(x => ids.Contains(x.SessionId) && x.IsActive).ToListAsync(ct))
            { code.IsActive = false; code.RevokedAt = now; }
            foreach (var admission in await db.ClassroomJoinRequests.Where(x => x.ClassroomId == classroomId && x.Status == "Pending").ToListAsync(ct))
            { admission.Status = "Cancelled"; admission.ReviewedAt = now; admission.ReviewedBy = actor; admission.Version++; }
            foreach (var admission in await db.SessionJoinRequests.Where(x => ids.Contains(x.SessionId) && x.Status == "Pending").ToListAsync(ct))
            { admission.Status = "Cancelled"; admission.ReviewedAt = now; admission.ReviewedBy = actor; admission.Version++; }
            classroom.DeletedAt = now; classroom.DeletedBy = actor;
            var receipt = new ClassroomClosureReceipt(Guid.NewGuid(), classroomId, actor, normalized.Reason, "Committed", now, impact);
            var json = JsonSerializer.Serialize(receipt, JsonOptions);
            db.AuditRecords.Add(new AuditRow { Id = receipt.OperationId, ActorUserId = actor, Action = "Classroom.Closed", ResourceType = "Classroom",
                ResourceId = classroomId.ToString(), TraceId = traceId, MetadataJson = json, OccurredAt = now });
            db.IdempotencyRecords.Add(new IdempotencyRow { Id = Guid.NewGuid(), UserId = actor, Operation = ClosureOperation, Key = idempotencyKey,
                RequestHash = hash, ResponseStatus = 200, ResultId = receipt.OperationId, ResponseBody = json, CreatedAt = now, CompletedAt = now,
                ExpiresAt = DateTimeOffset.MaxValue });
            Message("ClassroomDeleted", classroomId, new { classroomId });
            await db.SaveChangesAsync(ct);
            return receipt;
        }, ct, classroomId: classroomId, exclusiveClassroom: true);
    }

    private async Task<ClassroomClosureImpact> ClosureImpact(Guid classroomId, CancellationToken ct)
    {
        var sessions = await db.Sessions.AsNoTracking().Where(x => x.ClassroomId == classroomId).OrderBy(x => x.Id).ToListAsync(ct);
        var ids = sessions.Select(x => x.Id).ToArray();
        var people = await db.Participants.AsNoTracking().Where(x => ids.Contains(x.SessionId) && x.Status == "Active").OrderBy(x => x.Id).ToListAsync(ct);
        var roles = await db.RoleAssignments.AsNoTracking().Where(x => ids.Contains(x.SessionId) && x.RevokedAt == null).OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(ct);
        var readiness = await db.RoundReadiness.AsNoTracking().Where(x => ids.Contains(x.SessionId)).OrderBy(x => x.Id).ToListAsync(ct);
        var enrollments = await db.Enrollments.AsNoTracking().Where(x => x.ClassroomId == classroomId).OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(ct);
        var codes = await db.ClassroomJoinCodes.AsNoTracking().Where(x => x.ClassroomId == classroomId && x.IsActive).OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(ct);
        var admissions = await db.ClassroomJoinRequests.AsNoTracking().Where(x => x.ClassroomId == classroomId && x.Status == "Pending").OrderBy(x => x.Id).Select(x => new { x.Id, x.Version }).ToArrayAsync(ct);
        var submissions = await db.ActionSubmissions.CountAsync(x => ids.Contains(x.SessionId), ct);
        var corrections = await db.DecisionSlotCorrections.CountAsync(x => ids.Contains(x.SessionId), ct);
        var snapshots = await db.Snapshots.CountAsync(x => ids.Contains(x.SessionId), ct);
        var token = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            classroomId, sessions = sessions.Select(x => new { x.Id, x.Version, x.Status, x.RoundNumber, x.Phase, x.IsOpen }),
            people = people.Select(x => new { x.Id, x.Version, x.TeamId, x.IsReady }), roles, readiness, enrollments, codes, admissions, submissions, corrections, snapshots
        }, JsonOptions)));
        var unsupported = sessions.Any(x => x.Status is not ("Draft" or "Ready" or "Running" or "Paused" or "Completed" or "Cancelled"));
        return new(classroomId, token, sessions.Select(x => new ClassroomClosureSession(x.Id, x.Status,
            x.Status is "Draft" or "Ready" or "Running" or "Paused" ? "Cancelled" : x.Status, x.RoundNumber, x.Phase)).ToArray(),
            sessions.Count(x => x.Status is "Draft" or "Ready" or "Running" or "Paused"), people.Count, people.Select(x => x.UserId).Distinct().Count(),
            enrollments.Length, roles.Length, readiness.Count(x => x.IsReady), codes.Length, admissions.Length, submissions, corrections, snapshots,
            new(!unsupported, unsupported ? [new("classroom.lifecycle_unsupported", "An unsupported session status requires review.")] : []));
    }
}
