namespace SimulationPlatform.Infrastructure.Persistence;

public sealed class DecisionSlotRow
{
    public Guid SessionId { get; set; }
    public Guid TeamId { get; set; }
    public int Period { get; set; }
    public required string ActionCode { get; set; }
    public required string RoleCode { get; set; }
    public Guid DesignatedUserId { get; set; }
    public Guid AssignmentId { get; set; }
    public long Generation { get; set; }
    public Guid? ConfirmationId { get; set; }
    public long Version { get; set; }
}
// Append-only through this service; originals remain in action_submissions.
public sealed class DecisionSlotCorrectionRow
{
    public Guid Id { get; set; }
    public Guid SessionId { get; set; }
    public Guid TeamId { get; set; }
    public int Period { get; set; }
    public required string ActionCode { get; set; }
    public long Generation { get; set; }
    public Guid VoidedSubmissionId { get; set; }
    public Guid InstructorUserId { get; set; }
    public required string Reason { get; set; }
    public required string IdempotencyKey { get; set; }
    public DateTimeOffset ReopenedAt { get; set; }
}
