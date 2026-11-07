using SimulationPlatform.Simulations.Core.World;

namespace SimulationPlatform.Application.World;

public sealed record WorldBootstrap(int ProtocolVersion, string Status, WorldSnapshot? Snapshot);
public interface IWorldBootstrapReader
{
    ValueTask<WorldBootstrap> ReadAsync(Guid actorUserId, bool instructor, Guid sessionId,
        Guid? teamId, CancellationToken ct);
}
