namespace SimulationPlatform.Application.World;

// Transient protocol v1. Revisions belong to an epoch, never to economic snapshots.
public sealed record WorldMove(int ProtocolVersion, Guid SessionId, Guid Epoch, Guid LeaseId,
    long Sequence, double X, double Y, string Facing, string Movement);
public sealed record PresencePlayer(Guid PlayerId, Guid? TeamId, double X, double Y,
    string Facing, string Movement, long Sequence, DateTimeOffset ServerTimestamp);
public sealed record PresenceSnapshot(int ProtocolVersion, Guid SessionId, Guid Epoch, long Revision,
    string GeometryVersion, Guid PlayerId, Guid LeaseId, IReadOnlyList<PresencePlayer> Players);
public sealed record PresenceEvent(int ProtocolVersion, Guid SessionId, Guid Epoch, long Revision,
    string Kind, PresencePlayer Player, DateTimeOffset ServerTimestamp);
public sealed record PresenceRecovery(int ProtocolVersion, Guid SessionId);
public sealed record PresenceAdmission(Guid SessionId, Guid UserId, Guid? TeamId, bool CanMove);
