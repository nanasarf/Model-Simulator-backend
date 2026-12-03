using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;

namespace Tests.Integration;

public sealed partial class WorldFoundationAcceptanceTests
{
    [Fact]
    public async Task Thirty_independent_students_join_confirm_and_become_ready_without_client_retries()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2);
        using var scope = factory.Services.CreateScope();
        var workflow = scope.ServiceProvider.GetRequiredService<IClassroomWorkflow>();
        var session = await workflow.CreateSessionAsync(lab.Instructor, lab.Classroom, lab.Scenario, 12, default);
        var teams = new List<Guid>();
        for (var i = 0; i < 15; i++) teams.Add(await workflow.CreateTeamAsync(lab.Instructor, session, "Thirty pair " + i, default));
        using var owner = await Client(factory, lab.Instructor);
        var clients = new List<HttpClient>();
        try
        {
            for (var i = 0; i < 30; i++)
            {
                var id = await seed.AddUser(PlatformRoles.Student);
                await workflow.EnrollAsync(lab.Instructor, lab.Classroom, id, default);
                clients.Add(await Client(factory, id));
            }
            Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/v1/sessions/{session}/open", null)).StatusCode);
            var root = $"/api/v1/sessions/{session}";
            Assert.All(await Task.WhenAll(clients.Select(c => c.PostAsync(root + "/join", null))), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            Assert.All(await Task.WhenAll(clients.Select((c, i) => c.PutAsJsonAsync(root + "/participants/me/team", new { teamId = teams[i / 2] }))), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            Assert.All(await Task.WhenAll(clients.Select((c, i) => c.PutAsJsonAsync(root + "/participants/me/role", new { roleCode = i % 2 == 0 ? "BUYER" : "SELLER" }))), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            Assert.All(await Task.WhenAll(clients.Select(c => c.PutAsJsonAsync(root + "/participants/me/readiness", new { ready = true }))), r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
            Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync(root + "/commands/start", null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync(root + "/commands/advance-phase", new { targetPhase = "Decision" })).StatusCode);
            var market = $"/api/v1/economics/competitive-market/sessions/{session}";
            var workspaces = await Task.WhenAll(clients.Select(c => c.GetFromJsonAsync<MarketWorkspace>(market + "/workspace")));
            async Task<HttpResponseMessage> Confirm(int i)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, root + "/actions");
                request.Headers.Add("Idempotency-Key", "thirty-confirm-" + i);
                request.Content = JsonContent.Create(new { teamId = teams[i / 2], roleAssignmentId = workspaces[i]!.Roles[0].AssignmentId,
                    actionCode = workspaces[i]!.Actions[0].Code, payload = new { price = i % 2 == 0 ? 80 : 20, quantity = 1 },
                    expectedRound = 1, expectedPhase = "Decision", expectedSlotGeneration = 0 });
                return await clients[i].SendAsync(request);
            }
            var accepted = await Task.WhenAll(Enumerable.Range(0, 30).Select(Confirm));
            Assert.All(accepted, r => Assert.Equal(HttpStatusCode.Accepted, r.StatusCode));
            var ids = await Task.WhenAll(accepted.Select(async r => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid()));
            var retries = await Task.WhenAll(Enumerable.Range(0, 30).Select(Confirm));
            for (var i = 0; i < 30; i++) Assert.Equal(ids[i], (await retries[i].Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
            Assert.All(await Task.WhenAll(clients.Select(c => c.PutAsJsonAsync(root + "/rounds/current/readiness", new { ready = true }))), r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
            Assert.Equal(30, await seed.Platform.DecisionSlots.CountAsync(x => x.SessionId == session && x.ConfirmationId != null));
            Assert.Equal(30, await seed.Platform.ActionSubmissions.CountAsync(x => x.SessionId == session));
            Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync(root + "/commands/advance-phase", new { targetPhase = "Locked" })).StatusCode);
            foreach (var team in teams) Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync(root + "/rounds/current/execute", new { teamId = team, executionId = Guid.NewGuid() })).StatusCode);
            foreach (var client in clients)
            {
                var workspace = (await client.GetFromJsonAsync<MarketWorkspace>(market + "/workspace"))!;
                Assert.Equal("50", workspace.ReleasedResult!.Price); Assert.Equal(1, workspace.ReleasedResult.QuantityExchanged);
            }
        }
        finally { foreach (var client in clients) client.Dispose(); }
    }

    [Fact]
    public async Task Session_lease_cancellation_rolls_back_releases_and_does_not_block_another_session()
    {
        await using var one = await database.CreateScope(); await using var two = await database.CreateScope(); await using var other = await database.CreateScope();
        var session = Guid.NewGuid(); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new EfTransactionRunner(one.Platform).ExecuteForSessionAsync(session, async ct =>
        {
            await using var command = new NpgsqlCommand("SHOW transaction_isolation", (NpgsqlConnection)one.Platform.Database.GetDbConnection(),
                (NpgsqlTransaction)one.Platform.Database.CurrentTransaction!.GetDbTransaction());
            Assert.Equal("serializable", await command.ExecuteScalarAsync(ct));
            entered.SetResult(); await release.Task.WaitAsync(ct); return 1;
        }, default).AsTask();
        await entered.Task;
        try
        {
            using var cancellation = new CancellationTokenSource(100);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new EfTransactionRunner(two.Platform)
                .ExecuteForSessionAsync(session, ct => ValueTask.FromResult(2), cancellation.Token).AsTask());
            Assert.Equal(3, await new EfTransactionRunner(other.Platform).ExecuteForSessionAsync(Guid.NewGuid(), ct => ValueTask.FromResult(3), default));
        }
        finally { release.TrySetResult(); await first; }
        Assert.Equal(4, await new EfTransactionRunner(two.Platform).ExecuteForSessionAsync(session, ct => ValueTask.FromResult(4), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new EfTransactionRunner(two.Platform).ExecuteForSessionAsync<int>(session,
            ct => throw new InvalidOperationException("rollback probe"), default).AsTask());
        Assert.Equal(5, await new EfTransactionRunner(other.Platform).ExecuteForSessionAsync(session, ct => ValueTask.FromResult(5), default));
    }
}
