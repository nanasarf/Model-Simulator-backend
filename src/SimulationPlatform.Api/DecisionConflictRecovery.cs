using Microsoft.EntityFrameworkCore;
using Npgsql;
using SimulationPlatform.Application.Classrooms;

// One retry in an entirely fresh scoped DbContext after a rolled-back v2 contention.
// This resolves a concurrent identical retry to its receipt, or a distinct loser to
// the current business conflict, rather than replaying dirty tracked EF state.
public sealed class DecisionConflictRecovery(IServiceScopeFactory scopes)
{
    public async Task<T> Run<T>(Guid sessionId, Func<Task<T>> first, Func<IServiceProvider, Task<T>> retry)
    {
        try { return await first(); }
        catch (Exception error) when (Contention(error))
        {
            using var fresh = scopes.CreateScope();
            var slots = fresh.ServiceProvider.GetRequiredService<IDecisionSlotService>();
            if (!await slots.EnabledAsync(sessionId, CancellationToken.None)) throw;
            return await retry(fresh.ServiceProvider);
        }
    }
    private static bool Contention(Exception error) => error is DbUpdateConcurrencyException ||
        error is PostgresException { SqlState: "40001" or "23505" } || error.InnerException is not null && Contention(error.InnerException);
}
