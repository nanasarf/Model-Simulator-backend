using System.Text.Json;

namespace SimulationPlatform.Application.Assessment;

public sealed record DecisionAttribution(Guid SubmissionId, Guid ActorUserId, Guid RoleAssignmentId,
    Guid TeamIdAtDecision, string? RoleCodeAtDecision, int Round, string Phase, string ActionCode,
    JsonElement Payload, DateTimeOffset AcceptedAt, string Attribution, string Stage,
    string ContextStatus, string ConsequenceLink, IReadOnlyList<string> MissingEvidenceCodes);
public sealed record DecisionAttributionPage(IReadOnlyList<DecisionAttribution> Items,
    int Page, int PageSize, int TotalCount);
public interface IDecisionAttributionReader
{
    ValueTask<DecisionAttributionPage> ReadAsync(Guid actorUserId, bool instructor,
        Guid sessionId, Guid? subjectId, int page, int pageSize, CancellationToken ct);
}
