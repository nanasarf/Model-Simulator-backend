using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Infrastructure.Persistence;

// Same owned-course / active-participant boundary as IClassroomWorkflow recovery.
// Shared by both new readers; callers choose the mode only after platform-role authorization.
public sealed class SessionReadAccess(PlatformDbContext db)
{
    public async ValueTask<(SessionRow Session, Guid? TeamId)> RequireAsync(
        Guid actor, bool instructor, Guid sessionId, CancellationToken ct)
    {
        var session = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sessionId, ct)
            ?? throw NotFound();
        if (instructor)
        {
            var owns = await db.Classrooms.Join(db.Courses, c => c.CourseId, c => c.Id,
                (room, course) => new { room.Id, course.OwnerUserId })
                .AnyAsync(x => x.Id == session.ClassroomId && x.OwnerUserId == actor, ct);
            if (!owns) throw NotFound();
            return (session, null);
        }
        var participant = await db.Participants.AsNoTracking().SingleOrDefaultAsync(x =>
            x.SessionId == sessionId && x.UserId == actor && x.Status == ParticipationStatuses.Active, ct)
            ?? throw NotFound();
        return (session, participant.TeamId);
    }

    internal static DomainException NotFound() => new("session.not_found", "Session was not found.");
}
