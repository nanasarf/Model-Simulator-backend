using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Simulations.Core.World;

namespace SimulationPlatform.Simulations.Economics.CompetitiveMarket;

public sealed record MarketInput(string Name, string Type, decimal Minimum, decimal Maximum, bool Required);
public sealed record MarketWorkspaceAction(string Code, string RequiredCapability, bool CanSubmit, IReadOnlyList<string> AllowedPhases,
    IReadOnlyList<MarketInput> Inputs, string SubmissionPolicy);
public sealed record MarketWorkspaceRole(Guid AssignmentId, string Code, IReadOnlyList<string>? Objectives);
public sealed record MarketSubmissionReceipt(Guid SubmissionId, int Period, string ActionCode, string Status, DateTimeOffset AcceptedAt, JsonElement Payload,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExecutionEligibility = null);
public sealed record ReleasedMarketResult(int Period, string MatchStatus, string? Price, int QuantityExchanged,
    int UnmatchedBuyerOrderQuantity, int UnmatchedSellerOrderQuantity, string PriceInterpretation);
public sealed record MarketWorkspace(int ProtocolVersion, Guid SessionId, Guid ScenarioVersionId, string ModelIdentifier, string ModelVersion,
    WorldBinding? World, ScenarioGameplayBinding? Gameplay, Guid ParticipantUserId, Guid TeamId, int DecisionPeriod,
    string SessionStatus, string Phase, string DecisionStatus, string SubmissionStatus, string ExecutionStatus, string ReleaseStatus,
    IReadOnlyList<MarketWorkspaceRole> Roles, IReadOnlyList<MarketWorkspaceAction> Actions, IReadOnlyList<MarketSubmissionReceipt> Submissions,
    JsonElement? BuyerInformation, JsonElement? SellerInformation, ReleasedMarketResult? ReleasedResult,
    string InformationPolicy, IReadOnlyList<string> Limitations, long SessionVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<DecisionSlotView>? DecisionSlots = null);

public sealed class MarketWorkspaceReader(IGameplaySessionReader sessions)
{
    public async ValueTask<MarketWorkspace> ReadAsync(Guid user, Guid session, CancellationToken ct)
    {
        var context = await sessions.ReadAsync(user, session, ct);
        var manifest = context.Manifest;
        if (manifest.ModelIdentifier != "Economics.CompetitiveMarket" || manifest.ModelVersion != "1.0.0")
            throw new DomainException("market.session_required", "This workspace requires CompetitiveMarket v1.0.0.");
        var v2 = manifest.Gameplay == PairedQuotationLabPolicyV2.PolicyBinding;
        if (manifest.Gameplay != PairedQuotationLabPolicy.PolicyBinding && !v2)
            throw new DomainException("market.lab_required", "This workspace requires an opted-in Paired Quotation Laboratory scenario. Legacy session APIs remain available.");
        var roles = context.Assignments.Select(x => new MarketWorkspaceRole(x.AssignmentId, x.RoleCode,
            manifest.Roles.SingleOrDefault(r => r.Code == x.RoleCode)?.Objectives)).ToArray();
        var caps = context.Assignments.SelectMany(x => x.Capabilities).ToHashSet();
        var ownSlots = context.DecisionSlots ?? [];
        var actions = manifest.Actions.Where(x => caps.Contains(x.RequiredCapability) && x.Code is MarketActions.SubmitBid or MarketActions.SubmitAsk)
            .Select(x => new MarketWorkspaceAction(x.Code, x.RequiredCapability, context.Status == "Running" && x.AvailablePhases.Contains(context.Phase) &&
                (!v2 || ownSlots.Any(s => s.ActionCode == x.Code && s.CanResubmit)),
                x.AvailablePhases.Order().ToArray(), [new("price", "decimal", 0, 10000, true), new("quantity", "integer", 1, v2 ? 1 : 1000, true)],
                v2 ? "single-unit-confirmation;instructor-reopen-only;commit-order-dependent" : "model-native-inputs;one-quote-per-side-required-for-execution;amendments-unresolved")).ToArray();
        var release = context.ResultPeriod == context.Period ? "current-period-released" : context.ResultPeriod is not null ? "previous-period-results" :
            context.CurrentPeriodExecuted ? "awaiting-release" : "no-result";
        var submitted = v2 ? ownSlots.Any(s => s.ConfirmationId is not null) : context.OwnSubmissions.Count > 0;
        var decision = context.Status == "Draft" ? "not-started" : context.Status == "Paused" ? "paused" :
            context.Phase == "Reflection" ? "reflection" : context.Phase == "Completed" ? "completed" :
            release == "current-period-released" ? "current-period-results-released" : context.CurrentPeriodExecuted ? "current-period-executed" :
            context.Phase == "Decision" ? ownSlots.Any(s => s.CorrectionPending) ? "correction-pending" : submitted ? "decision-submitted" : "decision-period-open" :
            context.Phase is "Locked" or "Simulation" ? "awaiting-instructor-execution" : "observing";
        ReleasedMarketResult? result = null;
        if (context.ResultPeriod is int period && context.VisibleState.TryGetProperty("lastResult", out var last) && last.ValueKind == JsonValueKind.Object)
        {
            if (!last.TryGetProperty("round", out var recordedPeriod) || recordedPeriod.GetInt32() != period)
                throw new DomainException("market.result_inconsistent", "The released result does not match its source period.");
            var quantity = last.GetProperty("quantityExchanged").GetInt32();
            result = new(period, quantity > 0 ? "matched" : "no-trade", quantity > 0 ? last.GetProperty("price").GetDecimal().ToString("G29", CultureInfo.InvariantCulture) : null,
                quantity, last.GetProperty("unmatchedDemand").GetInt32(), last.GetProperty("unmatchedSupply").GetInt32(), "unweighted-mean-of-executed-pair-prices");
        }
        return new(v2 ? 2 : 1, session, context.ScenarioVersionId, manifest.ModelIdentifier, manifest.ModelVersion, manifest.World, manifest.Gameplay,
            user, context.TeamId, context.Period, context.Status, context.Phase, decision, submitted ? "submitted" : ownSlots.Any(s => s.CorrectionPending) ? "correction-pending" : "not-submitted",
            context.CurrentPeriodExecuted ? "executed" : "not-executed", release, roles, actions,
            context.OwnSubmissions.Select(x => new MarketSubmissionReceipt(x.Id, x.RoundNumber, x.ActionCode,
                v2 && !ownSlots.Any(s => s.ConfirmationId == x.Id) ? "superseded" : "submitted", x.SubmittedAt, x.Payload,
                v2 ? ownSlots.Any(s => s.ConfirmationId == x.Id) ? "effective" : "superseded" : null)).ToArray(),
            context.VisibleState.TryGetProperty("buyerInformation", out var buyers) ? buyers : null,
            context.VisibleState.TryGetProperty("sellerInformation", out var sellers) ? sellers : null,
            result, "own-side-schedule-by-frozen-capability;own-submissions;released-aggregate-results-only",
            v2 ? PairedQuotationLabPolicy.Limitations.Where(x => x is not ("SubmissionPolicyRequiresReview" or "MultipleQuotationsBlockLaboratoryExecution")).ToArray() : PairedQuotationLabPolicy.Limitations,
            context.SessionVersion, context.DecisionSlots);
    }
}
