namespace SimulationPlatform.Application.Classrooms;

public sealed record WorkflowBlocker(string Code, string Message);
public sealed record WorkflowPermission(bool CanInvoke, IReadOnlyList<WorkflowBlocker> Blockers);
public sealed record WorkflowTransition(string TargetPhase, string Command, bool AdvancesRound, WorkflowPermission Permission);
public sealed record ParticipantWorkflow(bool LobbyReady, WorkflowPermission ChangeLobbyReadiness,
    bool RoundReadinessRequired, bool RoundReadinessAccepted, bool? CurrentRoundReady,
    bool HasSubmittedCurrentPhase, bool RequiresCurrentConfirmation, bool HasCurrentConfirmation,
    bool MustSubmitBeforeReady, WorkflowPermission SetReady, WorkflowPermission SetNotReady);
public sealed record TeamWorkflowExecution(Guid TeamId, bool Executed, WorkflowPermission Execute);
public sealed record InstructorWorkflow(WorkflowPermission Start, WorkflowPermission Pause, WorkflowPermission Resume, IReadOnlyList<TeamWorkflowExecution> TeamExecutions);
public sealed record WorkflowProgress(bool IsTerminal, int? ActiveParticipants, int? ReadyParticipants, int? Teams, int? ExecutedTeams);
public sealed record SessionWorkflowView(int ProtocolVersion, Guid SessionId, string Status, int RoundNumber,
    string Phase, long Version, ScenarioGameplayBinding? Gameplay, IReadOnlyList<WorkflowTransition> NextTransitions,
    ParticipantWorkflow? Participant, InstructorWorkflow? Instructor, WorkflowProgress Progress);

public sealed record ClassroomClosureSession(Guid SessionId, string PreviousStatus, string Status, int RoundNumber, string Phase);
public sealed record ClassroomClosureImpact(Guid ClassroomId, string ImpactToken, IReadOnlyList<ClassroomClosureSession> Sessions,
    int ActiveSessions, int ActiveParticipations, int ActiveStudents, int Enrollments, int ActiveRoles, int ReadyFlags,
    int ActiveJoinCodes, int PendingAdmissions, int PreservedSubmissions, int PreservedCorrections, int PreservedSnapshots,
    WorkflowPermission Closure);
public sealed record CloseClassroomRequest(string ImpactToken, bool Confirm, string Reason);
public sealed record ClassroomClosureReceipt(Guid OperationId, Guid ClassroomId, Guid ActorUserId, string Reason,
    string CompletionStatus, DateTimeOffset ClosedAt, ClassroomClosureImpact Impact);
