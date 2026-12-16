using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SimulationPlatform.Infrastructure.Persistence;

// The session-level lock precedes BEGIN/SERIALIZABLE's snapshot. The transaction
// uses this same physical connection: no additional connection or in-memory queue.
internal sealed class SessionCommandLease(PlatformDbContext db, NpgsqlConnection connection, long key) : IAsyncDisposable
{
    private bool disposed;
    private ClassroomCommandLease? classroomLease;

    public static async Task<SessionCommandLease> Acquire(PlatformDbContext db, Guid sessionId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("Acquire the session lease before starting a transaction.");
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("ModelSimulator:session-command:" + sessionId.ToString("N")));
        var key = System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(bytes);
        var classroom = await ClassroomCommandLease.ForSessionAsync(db, sessionId, ct);
        try { await db.Database.OpenConnectionAsync(ct); }
        catch { if (classroom is not null) await classroom.DisposeAsync(); throw; }
        var lease = new SessionCommandLease(db, (NpgsqlConnection)db.Database.GetDbConnection(), key) { classroomLease = classroom };
        try
        {
            await using var command = new NpgsqlCommand("SELECT pg_advisory_lock(@key)", connection: (NpgsqlConnection)db.Database.GetDbConnection());
            command.Parameters.AddWithValue("key", key);
            await command.ExecuteScalarAsync(ct);
            return lease;
        }
        catch { await lease.DisposeAsync(); throw; }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection) { CommandTimeout = 2 };
            command.Parameters.AddWithValue("key", key);
            await command.ExecuteScalarAsync(CancellationToken.None);
        }
        catch
        {
            // Cancellation may race acquisition. Never return an uncertain lock to
            // the pool; this connector will be physically discarded on close.
            NpgsqlConnection.ClearPool(connection);
        }
        finally { try { await db.Database.CloseConnectionAsync(); } finally { if (classroomLease is not null) await classroomLease.DisposeAsync(); } }
    }
}
