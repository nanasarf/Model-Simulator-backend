using System.Collections.Concurrent;
using SimulationPlatform.Application.World;
using SimulationPlatform.Infrastructure.World;

namespace Tests.Unit;

public sealed class WorldPresenceBroadcastQueueTests
{
    private static WorldPresenceStore.Delivery Change(Guid session, Guid epoch, long revision, bool empty = false) =>
        new(new(1, session, epoch, revision, "moved", new(Guid.NewGuid(), null, 1008, 980, "east", "moving", revision,
            DateTimeOffset.UtcNow), DateTimeOffset.UtcNow), empty ? [] : ["connection"]);

    [Fact]
    public async Task Concurrent_mutations_are_dispatched_in_revision_order_and_snapshots_remain_authoritative()
    {
        var observed = new List<long>();
        await using var queue = new WorldPresenceBroadcastQueue(TimeProvider.System, async (change, ct) =>
        { await Task.Delay((int)(change.Event.Revision % 3), ct); observed.Add(change.Event.Revision); return true; });
        var store = new WorldPresenceStore(TimeProvider.System, queue);
        var session = Guid.NewGuid();
        var players = Enumerable.Range(0, 20).Select(i => (Who: new PresenceAdmission(session, Guid.NewGuid(), null, true), Connection: i.ToString())).ToArray();
        var entries = players.Select(p => store.Enter(p.Who, p.Connection)).ToArray();
        await Task.WhenAll(entries.Select(e => e.Change!.DispatchCompletion));
        await Task.Delay(110);
        var changes = await Task.WhenAll(players.Select((p, i) => Task.Run(() => store.Move(p.Who, p.Connection,
            new(1, session, entries[i].Snapshot.Epoch, entries[i].Snapshot.LeaseId, 1, 1010, 980, "east", "moving")))));
        var fence = store.Recover(players[0].Who, players[0].Connection);
        Assert.Equal(40, fence.Revision); Assert.All(fence.Players, p => Assert.Equal(1010, p.X));
        await Task.WhenAll(changes.Select(c => c.DispatchCompletion));
        Assert.Equal(Enumerable.Range(1, 40).Select(i => (long)i), observed);
        foreach (var player in players) store.Remove(player.Connection);
        await Eventually(() => queue.ReadStatistics().Streams == 0);
        Assert.Equal(0, queue.ReadStatistics().Pending);
    }

    [Fact]
    public async Task Slow_session_does_not_block_another_and_queue_overflow_exposes_a_revision_gap()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockedSession = Guid.NewGuid(); var other = Guid.NewGuid(); var epoch = Guid.NewGuid();
        var seen = new ConcurrentQueue<long>();
        await using var queue = new WorldPresenceBroadcastQueue(TimeProvider.System, async (change, ct) =>
        {
            if (change.Event.SessionId == blockedSession && change.Event.Revision == 1) { entered.SetResult(); await release.Task.WaitAsync(ct); }
            if (change.Event.SessionId == blockedSession) seen.Enqueue(change.Event.Revision);
            return true;
        });
        var first = Change(blockedSession, epoch, 1); queue.Publish(first); await entered.Task;
        var pending = Enumerable.Range(2, WorldPresenceBroadcastQueue.Capacity + 16).Select(i => Change(blockedSession, epoch, i)).ToArray();
        foreach (var change in pending) queue.Publish(change);
        Assert.Equal(WorldPresenceBroadcastQueue.Capacity, queue.ReadStatistics().Pending);
        Assert.Equal(16, queue.ReadStatistics().Dropped);
        var independent = Change(other, Guid.NewGuid(), 1); queue.Publish(independent);
        await independent.DispatchCompletion.WaitAsync(TimeSpan.FromSeconds(1));
        release.SetResult(); await Task.WhenAll(pending.Select(p => p.DispatchCompletion)); await first.DispatchCompletion;
        var later = Change(blockedSession, epoch, 146); queue.Publish(later); await later.DispatchCompletion;
        Assert.Equal(146, seen.Last()); Assert.DoesNotContain(130L, seen); // Not renumbered as contiguous.
        queue.Publish(Change(blockedSession, epoch, 147, true));
    }

    [Fact]
    public async Task Old_backlog_is_skipped_without_hiding_missing_revisions()
    {
        var clock = new Clock(); var session = Guid.NewGuid(); var epoch = Guid.NewGuid();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var seen = new List<long>();
        await using var queue = new WorldPresenceBroadcastQueue(clock, async (change, ct) =>
        {
            if (change.Event.Revision == 1) { entered.SetResult(); await release.Task.WaitAsync(ct); }
            seen.Add(change.Event.Revision); return true;
        });
        var first = Change(session, epoch, 1); queue.Publish(first); await entered.Task;
        var old = Change(session, epoch, 2); queue.Publish(old);
        clock.Advance(); release.SetResult(); await first.DispatchCompletion; await old.DispatchCompletion;
        var next = Change(session, epoch, 3); queue.Publish(next); await next.DispatchCompletion;
        Assert.Equal(new long[] { 1, 3 }, seen); Assert.Equal(1, queue.ReadStatistics().Dropped);
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref ticks);
        public void Advance() => Interlocked.Add(ref ticks, TimeSpan.TicksPerSecond * 2);
    }

    [Fact]
    public async Task Failed_send_and_shutdown_complete_receipts_and_release_all_streams()
    {
        var queue = new WorldPresenceBroadcastQueue(TimeProvider.System, async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return true; });
        var changes = Enumerable.Range(0, WorldPresenceBroadcastQueue.MaxStreams + 1)
            .Select(_ => Change(Guid.NewGuid(), Guid.NewGuid(), 1)).ToArray();
        foreach (var change in changes) queue.Publish(change);
        Assert.True(queue.ReadStatistics().Streams <= WorldPresenceBroadcastQueue.MaxStreams);
        Assert.True(queue.ReadStatistics().Dropped >= 1);
        await queue.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
        await Task.WhenAll(changes.Select(c => c.DispatchCompletion));
        Assert.Equal(0, queue.ReadStatistics().Streams); Assert.Equal(0, queue.ReadStatistics().Pending);
    }

    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }
}
