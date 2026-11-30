using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using SimulationPlatform.Application.Abstractions;
using Tests.Integration;

namespace Tests.Integration;
public sealed class RuntimeRealtimeIsolationTests(ClassroomDatabase database) : IClassFixture<ClassroomDatabase>
{
    [Fact]
    public async Task SignalR_factory_selects_the_shared_registry_constructor()
    {
        await using var scope = await database.CreateScope();
        var registry = new SessionConnectionRegistry();
        using var services = new ServiceCollection().AddSingleton(scope.Platform).AddSingleton(registry).BuildServiceProvider();
        var factory = ActivatorUtilities.CreateFactory(typeof(SessionHub), Type.EmptyTypes);
        var hub = Assert.IsType<SessionHub>(factory(services, []));
        var ids = await scope.BuildTwoTeamSession();
        hub.Context = new Caller(ids.Students[0], "Student");
        hub.Groups = new RecordingGroups();
        await hub.JoinSession(ids.Session);
        Assert.Contains("security-connection", registry.RemoveFromSession(ids.Students[0], ids.Session));
    }

    [Fact]
    public async Task Student_hub_join_requires_participation_and_cannot_select_a_private_group()
    {
        await using var scope = await database.CreateScope(); var ids = await scope.BuildTwoTeamSession();
        var groups = new RecordingGroups(); var hub = new SessionHub(scope.Platform) { Context = new Caller(ids.Students[0], "Student"), Groups = groups };
        await hub.JoinSession(ids.Session); Assert.Equal(new[] { $"session:{ids.Session}" }, groups.Joined);
        await Assert.ThrowsAsync<HubException>(() => hub.JoinSession(Guid.NewGuid()));
        var nonmember = new SessionHub(scope.Platform) { Context = new Caller(Guid.NewGuid(), "Student"), Groups = new RecordingGroups() };
        await Assert.ThrowsAsync<HubException>(() => nonmember.JoinSession(ids.Session));
        var simulationOnly = new SessionHub(scope.Platform) { Context = new Caller(ids.Students[0], "GOVERNMENT"), Groups = new RecordingGroups() };
        await Assert.ThrowsAsync<HubException>(() => simulationOnly.JoinSession(ids.Session));
        await hub.LeaveSession(ids.Session); Assert.Equal(new[] { $"session:{ids.Session}" }, groups.Left);
    }
    [Fact]
    public async Task Realtime_publisher_never_broadcasts_private_payloads_even_for_unknown_event_types()
    {
        var context = new RecordingHub(); var publisher = new SignalRIntegrationEventPublisher(context); var session = Guid.NewGuid();
        await publisher.PublishAsync(Guid.NewGuid(),"UnreleasedShock",JsonSerializer.Serialize(new { sessionId=session,teamId=Guid.NewGuid(),userId=Guid.NewGuid(),secret="PRIVATE_DECISION",shock="FUTURE_SHOCK",seed=12345 }),default);
        Assert.Equal($"session:{session}",context.LastGroup); Assert.Equal("SessionStateChanged",context.Proxy.Method);
        var serialized = JsonSerializer.Serialize(context.Proxy.Arguments); Assert.DoesNotContain("PRIVATE_DECISION",serialized);Assert.DoesNotContain("FUTURE_SHOCK",serialized);Assert.DoesNotContain("seed",serialized);Assert.DoesNotContain("teamId",serialized);Assert.DoesNotContain("userId",serialized);Assert.Contains(session.ToString(),serialized);
    }
    private sealed class Caller(Guid id,string role) : HubCallerContext
    {
        public override string ConnectionId => "security-connection"; public override string? UserIdentifier => id.ToString();
        public override ClaimsPrincipal User => new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier,id.ToString()),new Claim(ClaimTypes.Role,role) },"signed-jwt-test"));
        public override IDictionary<object,object?> Items { get; } = new Dictionary<object,object?>();public override IFeatureCollection Features { get; } = new FeatureCollection();public override CancellationToken ConnectionAborted => default;public override void Abort() { }
    }
    private sealed class RecordingGroups : IGroupManager
    {
        public List<string> Joined {get;}=[];public List<string> Left {get;}=[];
        public Task AddToGroupAsync(string connectionId,string groupName,CancellationToken ct=default){Joined.Add(groupName);return Task.CompletedTask;}
        public Task RemoveFromGroupAsync(string connectionId,string groupName,CancellationToken ct=default){Left.Add(groupName);return Task.CompletedTask;}
    }
    private sealed class RecordingProxy : IClientProxy
    {
        public string? Method; public object?[] Arguments=[];
        public Task SendCoreAsync(string method,object?[] args,CancellationToken ct=default){Method=method;Arguments=args;return Task.CompletedTask;}
    }
    private sealed class RecordingHub : IHubContext<SessionHub>, IHubClients
    {
        public RecordingProxy Proxy {get;}=new();public string? LastGroup; IHubClients IHubContext<SessionHub>.Clients=>this;IGroupManager IHubContext<SessionHub>.Groups {get;}=new RecordingGroups();public IClientProxy All=>Proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> ids)=>Proxy;public IClientProxy Client(string id)=>Proxy;public IClientProxy Clients(IReadOnlyList<string> ids)=>Proxy;public IClientProxy Group(string group){LastGroup=group;return Proxy;}public IClientProxy GroupExcept(string group,IReadOnlyList<string> ids)=>Proxy;public IClientProxy Groups(IReadOnlyList<string> names)=>Proxy;public IClientProxy User(string id)=>Proxy;public IClientProxy Users(IReadOnlyList<string> ids)=>Proxy;
    }
}
