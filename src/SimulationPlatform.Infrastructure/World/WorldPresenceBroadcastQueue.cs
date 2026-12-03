using System.Threading.Channels;

namespace SimulationPlatform.Infrastructure.World;

// Publish is called synchronously under WorldPresenceStore's mutation lock. Each
// epoch has one reader; network sends never hold that lock or a DB transaction.
public sealed class WorldPresenceBroadcastQueue(TimeProvider time,
    Func<WorldPresenceStore.Delivery, CancellationToken, Task<bool>> send) : IAsyncDisposable, IDisposable
{
    public const int Capacity = 128, MaxStreams = 256;
    public static readonly TimeSpan MaxQueueAge = TimeSpan.FromSeconds(1);
    private readonly object gate = new();
    private readonly Dictionary<(Guid Session, Guid Epoch), Stream> streams = [];
    private readonly CancellationTokenSource stopping = new();
    private bool disposed;
    private Task? shutdown;
    private long pending, dropped, dispatched, failures;
    private sealed record Item(WorldPresenceStore.Delivery Change, TaskCompletionSource Completion, long QueuedAt);
    private sealed class Stream
    {
        public readonly Channel<Item> Channel = System.Threading.Channels.Channel.CreateBounded<Item>(
            new BoundedChannelOptions(Capacity) { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
        public Task Worker = Task.CompletedTask;
    }
    public sealed record Statistics(int Streams, long Pending, long Dropped, long Dispatched, long Failures);
    public Statistics ReadStatistics()
    {
        lock (gate) return new(streams.Count, Interlocked.Read(ref pending), Interlocked.Read(ref dropped),
            Interlocked.Read(ref dispatched), Interlocked.Read(ref failures));
    }

    public void Publish(WorldPresenceStore.Delivery change)
    {
        lock (gate)
        {
            var key = (change.Event.SessionId, change.Event.Epoch);
            // Last departure closes the epoch even though nobody receives that event.
            if (change.Connections.Length == 0)
            {
                if (streams.TryGetValue(key, out var ending)) ending.Channel.Writer.TryComplete();
                return;
            }
            if (disposed) { Interlocked.Increment(ref dropped); return; }
            if (!streams.TryGetValue(key, out var stream))
            {
                if (streams.Count >= MaxStreams) { Interlocked.Increment(ref dropped); return; }
                stream = new Stream(); streams.Add(key, stream);
                var captured = stream;
                stream.Worker = Task.Run(() => Drain(key, captured));
            }
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            change.DispatchCompletion = completion.Task;
            Interlocked.Increment(ref pending);
            if (!stream.Channel.Writer.TryWrite(new(change, completion, time.GetTimestamp())))
            {
                Interlocked.Decrement(ref pending); Interlocked.Increment(ref dropped);
                completion.TrySetResult(); // Mutation remains authoritative; the missing revision is NOT renumbered.
            }
        }
    }

    private async Task Drain((Guid Session, Guid Epoch) key, Stream stream)
    {
        try
        {
            await foreach (var item in stream.Channel.Reader.ReadAllAsync(stopping.Token).ConfigureAwait(false))
            {
                Interlocked.Decrement(ref pending);
                try
                {
                    if (time.GetElapsedTime(item.QueuedAt) > MaxQueueAge) Interlocked.Increment(ref dropped);
                    else
                    {
                        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
                        deadline.CancelAfter(TimeSpan.FromSeconds(1));
                        if (await send(item.Change, deadline.Token).ConfigureAwait(false)) Interlocked.Increment(ref dispatched);
                        else Interlocked.Increment(ref failures);
                    }
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                { Interlocked.Increment(ref failures); }
                finally { item.Completion.TrySetResult(); }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
        finally
        {
            while (stream.Channel.Reader.TryRead(out var abandoned))
            {
                Interlocked.Decrement(ref pending); Interlocked.Increment(ref dropped);
                abandoned.Completion.TrySetResult();
            }
            lock (gate) streams.Remove(key);
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (shutdown is not null) return new(shutdown);
            disposed = true;
            foreach (var stream in streams.Values) stream.Channel.Writer.TryComplete();
            stopping.Cancel();
            shutdown = FinishShutdown(streams.Values.Select(s => s.Worker).ToArray());
            return new(shutdown);
        }
    }
    private async Task FinishShutdown(Task[] workers)
    {
        await Task.WhenAll(workers).ConfigureAwait(false);
        stopping.Dispose();
    }
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}
