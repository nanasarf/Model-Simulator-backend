using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Classrooms;

namespace SimulationPlatform.Infrastructure.Persistence;

public static class ReleasedSnapshotSelector
{
    // Results publication is an existing durable lifecycle event, not a hash or presence revision.
    public static async Task<HashSet<int>> ReleasedPeriodsAsync(PlatformDbContext db, Guid session, CancellationToken ct)
    {
        var changes = await db.Events.AsNoTracking().Where(x => x.SessionId == session && x.Type == "RoundPhaseChanged")
            .Select(x => new { x.RoundNumber, x.DataJson }).ToListAsync(ct);
        return changes.Where(x => IsRelease(x.DataJson)).Select(x => x.RoundNumber).ToHashSet();
    }
    private static bool IsRelease(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("current", out var current) && current.GetString() is "Results" or "Discussion";
    }
    public static async Task<SnapshotRow?> ReadAsync(PlatformDbContext db, SessionRow session, Guid team,
        ScenarioManifest manifest, bool privileged, CancellationToken ct)
    {
        var released = await ReleasedPeriodsAsync(db, session.Id, ct);
        var rounds = released.ToArray();
        var legacy = manifest.Gameplay is null;
        return await db.Snapshots.AsNoTracking().Where(x => x.SessionId == session.Id && x.TeamId == team &&
            (privileged || x.RoundNumber == 0 || rounds.Contains(x.RoundNumber) ||
                legacy && (x.RoundNumber < session.RoundNumber || session.Phase == "Results" || session.Phase == "Discussion")))
            .OrderByDescending(x => x.RoundNumber).FirstOrDefaultAsync(ct);
    }
}
