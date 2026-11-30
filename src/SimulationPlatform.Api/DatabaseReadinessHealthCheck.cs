using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;

namespace SimulationPlatform.Api;

// Uses the same scoped contexts as gameplay/authentication, never a separate probe connection string.
public sealed class DatabaseReadinessHealthCheck(IServiceScopeFactory scopes) : IHealthCheck
{
    public const string RequiredMigration = "20261126062348_DecisionSlotsAndCorrections";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var platform = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var identity = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            if (!await platform.Database.CanConnectAsync(cancellationToken) ||
                (await platform.Database.GetPendingMigrationsAsync(cancellationToken)).Any() ||
                (await identity.Database.GetPendingMigrationsAsync(cancellationToken)).Any() ||
                !(await platform.Database.GetAppliedMigrationsAsync(cancellationToken)).Contains(RequiredMigration))
                return HealthCheckResult.Unhealthy("Database migrations are not ready.");

            // Also detect missing tables despite a migration-history entry.
            await platform.DecisionSlots.AnyAsync(cancellationToken);
            await platform.DecisionSlotCorrections.AnyAsync(cancellationToken);
            await identity.Users.AnyAsync(cancellationToken);
            var roles = await identity.Roles.Select(x => x.Name).ToListAsync(cancellationToken);
            return PlatformRoles.All.All(roles.Contains)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Identity roles are not ready.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // Never return provider exceptions, connection strings, or identity data to the caller.
            return HealthCheckResult.Unhealthy("Database readiness verification failed.");
        }
    }
}
