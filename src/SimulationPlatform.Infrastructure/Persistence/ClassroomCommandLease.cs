using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SimulationPlatform.Infrastructure.Persistence;

// Shared participant commands and exclusive closure always acquire this fence before BEGIN.
// Locks use the existing physical connection and are released in reverse acquisition order.
public sealed class ClassroomCommandLease : IAsyncDisposable
{
    private readonly PlatformDbContext db;
    private readonly NpgsqlConnection connection;
    private readonly long key;
    private readonly bool exclusive;
    private bool disposed;
    private ClassroomCommandLease(PlatformDbContext db, long key, bool exclusive)
    { this.db = db; connection = (NpgsqlConnection)db.Database.GetDbConnection(); this.key = key; this.exclusive = exclusive; }

    public static async Task<ClassroomCommandLease?> ForSessionAsync(PlatformDbContext db, Guid sessionId, CancellationToken ct)
    {
        var classroom = await db.Sessions.IgnoreQueryFilters().Where(s => s.Id == sessionId).Select(s => (Guid?)s.ClassroomId).SingleOrDefaultAsync(ct);
        return classroom is Guid id ? await AcquireAsync(db, id, false, ct) : null;
    }
    public static async Task<ClassroomCommandLease> AcquireAsync(PlatformDbContext db, Guid classroomId, bool exclusive, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) throw new InvalidOperationException("Acquire the classroom fence before starting a transaction.");
        var key = System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes("ModelSimulator:classroom-command:" + classroomId.ToString("N"))));
        await db.Database.OpenConnectionAsync(ct);
        var lease = new ClassroomCommandLease(db, key, exclusive);
        try
        {
            await using var command = new NpgsqlCommand(exclusive ? "SELECT pg_advisory_lock(@key)" : "SELECT pg_advisory_lock_shared(@key)", lease.connection);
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
            await using var command = new NpgsqlCommand(exclusive ? "SELECT pg_advisory_unlock(@key)" : "SELECT pg_advisory_unlock_shared(@key)", connection) { CommandTimeout = 2 };
            command.Parameters.AddWithValue("key", key);
            await command.ExecuteScalarAsync(CancellationToken.None);
        }
        catch { NpgsqlConnection.ClearPool(connection); }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
