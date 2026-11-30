using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SimulationPlatform.Identity;

namespace Tests.Integration;

public sealed class DatabaseReadinessTests
{
    [Fact]
    public async Task Readiness_requires_roles_current_migrations_and_real_slot_tables_in_the_API_database()
    {
        var database = new ClassroomDatabase();
        await database.InitializeAsync();
        try
        {
            await using var scope = await database.CreateScope();
            await using var identity = new IdentityDataContext(new DbContextOptionsBuilder<IdentityDataContext>().UseNpgsql(database.ConnectionString).Options);
            using var factory = new RealJwtApiFactory(database.ConnectionString);
            using var client = factory.CreateClient();
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
            identity.Roles.AddRange(PlatformRoles.All.Select(name => new ApplicationRole
                { Id = Guid.NewGuid(), Name = name, NormalizedName = name.ToUpperInvariant() }));
            await identity.SaveChangesAsync();
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
            Assert.Equal("Healthy", await client.GetStringAsync("/health"));

            var migrations = scope.Platform.Database.GetMigrations().ToArray();
            var slotIndex = Array.FindIndex(migrations, x => x.EndsWith("_DecisionSlotsAndCorrections"));
            await scope.Platform.GetService<IMigrator>().MigrateAsync(migrations[slotIndex - 1]);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health")).StatusCode);
            await scope.Platform.Database.MigrateAsync();
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);

            await scope.Platform.Database.ExecuteSqlRawAsync("ALTER TABLE runtime.decision_slot_corrections RENAME TO unavailable_corrections");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
            await scope.Platform.Database.ExecuteSqlRawAsync("ALTER TABLE runtime.unavailable_corrections RENAME TO decision_slot_corrections");
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        }
        finally { await database.DisposeAsync(); }
    }

    [Fact]
    public async Task Unreachable_API_database_is_unhealthy_without_leaking_configuration()
    {
        using var factory = new RealJwtApiFactory("Host=127.0.0.1;Port=1;Database=unavailable;Username=readiness;Password=private-readiness-value;Timeout=1;Pooling=false");
        using var client = factory.CreateClient();
        foreach (var path in new[] { "/health", "/health/ready" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
        }
    }
}
