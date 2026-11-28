using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using SimulationPlatform.Infrastructure.Persistence;

namespace Tests.Integration;

public sealed class DecisionSlotMigrationTests
{
    [Fact]
    public async Task Rollback_refuses_to_destroy_existing_slot_history()
    {
        var database = new ClassroomDatabase(); await database.InitializeAsync();
        try
        {
            await using var scope = await database.CreateScope(); var ids = await scope.BuildTwoTeamSession();
            scope.Platform.DecisionSlots.Add(new DecisionSlotRow { SessionId = ids.Session, TeamId = ids.Teams[0], Period = 1,
                ActionCode = "rollback-test", RoleCode = "PRODUCER", AssignmentId = ids.Assignments[0], DesignatedUserId = ids.Students[0] });
            await scope.Platform.SaveChangesAsync();
            var migrations = scope.Platform.Database.GetMigrations().ToArray();
            var index = Array.FindIndex(migrations, x => x.EndsWith("_DecisionSlotsAndCorrections"));
            var error = await Assert.ThrowsAsync<PostgresException>(() => scope.Platform.GetService<IMigrator>().MigrateAsync(migrations[index - 1]));
            Assert.Equal("P0001", error.SqlState); Assert.Single(await scope.Platform.DecisionSlots.ToListAsync());
            Assert.Contains(migrations[index], await scope.Platform.Database.GetAppliedMigrationsAsync());
        }
        finally { await database.DisposeAsync(); }
    }
    [Fact]
    public async Task Additive_slot_migration_round_trips_without_rewriting_legacy_session_state()
    {
        var database = new ClassroomDatabase(); await database.InitializeAsync();
        try
        {
            await using var scope = await database.CreateScope();
            var ids = await scope.BuildTwoTeamSession();
            var frozen = await scope.Platform.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == ids.Session);
            var states = await scope.Platform.Snapshots.AsNoTracking().Where(x => x.SessionId == ids.Session).OrderBy(x => x.TeamId).Select(x => x.StateJson).ToArrayAsync();
            var migrations = scope.Platform.Database.GetMigrations().ToArray();
            var index = Array.FindIndex(migrations, x => x.EndsWith("_DecisionSlotsAndCorrections")); Assert.True(index > 0);
            await scope.Platform.GetService<IMigrator>().MigrateAsync(migrations[index - 1]);
            Assert.Equal(2, await scope.Platform.Teams.CountAsync(x => x.SessionId == ids.Session));
            await scope.Platform.Database.MigrateAsync();
            Assert.False(scope.Platform.Database.HasPendingModelChanges());
            Assert.Empty(await scope.Platform.DecisionSlots.ToListAsync()); Assert.Empty(await scope.Platform.DecisionSlotCorrections.ToListAsync());
            var after = await scope.Platform.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == ids.Session);
            Assert.Equal(frozen.ManifestJson, after.ManifestJson); Assert.Equal(frozen.ManifestHash, after.ManifestHash);
            Assert.Equal(states, await scope.Platform.Snapshots.AsNoTracking().Where(x => x.SessionId == ids.Session).OrderBy(x => x.TeamId).Select(x => x.StateJson).ToArrayAsync());
        }
        finally { await database.DisposeAsync(); }
    }
}
