using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Assessment;
using SimulationPlatform.Domain.Common;

namespace SimulationPlatform.Infrastructure.Persistence;

public sealed class EfDecisionAttributionReader(PlatformDbContext db, SessionReadAccess access) : IDecisionAttributionReader
{
    public async ValueTask<DecisionAttributionPage> ReadAsync(Guid actorUserId, bool instructor,
        Guid sessionId, Guid? subjectId, int page, int pageSize, CancellationToken ct)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new DomainException("attribution.page_invalid", "Page must be positive and pageSize between 1 and 100.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await access.RequireAsync(actorUserId, instructor, sessionId, ct);
        if (!instructor && subjectId.HasValue && subjectId != actorUserId) throw SessionReadAccess.NotFound();
        var query = db.ActionSubmissions.AsNoTracking().Where(x => x.SessionId == sessionId);
        var subject = instructor ? subjectId : actorUserId;
        if (subject.HasValue) query = query.Where(x => x.UserId == subject);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.RoundNumber).ThenBy(x => x.SubmittedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var assignmentIds = rows.Select(x => x.RoleAssignmentId).ToArray();
        var assignments = await db.RoleAssignments.AsNoTracking().Where(x => x.SessionId == sessionId && assignmentIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);
        var items = rows.Select(row =>
        {
            assignments.TryGetValue(row.RoleAssignmentId, out var assignment);
            var valid = assignment is not null && assignment.UserId == row.UserId && assignment.TeamId == row.TeamId &&
                assignment.AssignedAt <= row.SubmittedAt && (assignment.RevokedAt is null || assignment.RevokedAt >= row.SubmittedAt);
            var missing = new List<string> { "LegacyContextMissing", "AssignedObjectivesNotCaptured",
                "DecisionTimeInformationNotCaptured", "DecisionTimeConstraintsNotCaptured",
                "ProposalAndApprovalEvidenceNotCaptured", "ParticipantEpisodeNotLinked", "ExecutionInputNotLinked",
                "IndividualOutcomeNotLinked", "AuthorshipBeyondSubmittingAccountNotEstablished" };
            if (!valid) missing.Add("HistoricalAssignmentUnavailable");
            return new DecisionAttribution(row.Id, row.UserId, row.RoleAssignmentId, row.TeamId,
                valid ? assignment!.RoleCode : null, row.RoundNumber, row.SubmittedPhase, row.ActionCode,
                JsonSerializer.Deserialize<JsonElement>(row.PayloadJson), row.SubmittedAt, "submitting-account",
                "submitted", "missing", "round-context-only", missing);
        }).ToArray();
        return new(items, page, pageSize, count);
    }
}
