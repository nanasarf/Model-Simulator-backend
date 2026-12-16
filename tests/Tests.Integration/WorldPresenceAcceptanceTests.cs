using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.World;

namespace Tests.Integration;

public sealed partial class WorldFoundationAcceptanceTests
{
    [Fact]
    public async Task Presence_wire_protocol_authorizes_isolates_recovers_and_tracks_lifecycle()
    {
        await using var seed = await database.CreateScope();
        using var factory = new RealJwtApiFactory(database.ConnectionString);
        var ids = await Market(seed, factory);
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/hubs/world/negotiate?negotiateVersion=1", null)).StatusCode);
        using var firstHttp = await Client(factory, ids.Students[0]);
        using var secondHttp = await Client(factory, ids.Students[1]);
        await using var first = await PresenceWire.Connect(factory, firstHttp);
        await using var second = await PresenceWire.Connect(factory, secondHttp);
        var one = await first.Call("EnterWorld", ids.Session);
        Assert.Single(one.GetProperty("players").EnumerateArray());
        var two = await second.Call("EnterWorld", ids.Session);
        Assert.Equal(2, two.GetProperty("players").GetArrayLength());
        Assert.DoesNotContain(ids.Students[0].ToString(), two.GetRawText());
        var recovered = await first.Call("RecoverWorld", new { protocolVersion = 1, sessionId = ids.Session });
        Assert.Equal(two.GetProperty("revision").GetInt64(), recovered.GetProperty("revision").GetInt64());
        Assert.Equal(2, recovered.GetProperty("players").GetArrayLength());
        await Task.Delay(110);
        var movement = new { protocolVersion = 1, sessionId = ids.Session, epoch = one.GetProperty("epoch").GetGuid(),
            leaseId = one.GetProperty("leaseId").GetGuid(), sequence = 1, x = 1018, y = 980, facing = "east", movement = "moving" };
        var accepted = await first.Call("MoveWorld", movement);
        Assert.Equal(1018, accepted.GetProperty("x").GetDouble());
        await Task.Delay(110);
        Assert.Contains("sequence_invalid", await first.Error("MoveWorld", movement));
        await seed.Platform.Sessions.Where(x => x.Id == ids.Session).ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, "Paused"));
        await Task.Delay(110);
        Assert.Contains("paused", await first.Error("MoveWorld", movement with { sequence = 2 }));
        await seed.Platform.Sessions.Where(x => x.Id == ids.Session).ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, "Running"));
        await Task.Delay(110);
        await first.Call("MoveWorld", movement with { sequence = 2 });
        using var outsiderHttp = await Client(factory, await seed.AddUser(PlatformRoles.Student));
        await using var outsider = await PresenceWire.Connect(factory, outsiderHttp);
        Assert.Contains("not_found", await outsider.Error("EnterWorld", ids.Session));
        Assert.Contains("not_found", await first.Error("RecoverWorld", new { protocolVersion = 1, sessionId = Guid.NewGuid() }));
        await seed.Platform.Participants.Where(x => x.SessionId == ids.Session && x.UserId == ids.Students[0])
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, "Removed"));
        Assert.Contains("not_found", await first.Error("RecoverWorld", new { protocolVersion = 1, sessionId = ids.Session }));
        var remaining = await second.Call("RecoverWorld", new { protocolVersion = 1, sessionId = ids.Session });
        Assert.Single(remaining.GetProperty("players").EnumerateArray());
        await seed.Platform.Sessions.Where(x => x.Id == ids.Session).ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, "Completed"));
        using (var services = factory.Services.CreateScope())
        {
            var cleanup = new WorldPresenceCleanup(factory.Services.GetRequiredService<IServiceScopeFactory>(),
                factory.Services.GetRequiredService<WorldPresenceStore>(), factory.Services.GetRequiredService<WorldPresenceDelivery>(),
                services.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<WorldPresenceCleanup>>());
            await cleanup.Sweep(default);
        }
        Assert.Empty(factory.Services.GetRequiredService<WorldPresenceStore>().Members());
        Assert.Contains("session_inactive", await second.Error("EnterWorld", ids.Session));
    }

    [Fact]
    public async Task Presence_requires_explicit_supported_binding_and_current_identity_roles()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var unbound = await Market(seed, factory, false);
        using var client = await Client(factory, unbound.Students[0]); await using var wire = await PresenceWire.Connect(factory, client);
        Assert.Contains("binding_unsupported", await wire.Error("EnterWorld", unbound.Session));
        Assert.Empty(factory.Services.GetRequiredService<WorldPresenceStore>().Members());
        var bound = await Market(seed, factory);
        using var authorized = await Client(factory, bound.Students[0]); await using var player = await PresenceWire.Connect(factory, authorized);
        await player.Call("EnterWorld", bound.Session);
        using var services = factory.Services.CreateScope();
        var users = services.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(bound.Students[0].ToString()))!;
        user.Email = user.UserName; // The low-level fixture omits email; UserManager requires it on update.
        var removed = await users.RemoveFromRoleAsync(user, PlatformRoles.Student);
        Assert.True(removed.Succeeded, string.Join(",", removed.Errors.Select(x => x.Description)));
        Assert.Contains("not_found", await player.Error("RecoverWorld", new { protocolVersion = 1, sessionId = bound.Session }));
    }

    [Fact]
    public async Task Presence_disconnect_reconnect_and_explicit_exit_preserve_session_membership()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var ids = await Market(seed, factory); using var client = await Client(factory, ids.Students[0]);
        var first = await PresenceWire.Connect(factory, client); var initial = await first.Call("EnterWorld", ids.Session);
        await using var tab = await PresenceWire.Connect(factory, client); var same = await tab.Call("EnterWorld", ids.Session);
        Assert.Equal(initial.GetProperty("playerId").GetGuid(), same.GetProperty("playerId").GetGuid());
        await first.DisposeAsync();
        var store = factory.Services.GetRequiredService<WorldPresenceStore>();
        for (var i = 0; i < 80 && store.Members().Length != 1; i++) await Task.Delay(25);
        Assert.Single(store.Members());
        await tab.Call("LeaveWorld", ids.Session); Assert.Empty(store.Members());
        var reentered = await tab.Call("EnterWorld", ids.Session);
        Assert.NotEqual(initial.GetProperty("epoch").GetGuid(), reentered.GetProperty("epoch").GetGuid());
        Assert.Equal("Active", await seed.Platform.Participants.Where(x => x.UserId == ids.Students[0] && x.SessionId == ids.Session).Select(x => x.Status).SingleAsync());
        await tab.Call("LeaveWorld", ids.Session);
    }

    // Actual SignalR JSON handshake/invocations over TestServer WebSockets, no client dependency.
    private sealed class PresenceWire(WebSocket socket) : IAsyncDisposable
    {
        private readonly Queue<JsonElement> frames = [];
        private string pending = "";
        private int sequence;
        public static async Task<PresenceWire> Connect(RealJwtApiFactory factory, HttpClient authenticated, string route = "/hubs/world")
        {
            var client = factory.Server.CreateWebSocketClient();
            client.ConfigureRequest = request => request.Headers.Authorization = authenticated.DefaultRequestHeaders.Authorization!.ToString();
            var socket = await client.ConnectAsync(new Uri("ws://localhost" + route), default);
            var wire = new PresenceWire(socket);
            await wire.Send(new { protocol = "json", version = 1 });
            var handshake = await wire.Read(); Assert.False(handshake.TryGetProperty("error", out _));
            return wire;
        }
        private async Task Send(object value)
        {
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + '\u001e');
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, default);
        }
        private async Task<JsonElement> Read()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (frames.Count == 0)
            {
                var bytes = new byte[32768]; var read = await socket.ReceiveAsync(bytes, timeout.Token);
                if (read.MessageType == WebSocketMessageType.Close) throw new InvalidOperationException("Socket closed");
                pending += Encoding.UTF8.GetString(bytes, 0, read.Count);
                int boundary;
                while ((boundary = pending.IndexOf('\u001e')) >= 0)
                {
                    frames.Enqueue(JsonSerializer.Deserialize<JsonElement>(pending[..boundary])); pending = pending[(boundary + 1)..];
                }
            }
            return frames.Dequeue();
        }
        private async Task<JsonElement> Invoke(string target, object argument)
        {
            var id = (++sequence).ToString(); await Send(new { type = 1, invocationId = id, target, arguments = new[] { argument } });
            for (var count = 0; count < 100; count++)
            {
                var frame = await Read();
                if (frame.TryGetProperty("type", out var type) && type.GetInt32() == 3 && frame.GetProperty("invocationId").GetString() == id) return frame;
            }
            throw new InvalidOperationException("Completion missing");
        }
        public async Task<JsonElement> Event(string target)
        {
            for (var i = 0; i < 100; i++)
            {
                var frame = await Read();
                if (frame.TryGetProperty("target", out var name) && name.GetString() == target) return frame.GetProperty("arguments")[0];
            }
            throw new InvalidOperationException("Expected event missing: " + target);
        }
        public async Task<JsonElement> Call(string target, object argument)
        {
            var frame = await Invoke(target, argument); Assert.False(frame.TryGetProperty("error", out _), frame.ToString());
            return frame.TryGetProperty("result", out var result) ? result : default;
        }
        public async Task<string> Error(string target, object argument) => (await Invoke(target, argument)).GetProperty("error").GetString()!;
        public ValueTask DisposeAsync() { socket.Dispose(); return ValueTask.CompletedTask; }
    }
}
