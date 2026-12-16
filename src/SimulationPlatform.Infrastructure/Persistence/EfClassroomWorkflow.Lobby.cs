using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Runtime;

namespace SimulationPlatform.Infrastructure.Persistence;

// Classroom lifecycle plus the student-facing Session -> Team -> Role -> Ready lobby.
// Classroom enrollment is the sole admission check; no session code or per-session approval exists.
public sealed partial class EfClassroomWorkflow
{
    private const string NoParticipation = "None";

    public ValueTask DeleteClassroomAsync(Guid instructorId, Guid classroomId, string traceId, CancellationToken ct) => Tx(async () =>
    {
        var classroom = await OwnedClassroom(instructorId, classroomId, ct);
        if (await db.Sessions.AnyAsync(x => x.ClassroomId == classroomId && (x.Status == "Running" || x.Status == "Paused"), ct))
            throw Error("classroom.active_session", "This classroom has an active simulation. Complete or cancel the session before deleting the classroom.");
        if (await db.Sessions.AnyAsync(x => x.ClassroomId == classroomId, ct))
            throw Error("classroom.closure_confirmation_required", "Preview and explicitly confirm classroom closure to preserve and close its sessions.");
        var now = clock.UtcNow;
        classroom.DeletedAt = now;
        classroom.DeletedBy = instructorId;
        foreach (var code in await db.ClassroomJoinCodes.Where(x => x.ClassroomId == classroomId && x.IsActive).ToListAsync(ct))
        { code.IsActive = false; code.RevokedAt = now; }
        foreach (var request in await db.ClassroomJoinRequests.Where(x => x.ClassroomId == classroomId && x.Status == "Pending").ToListAsync(ct))
        { request.Status = "Cancelled"; request.ReviewedAt = now; request.ReviewedBy = instructorId; request.Version++; }
        db.AuditRecords.Add(new AuditRow { Id = Guid.NewGuid(), ActorUserId = instructorId, Action = "Classroom.Deleted",
            ResourceType = "Classroom", ResourceId = classroomId.ToString(),
            TraceId = string.IsNullOrWhiteSpace(traceId) ? "workflow" : traceId, MetadataJson = "{}", OccurredAt = now });
        Message("ClassroomDeleted", classroomId, new { classroomId });
        await db.SaveChangesAsync(ct);
        return true;
    }, ct, classroomId: classroomId, exclusiveClassroom: true).AsVoid();

    public ValueTask SetSessionOpenAsync(Guid instructorId, Guid sessionId, bool open, CancellationToken ct) => Tx(async () =>
    {
        var session = await OwnedSession(instructorId, sessionId, ct);
        EnsureDraft(session);
        if (session.IsOpen == open) return true;
        if (open && !await db.Teams.AnyAsync(x => x.SessionId == sessionId, ct))
            throw Error("session.teams.required", "Create at least one team before opening the session for participation.");
        session.IsOpen = open;
        session.Version++;
        var type = open ? "SessionOpened" : "SessionClosed";
        Event(sessionId, session.RoundNumber, instructorId, type, new { isOpen = open });
        Message(type, sessionId, new { sessionId, isOpen = open, session.Version });
        Audit(instructorId, $"Session.{(open ? "Opened" : "Closed")}", "Session", sessionId);
        await db.SaveChangesAsync(ct);
        return true;
    }, ct, sessionId).AsVoid();

    public async ValueTask<IReadOnlyList<ClassroomSessionItem>> ListClassroomSessionsForMemberAsync(Guid memberId, Guid classroomId, CancellationToken ct)
    {
        var classroom = await db.Classrooms.AsNoTracking().SingleOrDefaultAsync(x => x.Id == classroomId, ct);
        if (classroom is null || !await db.Enrollments.AnyAsync(x => x.ClassroomId == classroomId && x.UserId == memberId, ct))
            throw Error("classroom.not_found", "Classroom was not found.");
        var sessions = await db.Sessions.AsNoTracking().Where(x => x.ClassroomId == classroomId)
            .Join(db.ScenarioVersions, s => s.ScenarioVersionId, v => v.Id, (s, v) => new { s, Title = v.Name })
            .OrderByDescending(x => x.s.CreatedAt).ToListAsync(ct);
        var ids = sessions.Select(x => x.s.Id).ToArray();
        var episodes = (await db.Participants.AsNoTracking().Where(p => p.UserId == memberId && ids.Contains(p.SessionId)).ToListAsync(ct))
            .GroupBy(p => p.SessionId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Status == ParticipationStatuses.Active).ThenByDescending(p => p.JoinedAt).First());
        var teams = await db.Teams.AsNoTracking().Where(t => ids.Contains(t.SessionId)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var roles = (await db.RoleAssignments.AsNoTracking().Where(r => r.UserId == memberId && ids.Contains(r.SessionId) && r.RevokedAt == null).ToListAsync(ct))
            .GroupBy(r => r.SessionId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.AssignedAt).First().RoleCode);

        var items = new List<ClassroomSessionItem>();
        foreach (var x in sessions)
        {
            episodes.TryGetValue(x.s.Id, out var episode);
            var active = episode?.Status == ParticipationStatuses.Active;
            var joinable = x.s.Status == "Draft" && x.s.IsOpen;
            if (!active && !joinable) continue;
            Guid? teamId = active ? episode!.TeamId : null;
            var completed = x.s.Status == "Completed";
            items.Add(new ClassroomSessionItem(x.s.Id, classroom.Id, classroom.Name, x.Title, x.s.ModelIdentifier, x.s.ModelVersion,
                x.s.Status, x.s.Phase, x.s.RoundNumber, x.s.IsOpen, completed, completed && active,
                joinable && episode?.Status != ParticipationStatuses.Removed && !active,
                episode?.Status ?? NoParticipation, teamId, teamId is Guid t && teams.TryGetValue(t, out var name) ? name : null,
                active && roles.TryGetValue(x.s.Id, out var role) ? role : null, active && episode!.IsReady, x.s.CreatedAt));
        }
        return items;
    }

    public async ValueTask<SessionLobbyView> GetLobbyAsync(Guid memberId, Guid sessionId, CancellationToken ct)
    {
        var session = await MemberSession(memberId, sessionId, ct);
        return await BuildLobby(session, memberId, ct);
    }

    public async ValueTask<SessionLobbyView> JoinSessionAsync(Guid memberId, Guid sessionId, CancellationToken ct)
    {
        await Tx(async () =>
        {
            var session = await MemberSession(memberId, sessionId, ct, track: true);
            var episodes = await db.Participants.Where(x => x.SessionId == sessionId && x.UserId == memberId).ToListAsync(ct);
            if (episodes.Any(x => x.Status == ParticipationStatuses.Active)) return true;
            if (episodes.Any(x => x.Status == ParticipationStatuses.Removed))
                throw Error("session.participation_removed", "You were removed from this session by the instructor.");
            if (session.Status != "Draft" || !session.IsOpen)
                throw Error("session.admission_closed", "This session is not open for participation.");
            var participant = new ParticipantRow { Id = Guid.NewGuid(), SessionId = sessionId, UserId = memberId,
                Status = ParticipationStatuses.Active, JoinedAt = clock.UtcNow, Version = 1 };
            db.Participants.Add(participant);
            session.Version++;
            Event(sessionId, session.RoundNumber, memberId, "SessionParticipantJoined", new { participantId = participant.Id, userId = memberId });
            Message("SessionParticipantJoined", sessionId, new { sessionId, participantId = participant.Id, userId = memberId });
            await db.SaveChangesAsync(ct);
            return true;
        }, ct, sessionId);
        return await GetLobbyAsync(memberId, sessionId, ct);
    }

    public async ValueTask<SessionLobbyView> SelectTeamAsync(Guid memberId, Guid sessionId, Guid teamId, CancellationToken ct)
    {
        await Tx(async () =>
        {
            var session = await MemberSession(memberId, sessionId, ct, track: true);
            EnsureDraft(session);
            var participant = await ActiveParticipant(memberId, sessionId, ct);
            if (!await db.Teams.AnyAsync(x => x.Id == teamId && x.SessionId == sessionId, ct))
                throw Error("team.not_found", "Team was not found.");
            if (participant.TeamId == teamId) return true;
            var capacity = TeamCapacity(await Manifest(sessionId, ct));
            var members = await db.Participants.CountAsync(x => x.SessionId == sessionId && x.Status == ParticipationStatuses.Active && x.TeamId == teamId, ct);
            if (members >= capacity) throw Error("team.full", "That team has no open roles left.");
            participant.TeamId = teamId; participant.IsReady = false; participant.ReadyAt = null; participant.Version++;
            foreach (var old in await db.RoleAssignments.Where(x => x.SessionId == sessionId && x.UserId == memberId && x.RevokedAt == null).ToListAsync(ct))
                old.RevokedAt = clock.UtcNow;
            session.Version++;
            Event(sessionId, session.RoundNumber, memberId, "ParticipantJoined", new { teamId, userId = memberId });
            Message("ParticipantJoined", sessionId, new { sessionId, teamId, userId = memberId });
            await db.SaveChangesAsync(ct);
            return true;
        }, ct, sessionId);
        return await GetLobbyAsync(memberId, sessionId, ct);
    }

    public async ValueTask<SessionLobbyView> SelectRoleAsync(Guid memberId, Guid sessionId, string roleCode, CancellationToken ct)
    {
        await Tx(async () =>
        {
            var session = await MemberSession(memberId, sessionId, ct, track: true);
            EnsureDraft(session);
            var participant = await ActiveParticipant(memberId, sessionId, ct);
            if (participant.TeamId is not Guid teamId) throw Error("participant.team_required", "Choose a team before choosing a role.");
            var role = (await Manifest(sessionId, ct)).Roles.SingleOrDefault(x => x.Code == roleCode)
                ?? throw Error("role.not_found", "Role is not available in this session.");
            var current = await db.RoleAssignments.Where(x => x.SessionId == sessionId && x.UserId == memberId && x.RevokedAt == null).ToListAsync(ct);
            if (current.Any(x => x.TeamId == teamId && x.RoleCode == roleCode)) return true;
            var taken = await db.RoleAssignments.CountAsync(x => x.SessionId == sessionId && x.TeamId == teamId && x.RoleCode == roleCode && x.RevokedAt == null && x.UserId != memberId, ct);
            if (taken >= role.MaximumParticipants) throw Error("role.capacity_reached", "That role is already taken on your team.");
            foreach (var old in current) old.RevokedAt = clock.UtcNow;
            db.RoleAssignments.Add(new RoleAssignmentRow { Id = Guid.NewGuid(), SessionId = sessionId, TeamId = teamId, UserId = memberId,
                RoleDefinitionId = StableId(sessionId, roleCode), RoleCode = roleCode,
                CapabilitiesJson = JsonSerializer.Serialize(role.Capabilities, JsonOptions), AssignedAt = clock.UtcNow });
            participant.IsReady = false; participant.ReadyAt = null; participant.Version++;
            session.Version++;
            Event(sessionId, session.RoundNumber, memberId, "RoleAssigned", new { teamId, userId = memberId, roleCode });
            Message("RoleAssignmentChanged", sessionId, new { sessionId, teamId, userId = memberId, roleCode });
            await db.SaveChangesAsync(ct);
            return true;
        }, ct, sessionId);
        return await GetLobbyAsync(memberId, sessionId, ct);
    }

    // Unknown session, deleted classroom and non-membership are indistinguishable by design.
    private async Task<SessionRow> MemberSession(Guid memberId, Guid sessionId, CancellationToken ct, bool track = false)
    {
        var query = track ? db.Sessions : db.Sessions.AsNoTracking();
        var session = await query.SingleOrDefaultAsync(x => x.Id == sessionId, ct);
        if (session is null || !await db.Enrollments.AnyAsync(x => x.ClassroomId == session.ClassroomId && x.UserId == memberId, ct))
            throw Error("session.not_found", "Session was not found.");
        return session;
    }

    private async Task<ParticipantRow> ActiveParticipant(Guid memberId, Guid sessionId, CancellationToken ct) =>
        await db.Participants.SingleOrDefaultAsync(x => x.SessionId == sessionId && x.UserId == memberId && x.Status == ParticipationStatuses.Active, ct)
            ?? throw Error("participant.not_found", "Join the session first.");

    private static int TeamCapacity(ScenarioManifest manifest) => manifest.Roles.Sum(x => x.MaximumParticipants);

    private async Task<SessionLobbyView> BuildLobby(SessionRow session, Guid memberId, CancellationToken ct)
    {
        var manifest = await Manifest(session.Id, ct);
        var classroom = await db.Classrooms.AsNoTracking().SingleAsync(x => x.Id == session.ClassroomId, ct);
        var scenarioTitle = await db.ScenarioVersions.AsNoTracking().Where(x => x.Id == session.ScenarioVersionId).Select(x => x.Name).SingleAsync(ct);
        var participants = await db.Participants.AsNoTracking().Where(x => x.SessionId == session.Id && x.Status == ParticipationStatuses.Active)
            .OrderBy(x => x.JoinedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var teams = await db.Teams.AsNoTracking().Where(x => x.SessionId == session.Id).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var validTeams = teams.Select(x => x.Id).ToHashSet();
        var assignments = (await db.RoleAssignments.AsNoTracking().Where(x => x.SessionId == session.Id && x.RevokedAt == null)
            .OrderByDescending(x => x.AssignedAt).ToListAsync(ct))
            .GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.First());
        var userIds = participants.Select(x => x.UserId).ToArray();
        var names = await identity.Users.AsNoTracking().Where(x => userIds.Contains(x.Id))
            .Select(x => new { x.Id, x.UserName, x.Email }).ToDictionaryAsync(x => x.Id, ct);
        string NameOf(Guid id) => names.TryGetValue(id, out var n) && !string.IsNullOrWhiteSpace(n.UserName ?? n.Email) ? (n.UserName ?? n.Email)! : "Student";
        string? RoleOf(ParticipantRow p) => assignments.TryGetValue(p.UserId, out var a) && a.TeamId == p.TeamId ? a.RoleCode : null;

        var capacity = TeamCapacity(manifest);
        var mine = participants.SingleOrDefault(x => x.UserId == memberId);
        var lobbyTeams = teams.Select(team =>
        {
            var members = participants.Where(p => p.TeamId == team.Id).ToArray();
            var roles = manifest.Roles.Select(r =>
            {
                var taken = members.Count(p => RoleOf(p) == r.Code);
                return new LobbyRoleSlot(r.Code, r.Name, r.MaximumParticipants, taken, Math.Max(0, r.MaximumParticipants - taken));
            }).ToArray();
            return new LobbyTeam(team.Id, team.Name, capacity, members.Length, members.Length >= capacity, mine?.TeamId == team.Id,
                members.Select(p => new LobbyTeamMember(p.UserId, NameOf(p.UserId), RoleOf(p))).ToArray(), roles);
        }).ToArray();

        var status = mine is not null ? ParticipationStatuses.Active
            : await db.Participants.AsNoTracking().Where(x => x.SessionId == session.Id && x.UserId == memberId)
                .OrderByDescending(x => x.JoinedAt).Select(x => x.Status).FirstOrDefaultAsync(ct) ?? NoParticipation;
        var draft = session.Status == "Draft";
        var canJoin = draft && session.IsOpen && mine is null && status != ParticipationStatuses.Removed;
        var participation = mine is null ? null
            : new LobbyParticipation(mine.Id, mine.TeamId is Guid t && validTeams.Contains(t) ? t : null, RoleOf(mine), mine.IsReady);
        return new SessionLobbyView(session.Id, session.Status, session.Phase, session.IsOpen, session.Status == "Completed", session.Version,
            classroom.Id, classroom.Name, scenarioTitle, session.ModelIdentifier, session.ModelVersion,
            canJoin, draft && mine is not null, status, participation,
            manifest.Roles.Select(r => new LobbyRoleTemplateEntry(r.Code, r.Name, r.MinimumParticipants, r.MaximumParticipants)).ToArray(),
            lobbyTeams);
    }
}
