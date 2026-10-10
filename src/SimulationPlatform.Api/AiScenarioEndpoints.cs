using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Identity.Authorization;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Simulations.Core.Authoring;

namespace SimulationPlatform.Api;

public static class AiScenarioEndpoints
{
    public static void MapAiScenarios(this WebApplication app)
    {
        app.MapPost("/api/v1/ai/scenarios/recommendation", (GenerateScenarioRequest request, IModelRecommendationService recommendations) =>
        {
            HostedScenarioAuthoringService.ValidateRequest(request);
            return Results.Ok(recommendations.Recommend(request.ProfessorPrompt));
        }).RequireAuthorization(PlatformPolicies.Instructor).Produces<ModelRecommendation>();

        app.MapGet("/api/v1/ai/scenarios/capabilities", async (IAiScenarioProviderRegistry providers, CancellationToken ct) =>
            Results.Ok(await providers.GetConfiguredProvider().GetCapabilitiesAsync(ct)))
            .RequireAuthorization(PlatformPolicies.Instructor).Produces<AiProviderCapabilities>();

        app.MapPost("/api/v1/ai/scenarios/generate", async (GenerateScenarioRequest request,
            HostedScenarioAuthoringService service, ILoggerFactory loggers, CancellationToken ct) =>
        {
            var result = await service.GenerateAsync(request, ct);
            LogResult(loggers, result.Metadata, result.StructuralValidation, result.SemanticValidation);
            return Results.Ok(result);
        }).RequireAuthorization(PlatformPolicies.Instructor).RequireRateLimiting("ai-scenario-generation")
            .Produces<GenerateScenarioResult>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(413)
            .ProducesProblem(422).ProducesProblem(429).ProducesProblem(502).ProducesProblem(503).ProducesProblem(504);

        app.MapPost("/api/v1/ai/scenarios/revise-section", async (ReviseScenarioSectionRequest request,
            ClaimsPrincipal actor, PlatformDbContext db, HostedScenarioAuthoringService service,
            ILoggerFactory loggers, CancellationToken ct) =>
        {
            if ((request.ProposalId is null) == (request.Blueprint is null))
                throw new DomainException("ai.request_invalid", "Provide exactly one proposalId or current blueprint.");
            ScenarioBlueprint current;
            if (request.ProposalId is { } id)
            {
                var row = await OwnedProposal(db, id, actor, ct);
                CheckEditable(row, request.ExpectedVersion);
                current = Deserialize(row.CurrentBlueprintJson);
            }
            else current = request.Blueprint!;
            var result = await service.ReviseAsync(current, request.Section, request.ProfessorInstruction,
                request.ModelIdentifier, request.ModelVersion, request.ExpectedVersion, ct);
            LogResult(loggers, result.Metadata, result.Validation, result.SemanticValidation);
            return Results.Ok(result);
        }).RequireAuthorization(PlatformPolicies.Instructor).RequireRateLimiting("ai-scenario-generation")
            .Produces<ScenarioSectionRevisionResult>().ProducesProblem(404).ProducesProblem(409).ProducesProblem(422);

        // Compatibility route used by the current frontend. Same preview-only behavior and validation pipeline.
        app.MapPost("/api/v1/scenario-proposals/{id:guid}/ai-revisions", async (Guid id,
            ScenarioAiRevisionRequest request, ClaimsPrincipal actor, PlatformDbContext db,
            HostedScenarioAuthoringService service, ILoggerFactory loggers, CancellationToken ct) =>
        {
            var row = await OwnedProposal(db, id, actor, ct);
            CheckEditable(row, request.ExpectedVersion);
            var current = Deserialize(row.CurrentBlueprintJson);
            var result = await service.ReviseAsync(current, request.Section, request.Instruction,
                current.ModelIdentifier, current.ModelVersion, row.Version, ct);
            LogResult(loggers, result.Metadata, result.Validation, result.SemanticValidation);
            return Results.Ok(new { result.ExpectedVersion, revisionNumber = row.CurrentRevisionNumber, result.ProposedBlueprint,
                result.Validation, result.SemanticValidation, result.OriginalSection, result.ProposedSection,
                result.DependentSectionsAffected, result.Metadata, result.Status, result.Attempts, result.RevisionIssues,
                result.StructuralBlockers, result.StructuralWarnings, result.SemanticWarnings });
        }).RequireAuthorization(PlatformPolicies.Instructor).RequireRateLimiting("ai-scenario-generation");

        app.MapGet("/api/v1/scenario-proposals/{id:guid}/section-reviews", async (Guid id,
            ClaimsPrincipal actor, PlatformDbContext db, CancellationToken ct) =>
        {
            var row = await OwnedProposal(db, id, actor, ct);
            var states = await CurrentStates(db, id, ct);
            return Results.Ok(new { proposalId = id, version = row.Version, approvedSections = Approved(states), sections = states });
        }).RequireAuthorization(PlatformPolicies.Instructor);

        app.MapPost("/api/v1/scenario-proposals/{id:guid}/sections/{section}/approve", async (Guid id, string section,
            ScenarioSectionApprovalRequest request, ClaimsPrincipal actor, PlatformDbContext db,
            IClock clock, HttpContext http, CancellationToken ct) =>
                await SetReview(id, section, request.ExpectedVersion, "Approved", actor, db, clock, http, ct))
            .RequireAuthorization(PlatformPolicies.Instructor);

        app.MapPut("/api/v1/scenario-proposals/{id:guid}/sections/{section}/review", async (Guid id, string section,
            ScenarioSectionReviewRequest request, ClaimsPrincipal actor, PlatformDbContext db,
            IClock clock, HttpContext http, CancellationToken ct) =>
                await SetReview(id, section, request.ExpectedVersion, request.State, actor, db, clock, http, ct))
            .RequireAuthorization(PlatformPolicies.Instructor);
    }

    private static async Task<IResult> SetReview(Guid id, string section, long version, string state,
        ClaimsPrincipal actor, PlatformDbContext db, IClock clock, HttpContext http, CancellationToken ct)
    {
        section = ScenarioSections.Normalize(section);
        if (state is not ("Approved" or "NotReviewed" or "NeedsChanges"))
            throw new DomainException("ai.review_state_invalid", "State must be Approved, NotReviewed, or NeedsChanges; Stale is server-derived.");
        var actorId = Actor(actor);
        var row = await db.ScenarioProposals.SingleOrDefaultAsync(x => x.Id == id && x.OwnerInstructorUserId == actorId, ct)
            ?? throw new DomainException("scenario_proposal.not_found", "Proposal was not found.");
        CheckEditable(row, version);
        var states = await CurrentStates(db, id, ct);
        if (states[section] != state)
        {
            var now = clock.UtcNow;
            row.CurrentRevisionNumber++; row.Status = "Draft"; row.Version++; row.UpdatedAt = now;
            db.ScenarioProposalRevisions.Add(new ScenarioProposalRevisionRow { Id = Guid.NewGuid(), ProposalId = id,
                RevisionNumber = row.CurrentRevisionNumber, BlueprintJson = row.CurrentBlueprintJson,
                RevisionSource = state == "Approved" ? "SectionApproval" : "SectionReview",
                Instruction = state == "Approved" ? section : JsonSerializer.Serialize(new { section, state }),
                CreatedByUserId = actorId, CreatedAt = now });
            db.AuditRecords.Add(AuditFactory.Create(actorId, "ScenarioProposalSectionReviewed", "ScenarioProposal", id.ToString(), http.TraceIdentifier, now));
            await db.SaveChangesAsync(ct);
            states[section] = state;
        }
        return Results.Ok(new { id = row.Id, status = row.Status, version = row.Version,
            currentRevisionNumber = row.CurrentRevisionNumber, approvedSections = Approved(states), sections = states });
    }

    private static async Task<Dictionary<string, string>> CurrentStates(PlatformDbContext db, Guid id, CancellationToken ct)
    {
        var revisions = await db.ScenarioProposalRevisions.AsNoTracking().Where(x => x.ProposalId == id)
            .OrderBy(x => x.RevisionNumber).ToListAsync(ct);
        var states = ScenarioSections.All.ToDictionary(x => x, _ => "NotReviewed", StringComparer.Ordinal);
        ScenarioBlueprint? prior = null;
        foreach (var revision in revisions)
        {
            var current = Deserialize(revision.BlueprintJson);
            if (prior is not null)
            {
                var changed = ScenarioSections.All.Where(s => !JsonElement.DeepEquals(ScenarioSections.Read(prior, s), ScenarioSections.Read(current, s))).ToArray();
                foreach (var s in changed) states[s] = "NotReviewed";
                foreach (var s in changed.SelectMany(ScenarioSections.Dependents).Distinct())
                    if (states[s] == "Approved") states[s] = "Stale";
            }
            if (revision.RevisionSource == "SectionApproval" && revision.Instruction is { } approved && ScenarioSections.All.Contains(approved)) states[approved] = "Approved";
            if (revision.RevisionSource == "SectionReview" && revision.Instruction is { } instruction)
            {
                using var json = JsonDocument.Parse(instruction);
                states[json.RootElement.GetProperty("section").GetString()!] = json.RootElement.GetProperty("state").GetString()!;
            }
            prior = current;
        }
        return states;
    }
    private static string[] Approved(Dictionary<string, string> states) => ScenarioSections.All.Where(s => states[s] == "Approved").ToArray();
    private static Guid Actor(ClaimsPrincipal actor) => Guid.Parse(actor.FindFirstValue(ClaimTypes.NameIdentifier) ?? actor.FindFirstValue("sub")!);
    private static Task<ScenarioProposalRow> OwnedProposal(PlatformDbContext db, Guid id, ClaimsPrincipal actor, CancellationToken ct)
    {
        var actorId = Actor(actor);
        return Load();
        async Task<ScenarioProposalRow> Load() => await db.ScenarioProposals.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OwnerInstructorUserId == actorId, ct)
            ?? throw new DomainException("scenario_proposal.not_found", "Proposal was not found.");
    }
    private static void CheckEditable(ScenarioProposalRow row, long? expectedVersion)
    {
        if (row.Status is "Rejected" or "ConvertedToScenario") throw new DomainException("scenario_proposal.immutable", "Proposal is immutable.");
        if (expectedVersion is null || row.Version != expectedVersion) throw new DomainException("scenario_proposal.version_conflict", "Proposal changed; reload before requesting a revision.");
    }
    private static ScenarioBlueprint Deserialize(string json) => JsonSerializer.Deserialize<ScenarioBlueprint>(json)
        ?? throw new DomainException("scenario_proposal.invalid_blueprint", "Proposal blueprint is unavailable.");
    private static void LogResult(ILoggerFactory loggers, GenerationMetadata metadata, ScenarioBlueprintValidationReport report, ScenarioSemanticValidationReport semantic) =>
        loggers.CreateLogger("AiScenarioAuthoring").LogInformation(
            "AI authoring Provider={Provider} Model={Model} LatencyMs={LatencyMs} StructuredValid={StructuredValid} Blockers={Blockers} Warnings={Warnings} PromptTokens={PromptTokens} OutputTokens={OutputTokens} EstimatedCostUsd={EstimatedCostUsd}",
            metadata.Provider, metadata.Model, metadata.Elapsed.TotalMilliseconds, metadata.UsedStructuredOutput,
            report.Blockers.Count + semantic.Blockers.Count, report.Warnings.Count + semantic.Warnings.Count,
            metadata.PromptTokens, metadata.CompletionTokens, metadata.EstimatedCostUsd);
}

public sealed record ScenarioAiRevisionRequest(long ExpectedVersion, string Section, string Instruction);
public sealed record ScenarioSectionApprovalRequest(long ExpectedVersion);
public sealed record ScenarioSectionReviewRequest(long ExpectedVersion, string State);
