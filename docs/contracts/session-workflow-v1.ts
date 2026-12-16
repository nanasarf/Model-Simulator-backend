/** Additive, advisory workflow/closure contracts. Mutations always revalidate on the server. */
export interface WorkflowBlocker { code: string; message: string }
export interface WorkflowPermission { canInvoke: boolean; blockers: WorkflowBlocker[] }
export interface GameplayBinding { identifier: string; version: number }
export interface WorkflowTransition {
  targetPhase: string; command: 'advance-phase' | 'execute-round'; advancesRound: boolean;
  permission: WorkflowPermission;
}
export interface ParticipantWorkflow {
  lobbyReady: boolean; changeLobbyReadiness: WorkflowPermission;
  roundReadinessRequired: boolean; roundReadinessAccepted: boolean; currentRoundReady: boolean | null;
  hasSubmittedCurrentPhase: boolean; requiresCurrentConfirmation: boolean; hasCurrentConfirmation: boolean;
  mustSubmitBeforeReady: boolean; setReady: WorkflowPermission; setNotReady: WorkflowPermission;
}
export interface TeamWorkflowExecution { teamId: string; executed: boolean; execute: WorkflowPermission }
export interface InstructorWorkflow {
  start: WorkflowPermission; pause: WorkflowPermission; resume: WorkflowPermission;
  teamExecutions: TeamWorkflowExecution[];
}
export interface SessionWorkflowView {
  protocolVersion: 1; sessionId: string; status: string; roundNumber: number; phase: string; version: number;
  gameplay: GameplayBinding | null; nextTransitions: WorkflowTransition[];
  participant: ParticipantWorkflow | null; instructor: InstructorWorkflow | null;
  progress: { isTerminal: boolean; activeParticipants: number | null; readyParticipants: number | null;
    teams: number | null; executedTeams: number | null };
}
export interface ClassroomClosureSession {
  sessionId: string; previousStatus: string; status: string; roundNumber: number; phase: string;
}
export interface ClassroomClosureImpact {
  classroomId: string; impactToken: string; sessions: ClassroomClosureSession[];
  activeSessions: number; activeParticipations: number; activeStudents: number; enrollments: number;
  activeRoles: number; readyFlags: number; activeJoinCodes: number; pendingAdmissions: number;
  preservedSubmissions: number; preservedCorrections: number; preservedSnapshots: number;
  closure: WorkflowPermission;
}
export interface CloseClassroomRequest { impactToken: string; confirm: true; reason: string }
export interface ClassroomClosureReceipt {
  operationId: string; classroomId: string; actorUserId: string; reason: string;
  completionStatus: 'Committed'; closedAt: string; impact: ClassroomClosureImpact;
}
