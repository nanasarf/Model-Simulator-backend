using System.Text.Json;
using System.Text.Json.Serialization;
using SimulationPlatform.Simulations.Core.World;

namespace SimulationPlatform.Application.Classrooms;

public sealed record RoleManifest(string Code, string Name, int MinimumParticipants, int MaximumParticipants,
    HashSet<string> Capabilities,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Objectives = null);
public sealed record ActionManifest(string Code, string RequiredCapability, HashSet<string> AvailablePhases, JsonElement? Constraints = null);
public sealed record RuleManifest(Guid Id, int Priority, string Effect, JsonElement Condition);
public sealed record ScenarioManifest(string ModelIdentifier, string ModelVersion, int ConfigurationVersion,
    JsonElement ModelConfiguration, List<string> Phases,
    Dictionary<string, HashSet<string>> AllowedTransitions,
    List<RoleManifest> Roles, List<ActionManifest> Actions, List<RuleManifest> Rules,
    HashSet<string>? ReadinessRequiredPhases = null, int? MaximumRounds = null, JsonElement? Presentation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorldBinding? World = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ScenarioGameplayBinding? Gameplay = null);

public sealed record RecoveryRoleAssignment(Guid AssignmentId, Guid TeamId, string RoleCode, IReadOnlySet<string> Capabilities);
public sealed record RecoveryActionDefinition(string Code, string RequiredCapability, IReadOnlySet<string> AvailablePhases, JsonElement? Constraints);
public sealed record RecoverySubmission(Guid SubmissionId, Guid RoleAssignmentId, string ActionCode, string Status,
    DateTimeOffset? SubmittedAt, JsonElement? Payload);
public sealed record SessionRecoveryView(Guid SessionId, string Status, string Phase, int RoundNumber,
    string ModelIdentifier, string ModelVersion, Guid? TeamId, IReadOnlyList<RecoveryRoleAssignment> RoleAssignments,
    IReadOnlyList<RecoveryActionDefinition> AvailableActions, IReadOnlyList<RecoverySubmission> CurrentRoundSubmissions,
    JsonElement? VisibleState, long Version, IReadOnlyList<ParticipantView> Participants,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] ScenarioGameplayBinding? Gameplay = null);
public sealed record ParticipantView(Guid UserId, Guid? TeamId, bool IsReady, IReadOnlyList<string> Roles);
public sealed record HistoryItem(long Sequence, int RoundNumber, string Type, DateTimeOffset OccurredAt, JsonElement Data);
public sealed record RoundReadinessView(Guid UserId, int RoundNumber, string Phase, bool IsReady, DateTimeOffset ChangedAt);
public sealed record SubmissionInspection(Guid Id, int RoundNumber, Guid TeamId, Guid UserId, Guid RoleAssignmentId,
    string ActionCode, JsonElement Payload, DateTimeOffset SubmittedAt, string SubmittedPhase);
public sealed record SnapshotInspection(Guid TeamId, int RoundNumber, JsonElement State, DateTimeOffset CreatedAt);
public sealed record SessionInspection(Guid SessionId, string Status, string Phase, int RoundNumber, long Version,
    JsonElement Manifest, IReadOnlyList<ParticipantView> Participants, IReadOnlyList<RoundReadinessView> Readiness,
    IReadOnlyList<SubmissionInspection> Submissions, IReadOnlyList<SnapshotInspection> Snapshots,
    IReadOnlyList<HistoryItem> Events);

// Classroom membership is the only admission boundary. Lobby operations take an opaque member id so that
// guest/temporary identities can replace permanent accounts later without touching this domain logic.
public sealed record LobbyRoleSlot(string Code, string Name, int Maximum, int Taken, int Available);
public sealed record LobbyTeamMember(Guid MemberId, string DisplayName, string? RoleCode);
public sealed record LobbyTeam(Guid TeamId, string Name, int Capacity, int MemberCount, bool IsFull, bool IsMine,
    IReadOnlyList<LobbyTeamMember> Members, IReadOnlyList<LobbyRoleSlot> Roles);
public sealed record LobbyParticipation(Guid ParticipantId, Guid? TeamId, string? RoleCode, bool IsReady);
public sealed record LobbyRoleTemplateEntry(string Code, string Name, int Minimum, int Maximum);
public sealed record SessionLobbyView(Guid SessionId, string Status, string Phase, bool IsOpen, bool IsReadOnly, long Version,
    Guid ClassroomId, string ClassroomName, string ScenarioTitle, string ModelIdentifier, string ModelVersion,
    bool CanJoin, bool CanChangeSelection, string ParticipationStatus, LobbyParticipation? Participation,
    IReadOnlyList<LobbyRoleTemplateEntry> RoleTemplate, IReadOnlyList<LobbyTeam> Teams);
public sealed record ClassroomSessionItem(Guid SessionId, Guid ClassroomId, string ClassroomName, string ScenarioTitle,
    string ModelIdentifier, string ModelVersion, string Status, string Phase, int CurrentRound, bool IsOpen, bool IsReadOnly,
    bool ResultsReleased, bool CanJoin, string ParticipationStatus, Guid? TeamId, string? TeamName, string? RoleCode,
    bool IsReady, DateTimeOffset CreatedAt);

public interface IClassroomWorkflow
{
    ValueTask<SessionWorkflowView> GetWorkflowAsync(Guid userId, bool instructor, Guid sessionId, CancellationToken ct);
    ValueTask<ClassroomClosureImpact> PreviewClosureAsync(Guid instructorId, Guid classroomId, CancellationToken ct);
    ValueTask<ClassroomClosureReceipt> CloseClassroomAsync(Guid instructorId, Guid classroomId, CloseClassroomRequest request, string idempotencyKey, string traceId, CancellationToken ct);
    ValueTask<ClassroomClosureReceipt> GetClosureAsync(Guid instructorId, Guid classroomId, CancellationToken ct);
    ValueTask DeleteClassroomAsync(Guid instructorId, Guid classroomId, string traceId, CancellationToken ct);
    ValueTask SetSessionOpenAsync(Guid instructorId, Guid sessionId, bool open, CancellationToken ct);
    ValueTask<IReadOnlyList<ClassroomSessionItem>> ListClassroomSessionsForMemberAsync(Guid memberId, Guid classroomId, CancellationToken ct);
    ValueTask<SessionLobbyView> GetLobbyAsync(Guid memberId, Guid sessionId, CancellationToken ct);
    ValueTask<SessionLobbyView> JoinSessionAsync(Guid memberId, Guid sessionId, CancellationToken ct);
    ValueTask<SessionLobbyView> SelectTeamAsync(Guid memberId, Guid sessionId, Guid teamId, CancellationToken ct);
    ValueTask<SessionLobbyView> SelectRoleAsync(Guid memberId, Guid sessionId, string roleCode, CancellationToken ct);
    ValueTask<Guid> CreateCourseAsync(Guid instructorId, string code, string name, CancellationToken ct);
    ValueTask<Guid> CreateClassroomAsync(Guid instructorId, Guid courseId, string name, CancellationToken ct);
    ValueTask EnrollAsync(Guid instructorId, Guid classroomId, Guid studentId, CancellationToken ct);
    ValueTask<Guid> CreateDefinitionAsync(Guid instructorId, string name, CancellationToken ct);
    ValueTask<Guid> PublishScenarioAsync(Guid instructorId, Guid definitionId, string name, ScenarioManifest manifest, CancellationToken ct);
    ValueTask<Guid> PublishScenarioDraftAsync(Guid instructorId, Guid draftId, string name, ScenarioManifest manifest, long expectedDraftVersion, CancellationToken ct);
    ValueTask<Guid> CreateSessionAsync(Guid instructorId, Guid classroomId, Guid scenarioVersionId, int seed, CancellationToken ct);
    ValueTask LeaveSessionAsync(Guid studentId, Guid sessionId, CancellationToken ct);
    ValueTask RemoveParticipantAsync(Guid instructorId, Guid sessionId, Guid participantId, string? reason, string traceId, CancellationToken ct);
    ValueTask<Guid> CreateTeamAsync(Guid instructorId, Guid sessionId, string name, CancellationToken ct);
    ValueTask AddTeamMemberAsync(Guid instructorId, Guid sessionId, Guid teamId, Guid studentId, CancellationToken ct);
    ValueTask<Guid> AssignRoleAsync(Guid instructorId, Guid sessionId, Guid teamId, Guid studentId, string roleCode, CancellationToken ct);
    ValueTask RenameTeamAsync(Guid instructorId, Guid sessionId, Guid teamId, string name, long expectedVersion, string idempotencyKey, CancellationToken ct);
    ValueTask DeleteTeamAsync(Guid instructorId, Guid sessionId, Guid teamId, long expectedVersion, string idempotencyKey, CancellationToken ct);
    ValueTask RemoveTeamMemberAsync(Guid instructorId, Guid sessionId, Guid teamId, Guid studentId, long expectedVersion, string idempotencyKey, CancellationToken ct);
    ValueTask MoveTeamMemberAsync(Guid instructorId, Guid sessionId, Guid studentId, Guid targetTeamId, long expectedVersion, string idempotencyKey, CancellationToken ct);
    ValueTask UnassignRoleAsync(Guid instructorId, Guid sessionId, Guid assignmentId, long expectedVersion, string idempotencyKey, CancellationToken ct);
    ValueTask SetReadyAsync(Guid studentId, Guid sessionId, bool ready, CancellationToken ct);
    ValueTask SetRoundReadyAsync(Guid studentId, Guid sessionId, bool ready, CancellationToken ct);
    ValueTask StartSessionAsync(Guid instructorId, Guid sessionId, CancellationToken ct);
    ValueTask PauseSessionAsync(Guid instructorId, Guid sessionId, CancellationToken ct);
    ValueTask ResumeSessionAsync(Guid instructorId, Guid sessionId, CancellationToken ct);
    ValueTask AdvancePhaseAsync(Guid instructorId, Guid sessionId, string targetPhase, CancellationToken ct);
    ValueTask<SessionRecoveryView> RecoverAsync(Guid userId, bool instructor, Guid sessionId, CancellationToken ct);
    ValueTask<IReadOnlyList<HistoryItem>> HistoryAsync(Guid userId, bool instructor, Guid sessionId, CancellationToken ct);
    ValueTask<SessionInspection> InspectAsync(Guid instructorId, Guid sessionId, CancellationToken ct);
}
