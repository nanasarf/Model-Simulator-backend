using SimulationPlatform.Application.World;

namespace SimulationPlatform.Infrastructure.World;

// One process owns all rooms. The lock also orders snapshot fences against mutations.
public sealed class WorldPresenceStore(TimeProvider clock, WorldPresenceBroadcastQueue? broadcasts = null)
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, Room> rooms = [];
    public const int MaxRooms = 128, MaxPlayers = 64, MaxConnections = 4;
    public const double Speed = 170, Radius = 10;
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);
    public sealed record Delivery(PresenceEvent Event, string[] Connections)
    {
        // Internal delivery acknowledgment; never serialized in the v1 wire contracts.
        public Task DispatchCompletion { get; internal set; } = Task.CompletedTask;
    }
    private sealed class Room
    {
        public Guid Epoch = Guid.NewGuid();
        public long Revision;
        public Dictionary<Guid, Actor> Actors = [];
    }
    private sealed class Actor(Guid user, Guid? team, DateTimeOffset now, long ticks)
    {
        public Guid User = user, Lease = Guid.NewGuid();
        public string Controller = "";
        public PresencePlayer Player = new(Guid.NewGuid(), team, 1008, 980, "south", "idle", 0, now);
        public Dictionary<string, long> Connections = [];
        public long AcceptedAt = ticks;
        public long AttemptAt = ticks;
    }
    public (PresenceSnapshot Snapshot, Delivery? Change) Enter(PresenceAdmission admission, string connection)
    {
        lock (gate)
        {
            if (!rooms.TryGetValue(admission.SessionId, out var room))
            {
                if (rooms.Count >= MaxRooms) throw new InvalidOperationException("world.capacity");
                rooms[admission.SessionId] = room = new();
            }
            bool created = !room.Actors.TryGetValue(admission.UserId, out var actor);
            if (created)
            {
                if (room.Actors.Count >= MaxPlayers) throw new InvalidOperationException("world.capacity");
                room.Actors[admission.UserId] = actor = new(admission.UserId, admission.TeamId, clock.GetUtcNow(), clock.GetTimestamp());
            }
            if (!actor!.Connections.ContainsKey(connection) && actor.Connections.Count >= MaxConnections)
                throw new InvalidOperationException("world.connection_limit");
            // Repeated enter is idempotent; a new tab obtains the controlling lease.
            if (!actor.Connections.ContainsKey(connection) || actor.Controller == "")
            {
                actor.Controller = connection; actor.Lease = Guid.NewGuid();
                actor.Player = actor.Player with { Sequence = 0, Movement = "idle", ServerTimestamp = clock.GetUtcNow() };
                actor.AcceptedAt = actor.AttemptAt = clock.GetTimestamp();
            }
            actor.Connections[connection] = clock.GetTimestamp();
            var change = created ? Change(admission.SessionId, room, "joined", actor.Player) : Change(admission.SessionId, room, "updated", actor.Player);
            return (Snapshot(admission.SessionId, room, actor, connection), change);
        }
    }
    public PresenceSnapshot Recover(PresenceAdmission admission, string connection)
    {
        lock (gate)
        {
            var (room, actor) = Require(admission.SessionId, admission.UserId, connection);
            actor.Connections[connection] = clock.GetTimestamp();
            return Snapshot(admission.SessionId, room, actor, connection);
        }
    }
    public Delivery Move(PresenceAdmission admission, string connection, WorldMove move)
    {
        lock (gate)
        {
            var (room, actor) = Require(admission.SessionId, admission.UserId, connection);
            var now = clock.GetTimestamp();
            if (move.SessionId != admission.SessionId) throw new InvalidOperationException("world.session_invalid");
            if (clock.GetElapsedTime(actor.AttemptAt, now).TotalMilliseconds < 90)
                throw new InvalidOperationException("world.rate_limited");
            actor.AttemptAt = now;
            if (!admission.CanMove) throw new InvalidOperationException("world.paused");
            if (move.ProtocolVersion != 1 || move.Epoch != room.Epoch || move.LeaseId != actor.Lease || actor.Controller != connection)
                throw new InvalidOperationException("world.lease_invalid");
            if (move.Sequence <= actor.Player.Sequence || move.Sequence - actor.Player.Sequence > 10000)
                throw new InvalidOperationException("world.sequence_invalid");
            if (!double.IsFinite(move.X) || !double.IsFinite(move.Y) ||
                move.Facing is not ("north" or "south" or "east" or "west") || move.Movement is not ("idle" or "moving"))
                throw new InvalidOperationException("world.movement_invalid");
            var seconds = Math.Min(0.25, clock.GetElapsedTime(actor.AcceptedAt, now).TotalSeconds);
            var dx = move.X - actor.Player.X; var dy = move.Y - actor.Player.Y;
            if (dx * dx + dy * dy > Math.Pow(Speed * seconds, 2)) throw new InvalidOperationException("world.speed_invalid");
            if (!HoneyvilleGeometry.CanTravel(actor.Player.X, actor.Player.Y, move.X, move.Y))
                throw new InvalidOperationException("world.geometry_invalid");
            actor.AcceptedAt = now;
            actor.Connections[connection] = clock.GetTimestamp();
            actor.Player = actor.Player with { X = move.X, Y = move.Y, Facing = move.Facing,
                Movement = move.Movement, Sequence = move.Sequence, ServerTimestamp = clock.GetUtcNow(), TeamId = admission.TeamId };
            return Change(move.SessionId, room, "moved", actor.Player);
        }
    }
    // Smooth only transport jitter for a current controller. Move still performs
    // every rate/lease/sequence/speed/geometry check after this bounded wait.
    public TimeSpan MovementDelay(PresenceAdmission admission, string connection, WorldMove move)
    {
        lock (gate)
        {
            var (room, actor) = Require(admission.SessionId, admission.UserId, connection);
            if (!admission.CanMove || move.ProtocolVersion != 1 || move.Epoch != room.Epoch ||
                move.LeaseId != actor.Lease || actor.Controller != connection || move.Sequence <= actor.Player.Sequence)
                return TimeSpan.Zero;
            var remaining = 90 - clock.GetElapsedTime(actor.AttemptAt, clock.GetTimestamp()).TotalMilliseconds;
            return remaining > 0 ? TimeSpan.FromMilliseconds(Math.Ceiling(remaining) + 1) : TimeSpan.Zero;
        }
    }
    public (Guid Session, Guid User, string Connection)[] Members()
    {
        lock (gate) return rooms.SelectMany(r => r.Value.Actors.SelectMany(a => a.Value.Connections.Keys
            .Select(c => (r.Key, a.Key, c)))).ToArray();
    }
    public Delivery[] Remove(string connection, Guid? session = null)
    {
        lock (gate)
        {
            List<Delivery> changes = [];
            foreach (var pair in rooms.ToArray().Where(r => session is null || r.Key == session))
            {
                foreach (var actor in pair.Value.Actors.Values.ToArray())
                {
                    if (!actor.Connections.Remove(connection)) continue;
                    if (actor.Connections.Count == 0)
                    {
                        pair.Value.Actors.Remove(actor.User);
                        changes.Add(Change(pair.Key, pair.Value, "left", actor.Player));
                    }
                    else if (actor.Controller == connection)
                    {
                        actor.Controller = ""; actor.Lease = Guid.NewGuid(); // Remaining tabs must re-enter for control.
                        actor.Player = actor.Player with { Movement = "idle" };
                        changes.Add(Change(pair.Key, pair.Value, "updated", actor.Player));
                    }
                }
                if (pair.Value.Actors.Count == 0) rooms.Remove(pair.Key);
            }
            return changes.ToArray();
        }
    }
    public Delivery[] Expire()
    {
        lock (gate)
        {
            var stale = rooms.Values.SelectMany(r => r.Actors.Values).SelectMany(a => a.Connections)
                .Where(c => clock.GetElapsedTime(c.Value, clock.GetTimestamp()) > Lifetime).Select(c => c.Key).Distinct().ToArray();
            return stale.SelectMany(c => Remove(c)).ToArray();
        }
    }
    public Delivery[] Reconcile(PresenceAdmission admission)
    {
        lock (gate)
        {
            if (!rooms.TryGetValue(admission.SessionId, out var room) || !room.Actors.TryGetValue(admission.UserId, out var actor)) return [];
            if (actor.Player.TeamId != admission.TeamId)
                return actor.Connections.Keys.ToArray().SelectMany(c => Remove(c, admission.SessionId)).ToArray();
            if (!admission.CanMove && actor.Player.Movement != "idle")
            {
                actor.Player = actor.Player with { Movement = "idle", ServerTimestamp = clock.GetUtcNow() };
                actor.AcceptedAt = clock.GetTimestamp();
                return [Change(admission.SessionId, room, "updated", actor.Player)];
            }
            return [];
        }
    }
    private (Room, Actor) Require(Guid session, Guid user, string connection)
    {
        if (!rooms.TryGetValue(session, out var room) || !room.Actors.TryGetValue(user, out var actor) ||
            !actor.Connections.TryGetValue(connection, out var seen) || clock.GetElapsedTime(seen, clock.GetTimestamp()) > Lifetime)
            throw new InvalidOperationException("world.entry_required");
        return (room, actor);
    }
    private PresenceSnapshot Snapshot(Guid session, Room room, Actor actor, string connection) =>
        new(1, session, room.Epoch, room.Revision, HoneyvilleGeometry.Version, actor.Player.PlayerId,
            actor.Controller == connection ? actor.Lease : Guid.Empty, room.Actors.Values.Select(a => a.Player).OrderBy(p => p.PlayerId).ToArray());
    private Delivery Change(Guid session, Room room, string kind, PresencePlayer player)
    {
        var change = new Delivery(new(1, session, room.Epoch, ++room.Revision, kind, player, clock.GetUtcNow()),
            room.Actors.Values.SelectMany(a => a.Connections.Keys).ToArray());
        broadcasts?.Publish(change);
        return change;
    }
}
