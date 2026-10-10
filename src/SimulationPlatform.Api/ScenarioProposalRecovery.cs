using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Simulations.Core.Authoring;

namespace SimulationPlatform.Api;

/// <summary>Typed API boundary; legacy PascalCase persistence remains readable.</summary>
internal static class ScenarioProposalRecovery
{
    internal static ScenarioBlueprint Blueprint(string json) =>
        JsonSerializer.Deserialize<ScenarioBlueprint>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
        ?? throw new InvalidOperationException("Proposal blueprint is unavailable.");

    internal static async Task<object> ReadAsync(ScenarioProposalRow row, PlatformDbContext db,
        IScenarioSemanticValidator semantic, CancellationToken ct)
    {
        var blueprint = Blueprint(row.CurrentBlueprintJson);
        var states = await AiScenarioEndpoints.CurrentStates(db, row.Id, ct);
        var snapshot = await db.ScenarioProposalValidations.AsNoTracking().Where(x => x.ProposalId == row.Id)
            .OrderByDescending(x => x.ValidatedAt).ThenByDescending(x => x.ProposalVersion).FirstOrDefaultAsync(ct);
        var semanticWarnings = semantic.Validate(blueprint).Warnings;
        var validation = snapshot is null ? null : new {
            snapshot.ProposalVersion, snapshot.RevisionNumber, snapshot.ValidatedAt,
            isCurrent = snapshot.ProposalVersion == row.Version && snapshot.RevisionNumber == row.CurrentRevisionNumber,
            report = new ScenarioBlueprintValidationReport(snapshot.IsValid,
                JsonSerializer.Deserialize<BlueprintIssue[]>(snapshot.BlockersJson)!,
                JsonSerializer.Deserialize<BlueprintIssue[]>(snapshot.WarningsJson)!)
        };
        return new { row.Id, row.ModelIdentifier, row.ModelVersion, row.SchemaVersion, row.Status, row.Version,
            row.CurrentRevisionNumber, blueprint, row.LinkedDraftId, row.CreatedAt, row.UpdatedAt,
            sections = states, approvedSections = states.Where(x => x.Value == "Approved").Select(x => x.Key).ToArray(),
            validationSnapshot = validation, semanticWarnings };
    }
}
