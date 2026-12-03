using System.Text.Json;
using SimulationPlatform.Application.World;
using SimulationPlatform.Infrastructure.World;

namespace Tests.Unit;

public sealed class WorldPresenceTests
{
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(ticks);
        public void Advance(double seconds) => ticks += (long)(seconds * TimeSpan.TicksPerSecond);
    }
    private static PresenceAdmission Admission(Guid? session = null) => new(session ?? Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true);
    private static WorldMove Move(PresenceSnapshot snapshot, long sequence = 1, double x = 1018, double y = 980) =>
        new(1, snapshot.SessionId, snapshot.Epoch, snapshot.LeaseId, sequence, x, y, "east", "moving");

    [Fact]
    public void Account_has_one_player_with_multiple_tabs_and_exclusive_control()
    {
        var clock = new Clock(); var store = new WorldPresenceStore(clock); var who = Admission();
        var first = store.Enter(who, "a").Snapshot; var second = store.Enter(who, "b").Snapshot;
        Assert.Equal(first.PlayerId, second.PlayerId); Assert.NotEqual(first.LeaseId, second.LeaseId);
        Assert.Equal(Guid.Empty, store.Recover(who, "a").LeaseId);
        clock.Advance(.1);
        Assert.Throws<InvalidOperationException>(() => store.Move(who, "a", Move(first)));
        clock.Advance(.1); store.Move(who, "b", Move(second));
        Assert.Empty(store.Remove("a"));
        Assert.Single(store.Recover(who, "b").Players);
        Assert.Single(store.Remove("b")); Assert.Empty(store.Members());
    }
    [Fact]
    public void Jitter_delay_preserves_strict_store_throttle_and_does_not_defer_stale_leases()
    {
        var clock = new Clock(); var store = new WorldPresenceStore(clock); var who = Admission(); var snapshot = store.Enter(who, "a").Snapshot;
        clock.Advance(.1); store.Move(who, "a", Move(snapshot)); clock.Advance(.05);
        var next = Move(snapshot, 2, 1020);
        Assert.InRange(store.MovementDelay(who, "a", next).TotalMilliseconds, 40, 42);
        Assert.Throws<InvalidOperationException>(() => store.Move(who, "a", next));
        clock.Advance(.042); Assert.Equal(2, store.Move(who, "a", next).Event.Player.Sequence);
        Assert.Equal(TimeSpan.Zero, store.MovementDelay(who, "a", next));
        Assert.Equal(TimeSpan.Zero, store.MovementDelay(who, "a", next with { Sequence = 3, LeaseId = Guid.NewGuid() }));
    }

    [Fact]
    public void Sequence_rate_epoch_and_speed_are_validated_without_state_corruption()
    {
        var clock = new Clock(); var store = new WorldPresenceStore(clock); var who = Admission(); var snap = store.Enter(who, "a").Snapshot;
        clock.Advance(.1); store.Move(who, "a", Move(snap));
        Assert.Throws<InvalidOperationException>(() => store.Move(who, "a", Move(snap, 2)));
        clock.Advance(.1); Assert.Throws<InvalidOperationException>(() => store.Move(who, "a", Move(snap)));
        clock.Advance(.1); Assert.Throws<InvalidOperationException>(() => store.Move(who, "a", Move(snap, 2, 1500)));
        clock.Advance(.1); Assert.Throws<InvalidOperationException>(() => store.Move(who, "a", Move(snap, 2) with { Epoch = Guid.NewGuid() }));
        var player = Assert.Single(store.Recover(who, "a").Players); Assert.Equal(1, player.Sequence); Assert.Equal(1018, player.X);
    }
    [Theory]
    [InlineData(double.NaN, 980)] [InlineData(double.PositiveInfinity, 980)]
    [InlineData(0, 980)] [InlineData(2048, 980)]
    public void Invalid_coordinates_rejected(double x, double y)
    {
        var clock = new Clock(); var store = new WorldPresenceStore(clock); var who = Admission(); var snap = store.Enter(who, "a").Snapshot;
        clock.Advance(1); Assert.Throws<InvalidOperationException>(() => store.Move(who, "a", Move(snap, 1, x, y)));
    }
    [Fact]
    public void Swept_collision_spawn_and_boundaries_match_navigation_resource()
    {
        Assert.True(HoneyvilleGeometry.CanTravel(1008, 980, 1008, 980));
        Assert.False(HoneyvilleGeometry.CanTravel(768, 470, 768, 670));
        Assert.False(HoneyvilleGeometry.CanTravel(42, 42, 41, 42));
        Assert.False(HoneyvilleGeometry.CanTravel(2006, 1494, 2007, 1494));
        Assert.Equal(64, HoneyvilleGeometry.Version.Length);
    }
    [Fact]
    public void Recovery_is_fenced_and_expiry_or_last_disconnect_changes_epoch()
    {
        var clock = new Clock(); var store = new WorldPresenceStore(clock); var who = Admission(); var first = store.Enter(who, "a").Snapshot;
        clock.Advance(.1); var delta = store.Move(who, "a", Move(first));
        var recover = store.Recover(who, "a"); Assert.Equal(delta.Event.Revision, recover.Revision);
        Assert.Equal(delta.Event.Player, Assert.Single(recover.Players));
        clock.Advance(31); Assert.Single(store.Expire()); Assert.Empty(store.Members());
        var second = store.Enter(who, "new").Snapshot; Assert.NotEqual(first.Epoch, second.Epoch);
        Assert.Equal(1008, Assert.Single(second.Players).X);
        var json = JsonSerializer.Serialize(recover, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(recover.PlayerId, JsonSerializer.Deserialize<PresenceSnapshot>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.PlayerId);
        Assert.DoesNotContain(who.UserId.ToString(), json);
    }
    [Fact]
    public void Rooms_are_isolated_and_paused_movement_rejected()
    {
        var clock = new Clock(); var store = new WorldPresenceStore(clock); var a = Admission(); var b = Admission();
        var snap = store.Enter(a, "a").Snapshot; store.Enter(b, "b");
        Assert.Single(store.Recover(a, "a").Players);
        Assert.Throws<InvalidOperationException>(() => store.Recover(b, "a"));
        clock.Advance(.1); Assert.Throws<InvalidOperationException>(() => store.Move(a with { CanMove = false }, "a", Move(snap)));
        var departed = Assert.Single(store.Remove("a")); Assert.DoesNotContain("b", departed.Connections);
        Assert.Single(store.Recover(b, "b").Players);
    }
    [Fact]
    public void Concurrent_players_produce_unique_contiguous_revisions_and_bounded_connections()
    {
        var clock = new Clock(); var store = new WorldPresenceStore(clock); var session = Guid.NewGuid();
        var actors = Enumerable.Range(0, 30).Select(_ => Admission(session)).ToArray();
        var snapshots = actors.Select((a, i) => store.Enter(a, i.ToString()).Snapshot).ToArray();
        clock.Advance(.1);
        var revisions = new System.Collections.Concurrent.ConcurrentBag<long>();
        Parallel.For(0, 30, i => revisions.Add(store.Move(actors[i], i.ToString(), Move(snapshots[i])).Event.Revision));
        Assert.Equal(Enumerable.Range(31, 30).Select(x => (long)x), revisions.Order());
        Assert.Equal(30, store.Recover(actors[0], "0").Players.Count);
        for (var i = 1; i < 4; i++) store.Enter(actors[0], "tab" + i);
        Assert.Throws<InvalidOperationException>(() => store.Enter(actors[0], "tab4"));
    }
    [Fact]
    public void Idle_expiry_is_bounded_and_team_changes_invalidate_old_admission()
    {
        var clock = new Clock(); var store = new WorldPresenceStore(clock); var actor = Admission();
        store.Enter(actor, "a"); store.Enter(actor, "b");
        Assert.Single(store.Reconcile(actor with { TeamId = Guid.NewGuid() }));
        Assert.Empty(store.Members());
        for (var i = 0; i < WorldPresenceStore.MaxRooms; i++) store.Enter(Admission(), i.ToString());
        Assert.Throws<InvalidOperationException>(() => store.Enter(Admission(), "overflow"));
        clock.Advance(31); store.Expire(); Assert.Empty(store.Members());
        store.Enter(Admission(), "fresh");
    }
}
