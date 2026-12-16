using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Application.World;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Infrastructure.World;
using SimulationPlatform.Simulations.Core.World;

// Authorization is re-read for every operation; SignalR groups are not an access policy.
public sealed record WorldNavigationRegistration(WorldBinding Binding);

public sealed class WorldPresenceAccess(SessionReadAccess access, PlatformDbContext db, UserManager<ApplicationUser> users,
    WorldNavigationRegistration navigation)
{
    public async Task<PresenceAdmission> Require(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var user = await users.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, ct);
        if (user is null || !user.IsActive) throw new HubException("session.not_found");
        var roles = await users.GetRolesAsync(user);
        var instructor = roles.Contains(PlatformRoles.Instructor) || roles.Contains(PlatformRoles.Administrator);
        if (!instructor && !roles.Contains(PlatformRoles.Student)) throw new HubException("session.not_found");
        var scope = await access.RequireAsync(userId, instructor, sessionId, ct);
        if (scope.Session.Status is not ("Running" or "Paused")) throw new HubException("world.session_inactive");
        var frozen = await db.SessionManifests.AsNoTracking().SingleAsync(x => x.SessionId == sessionId, ct);
        var manifest = JsonSerializer.Deserialize<ScenarioManifest>(frozen.ManifestJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (manifest?.World != navigation.Binding) throw new HubException("world.binding_unsupported");
        // No role/capability/private identity data is advertised to peers in protocol v1.
        return new(sessionId, userId, scope.TeamId, !instructor && scope.Session.Status == "Running");
    }
}

[Authorize]
public sealed class WorldPresenceHub(WorldPresenceStore store, WorldPresenceAccess access, WorldPresenceDelivery delivery,
    WorldPresenceLimiter limiter, PlatformDbContext db, SessionConnectionRegistry connections) : Hub
{
    public override Task OnConnectedAsync()
    {
        limiter.Connect(Context.ConnectionId);
        return base.OnConnectedAsync();
    }
    private Guid UserId => Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.FindFirstValue("sub"), out var id)
        ? id : throw new HubException("authentication.required");
    public Task<PresenceSnapshot> EnterWorld(Guid sessionId) => Execute(sessionId, async admission =>
    {
        // One world per transport; switching sessions explicitly leaves the old world.
        if (store.Members().Any(m => m.Connection == Context.ConnectionId && m.Session != sessionId))
            throw new HubException("world.leave_required");
        var result = store.Enter(admission, Context.ConnectionId);
        // One world target per transport, including after expired/cleaned presence.
        connections.RemoveConnection(Context.ConnectionId);
        connections.Add(UserId, sessionId, Context.ConnectionId);
        if (result.Change is not null) await delivery.Send(result.Change);
        return result.Snapshot;
    });
    public Task<PresenceSnapshot> RecoverWorld(PresenceRecovery request) => Execute(request.SessionId, admission =>
    {
        if (request.ProtocolVersion != 1) throw new HubException("world.protocol_unsupported");
        return Task.FromResult(store.Recover(admission, Context.ConnectionId));
    });
    public Task<PresencePlayer> MoveWorld(WorldMove request) => Execute(request.SessionId, async admission =>
    {
        var delay = store.MovementDelay(admission, Context.ConnectionId, request);
        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, Context.ConnectionAborted);
            admission = await access.Require(UserId, request.SessionId, Context.ConnectionAborted);
        }
        var change = store.Move(admission, Context.ConnectionId, request);
        await delivery.Send(change);
        return change.Event.Player;
    });
    public async Task LeaveWorld(Guid sessionId)
    {
        limiter.Check(Context.ConnectionId);
        connections.Remove(UserId, sessionId, Context.ConnectionId);
        foreach (var change in store.Remove(Context.ConnectionId, sessionId)) await delivery.Send(change);
    }
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        limiter.Disconnect(Context.ConnectionId);
        connections.RemoveConnection(Context.ConnectionId);
        foreach (var change in store.Remove(Context.ConnectionId)) await delivery.Send(change);
        await base.OnDisconnectedAsync(exception);
    }
    private async Task<T> Execute<T>(Guid session, Func<PresenceAdmission, Task<T>> action)
    {
        limiter.Check(Context.ConnectionId);
        try
        {
            await using var fence = await ClassroomCommandLease.ForSessionAsync(db, session, Context.ConnectionAborted);
            return await action(await access.Require(UserId, session, Context.ConnectionAborted));
        }
        catch (SimulationPlatform.Domain.Common.DomainException)
        {
            foreach (var change in store.Remove(Context.ConnectionId, session)) await delivery.Send(change);
            throw new HubException("session.not_found");
        }
        catch (InvalidOperationException error) when (error.Message.StartsWith("world.", StringComparison.Ordinal))
        { throw new HubException(error.Message); }
        catch (HubException)
        {
            foreach (var change in store.Remove(Context.ConnectionId, session)) await delivery.Send(change);
            throw;
        }
    }
}

public sealed class WorldPresenceDelivery(IHubContext<WorldPresenceHub> hub, ILogger<WorldPresenceDelivery> logger,
    WorldPresenceBroadcastQueue queue)
{
    public Task Send(WorldPresenceStore.Delivery change) => change.DispatchCompletion;
    public WorldPresenceBroadcastQueue.Statistics Statistics => queue.ReadStatistics();
    public async Task<bool> Broadcast(WorldPresenceStore.Delivery change, CancellationToken ct)
    {
        try
        {
            await hub.Clients.Clients(change.Connections).SendAsync("WorldPresenceChanged", change.Event, ct);
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { logger.LogWarning("Presence delivery failed ({ErrorType}); clients recover by snapshot", error.GetType().Name); return false; }
    }
}

public sealed class WorldPresenceCleanup(IServiceScopeFactory scopes, WorldPresenceStore store,
    WorldPresenceDelivery delivery, ILogger<WorldPresenceCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken)) await Sweep(stoppingToken);
    }
    public async Task Sweep(CancellationToken ct)
    {
        var stats = delivery.Statistics;
        logger.LogInformation("Presence delivery: Streams={Streams} Pending={Pending} Dropped={Dropped} Dispatched={Dispatched} Failures={Failures}",
            stats.Streams, stats.Pending, stats.Dropped, stats.Dispatched, stats.Failures);
        foreach (var change in store.Expire()) await delivery.Send(change);
        await Parallel.ForEachAsync(store.Members(), new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, async (member, token) =>
        {
            try
            {
                using var scope = scopes.CreateScope();
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                var admission = await scope.ServiceProvider.GetRequiredService<WorldPresenceAccess>().Require(member.User, member.Session, deadline.Token);
                foreach (var change in store.Reconcile(admission)) await delivery.Send(change);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                // Fail closed on access or DB failure. A recovery requires fresh admission.
                logger.LogDebug("Expiring world membership ({ErrorType})", error.GetType().Name);
                foreach (var change in store.Remove(member.Connection, member.Session)) await delivery.Send(change);
            }
        });
    }
}

public sealed class WorldPresenceLimiter(TimeProvider time)
{
    private readonly object gate = new();
    private readonly Dictionary<string, (long At, double Tokens)> connections = [];
    public void Connect(string connection)
    {
        lock (gate)
        {
            if (connections.Count >= 4096) throw new HubException("world.capacity");
            connections[connection] = (time.GetTimestamp(), 20);
        }
    }
    public void Disconnect(string connection) { lock (gate) connections.Remove(connection); }
    public void Check(string connection)
    {
        lock (gate)
        {
            if (!connections.TryGetValue(connection, out var state)) throw new HubException("world.connection_required");
            var now = time.GetTimestamp();
            var tokens = Math.Min(20, state.Tokens + time.GetElapsedTime(state.At, now).TotalSeconds * 15);
            connections[connection] = (now, Math.Max(0, tokens - 1));
            if (tokens < 1) throw new HubException("world.rate_limited");
        }
    }
}
