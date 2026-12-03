using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Abstractions;

namespace SimulationPlatform.Infrastructure.Persistence;

public sealed class EfTransactionRunner(PlatformDbContext db) : ITransactionRunner
{
    public ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> operation, CancellationToken ct)
        => ExecuteCore(null, operation, ct);

    public ValueTask<T> ExecuteForSessionAsync<T>(Guid sessionId, Func<CancellationToken, ValueTask<T>> operation, CancellationToken ct)
        => ExecuteCore(sessionId, operation, ct);

    private async ValueTask<T> ExecuteCore<T>(Guid? sessionId, Func<CancellationToken, ValueTask<T>> operation, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var lease = sessionId is Guid id ? await SessionCommandLease.Acquire(db, id, ct) : null;
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var result = await operation(ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        });
    }
}
