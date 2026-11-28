using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Identity;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Simulations.Economics.CompetitiveMarket;

namespace Tests.Integration;

public sealed partial class WorldFoundationAcceptanceTests
{
    private static string SlotRoot(Laboratory lab) => $"/api/v1/economics/competitive-market/sessions/{lab.Session}";
    private static async Task<HttpResponseMessage> Reopen(HttpClient owner, Laboratory lab, string key, long generation = 0,
        string reason = "Please correct the mistaken price", int side = 0, Guid? team = null, int period = 1)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, SlotRoot(lab) + "/quotation-slots/reopen");
        request.Headers.Add("Idempotency-Key", key);
        request.Content = JsonContent.Create(new ReopenDecisionSlotRequest(team ?? lab.Teams[side / 2], period,
            side % 2 == 0 ? MarketActions.SubmitBid : MarketActions.SubmitAsk, generation, reason));
        return await owner.SendAsync(request);
    }
    private static async Task Advance(RealJwtApiFactory factory, Laboratory lab, string phase)
    {
        using var services = factory.Services.CreateScope();
        await services.ServiceProvider.GetRequiredService<IClassroomWorkflow>().AdvancePhaseAsync(lab.Instructor, lab.Session, phase, default);
    }
    private static async Task MarkReady(RealJwtApiFactory factory, Laboratory lab, int index)
    {
        using var services = factory.Services.CreateScope();
        await services.ServiceProvider.GetRequiredService<IClassroomWorkflow>().SetRoundReadyAsync(lab.Students[index], lab.Session, true, default);
    }
    private static async Task<MarketWorkspace> Workspace(HttpClient client, Laboratory lab) =>
        (await client.GetFromJsonAsync<MarketWorkspace>(SlotRoot(lab) + "/workspace"))!;
    private static async Task<string> ErrorCode(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString()!;

    [Fact]
    public async Task V2_confirmation_constraints_and_designation_are_authoritative()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2); await Advance(factory, lab, "Decision");
        using var buyer = await Client(factory, lab.Students[0]); using var seller = await Client(factory, lab.Students[1]);
        using var anonymous = factory.CreateClient(); using var outsider = await Client(factory, await seed.AddUser(PlatformRoles.Student));
        var workspace = await Workspace(buyer, lab);
        Assert.Equal(2, workspace.ProtocolVersion); Assert.Equal(2, workspace.Gameplay!.Version);
        Assert.Equal("open", Assert.Single(workspace.DecisionSlots!).State); Assert.True(Assert.Single(workspace.Actions).CanSubmit);
        Assert.Equal(1, workspace.Actions[0].Inputs.Single(x => x.Name == "quantity").Maximum);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Quote(anonymous, lab, 0, new { price = 100, quantity = 1 }, "anonymous", generation: 0)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Quote(outsider, lab, 0, new { price = 100, quantity = 1 }, "outsider", generation: 0)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "wrong-team", team: lab.Teams[1], generation: 0)).StatusCode);
        Assert.Equal("capability.denied", await ErrorCode(await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "wrong-side", code: MarketActions.SubmitAsk, generation: 0)));
        Assert.Equal("market.quantity_fixed", await ErrorCode(await Quote(buyer, lab, 0, new { price = 100, quantity = 2 }, "quantity", generation: 0)));
        Assert.Equal("decision.slot_context_required", await ErrorCode(await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "missing-generation")));
        var accepted = await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "confirmation", generation: 0);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var id = (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var retry = await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "confirmation", generation: 0);
        Assert.Equal(id, (await retry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        var second = await Quote(buyer, lab, 0, new { price = 101, quantity = 1 }, "distinct", generation: 0);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode); Assert.Equal("market.quotation_already_confirmed", await ErrorCode(second));
        Assert.Equal("market.quotation_already_confirmed", await ErrorCode(await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "same-payload-new-key", generation: 0)));
        Assert.Equal("idempotency.conflict", await ErrorCode(await Quote(buyer, lab, 0, new { price = 99, quantity = 1 }, "confirmation", generation: 0)));
        workspace = await Workspace(buyer, lab); Assert.False(workspace.Actions[0].CanSubmit);
        Assert.Equal(id, Assert.Single(workspace.DecisionSlots!).ConfirmationId);
        Assert.Empty((await Workspace(seller, lab)).Submissions); Assert.Single(await seed.Platform.ActionSubmissions.Where(x => x.SessionId == lab.Session).ToListAsync());
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task V2_concurrent_confirmations_occupy_one_slot_and_recover_the_committed_receipt(bool sameKey)
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2); await Advance(factory, lab, "Decision");
        using var buyer = await Client(factory, lab.Students[0]);
        var responses = await Task.WhenAll(Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "race-a", generation: 0),
            Quote(buyer, lab, 0, new { price = sameKey ? 100 : 120, quantity = 1 }, sameKey ? "race-a" : "race-b", generation: 0));
        if (sameKey)
        {
            Assert.All(responses, x => Assert.Equal(HttpStatusCode.Accepted, x.StatusCode));
            var first = await responses[0].Content.ReadFromJsonAsync<JsonElement>(); var second = await responses[1].Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid());
        }
        else
        {
            Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Accepted);
            var loser = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal("market.quotation_already_confirmed", await ErrorCode(loser));
        }
        var stored = await seed.Platform.ActionSubmissions.SingleAsync(x => x.SessionId == lab.Session);
        var recovered = await Workspace(buyer, lab); Assert.Equal(stored.Id, Assert.Single(recovered.DecisionSlots!).ConfirmationId);
        Assert.Contains(JsonSerializer.Deserialize<JsonElement>(stored.PayloadJson).GetProperty("price").GetInt32(), new[] { 100, 120 });
        Assert.Single(recovered.Submissions); Assert.Single(await seed.Platform.Events.Where(x => x.SessionId == lab.Session && x.Type == "DecisionSlotConfirmed").ToListAsync());
    }

    [Fact]
    public async Task V2_instructor_correction_preserves_history_fences_retries_and_executes_only_reconfirmation()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2); await Advance(factory, lab, "Decision");
        using var owner = await Client(factory, lab.Instructor); using var buyer = await Client(factory, lab.Students[0]); using var seller = await Client(factory, lab.Students[1]);
        Guid oldId = Guid.Empty; Guid sellerId = Guid.Empty;
        for (var i = 0; i < 4; i++)
        {
            using var client = await Client(factory, lab.Students[i]);
            var accepted = await Quote(client, lab, i, new { price = i == 0 ? 100 : 20, quantity = 1 }, "initial-" + i, generation: 0);
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            var id = (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            if (i == 0) oldId = id; if (i == 1) sellerId = id;
            await MarkReady(factory, lab, i);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await Reopen(buyer, lab, "student-correction")).StatusCode);
        using var otherInstructor = await Client(factory, await seed.AddUser(PlatformRoles.Instructor));
        Assert.Equal(HttpStatusCode.NotFound, (await Reopen(otherInstructor, lab, "foreign-instructor")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Reopen(owner, lab, "no-reason", reason: " ")).StatusCode);
        using (var missingGeneration = new HttpRequestMessage(HttpMethod.Post, SlotRoot(lab) + "/quotation-slots/reopen"))
        {
            missingGeneration.Headers.Add("Idempotency-Key", "missing-generation");
            missingGeneration.Content = JsonContent.Create(new { teamId = lab.Teams[0], period = 1, actionCode = MarketActions.SubmitBid, reason = "Missing concurrency context" });
            var invalid = await owner.SendAsync(missingGeneration);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
            Assert.Equal("decision.slot_context_required", await ErrorCode(invalid));
        }
        Assert.Equal(HttpStatusCode.Conflict, (await Reopen(owner, lab, "wrong-period", period: 2)).StatusCode);
        using (var paused = factory.Services.CreateScope())
            await paused.ServiceProvider.GetRequiredService<IClassroomWorkflow>().PauseSessionAsync(lab.Instructor, lab.Session, default);
        var reopen = await Reopen(owner, lab, "correction-1"); Assert.Equal(HttpStatusCode.OK, reopen.StatusCode);
        var correction = (await reopen.Content.ReadFromJsonAsync<DecisionSlotCorrection>())!;
        Assert.Equal(oldId, correction.VoidedSubmissionId); Assert.Equal(1, correction.Generation);
        Assert.Equal(correction.Id, (await (await Reopen(owner, lab, "correction-1")).Content.ReadFromJsonAsync<DecisionSlotCorrection>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Reopen(owner, lab, "correction-1", reason: "Changed request")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Quote(buyer, lab, 0, new { price = 80, quantity = 1 }, "while-paused", generation: 1)).StatusCode);
        using (var resumed = factory.Services.CreateScope())
            await resumed.ServiceProvider.GetRequiredService<IClassroomWorkflow>().ResumeSessionAsync(lab.Instructor, lab.Session, default);
        var pending = await Workspace(buyer, lab); var slot = Assert.Single(pending.DecisionSlots!);
        Assert.Equal("reopened", slot.State); Assert.True(slot.CorrectionPending); Assert.True(slot.CanResubmit);
        Assert.Equal("superseded", Assert.Single(pending.Submissions).Status);
        Assert.Equal("superseded", pending.Submissions[0].ExecutionEligibility);
        Assert.Equal("correction-pending", pending.SubmissionStatus);
        var opposite = Assert.Single((await Workspace(seller, lab)).DecisionSlots!);
        Assert.Equal(sellerId, opposite.ConfirmationId); Assert.Equal(0, opposite.Generation); Assert.Empty(opposite.Corrections);
        Assert.True(await seed.Platform.RoundReadiness.AnyAsync(x => x.SessionId == lab.Session && x.UserId == lab.Students[1] && x.IsReady));
        Assert.False(await seed.Platform.RoundReadiness.AnyAsync(x => x.SessionId == lab.Session && x.UserId == lab.Students[0] && x.IsReady));
        var summary = (await owner.GetFromJsonAsync<InstructorDecisionReadiness>(SlotRoot(lab) + "/decision-readiness"))!;
        Assert.Contains("BUYER:correction-pending", summary.Teams.Single(x => x.TeamId == lab.Teams[0]).Blockers);
        await Assert.ThrowsAsync<SimulationPlatform.Domain.Common.DomainException>(() => MarkReady(factory, lab, 0));
        await Assert.ThrowsAsync<SimulationPlatform.Domain.Common.DomainException>(() => Advance(factory, lab, "Locked"));
        Assert.Equal("decision.confirmation_superseded", await ErrorCode(await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "initial-0", generation: 0)));
        Assert.Equal("decision.confirmation_superseded", await ErrorCode(await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "initial-0", generation: 1)));
        Assert.Equal("decision.slot_stale", await ErrorCode(await Quote(buyer, lab, 0, new { price = 80, quantity = 1 }, "stale-tab", generation: 0)));
        var newAck = await Quote(buyer, lab, 0, new { price = 80, quantity = 1 }, "corrected", generation: 1);
        Assert.Equal(HttpStatusCode.Accepted, newAck.StatusCode);
        var newId = (await newAck.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.NotEqual(oldId, newId);
        Assert.Equal(newId, Assert.Single((await Workspace(buyer, lab)).DecisionSlots!).ConfirmationId);
        Assert.Equal(100, JsonSerializer.Deserialize<JsonElement>((await seed.Platform.ActionSubmissions.SingleAsync(x => x.Id == oldId)).PayloadJson).GetProperty("price").GetInt32());
        await MarkReady(factory, lab, 0); await Advance(factory, lab, "Locked");
        Assert.Equal("decision.correction_closed", await ErrorCode(await Reopen(owner, lab, "after-lock", generation: 1)));
        var execute = $"/api/v1/sessions/{lab.Session}/rounds/current/execute";
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync(execute, new { teamId = lab.Teams[0], executionId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(execute, new { teamId = lab.Teams[0], executionId = Guid.NewGuid() })).StatusCode);
        Assert.Equal("decision.correction_closed", await ErrorCode(await Reopen(owner, lab, "after-execution", generation: 1)));
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync(execute, new { teamId = lab.Teams[1], executionId = Guid.NewGuid() })).StatusCode);
        var result = await Workspace(buyer, lab); Assert.Equal("50", result.ReleasedResult!.Price); Assert.Equal(1, result.ReleasedResult.QuantityExchanged);
        Assert.Equal(HttpStatusCode.OK, (await Reopen(owner, lab, "correction-1")).StatusCode); // Receipt only; no reopening.
        Assert.Single(await seed.Platform.DecisionSlotCorrections.Where(x => x.SessionId == lab.Session).ToListAsync());
        Assert.Single(await seed.Platform.AuditRecords.Where(x => x.ResourceId == lab.Session.ToString() && x.Action == "DecisionSlot.Reopened").ToListAsync());
        Assert.Equal(newId, (await seed.Platform.DecisionSlots.AsNoTracking().SingleAsync(x => x.SessionId == lab.Session && x.TeamId == lab.Teams[0] && x.ActionCode == MarketActions.SubmitBid)).ConfirmationId);
        await Advance(factory, lab, "Reflection"); Assert.Equal("50", (await Workspace(buyer, lab)).ReleasedResult!.Price);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task V2_concurrent_reopens_have_one_audit_and_do_not_reopen_a_later_generation(bool sameKey)
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2); await Advance(factory, lab, "Decision");
        using var buyer = await Client(factory, lab.Students[0]); using var owner = await Client(factory, lab.Instructor);
        Assert.Equal(HttpStatusCode.Accepted, (await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "original", generation: 0)).StatusCode);
        var responses = await Task.WhenAll(Reopen(owner, lab, "reopen-a"), Reopen(owner, lab, sameKey ? "reopen-a" : "reopen-b"));
        Assert.Equal(sameKey ? 2 : 1, responses.Count(x => x.StatusCode == HttpStatusCode.OK));
        if (!sameKey) Assert.Equal("decision.slot_stale", await ErrorCode(Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict)));
        Assert.Single(await seed.Platform.DecisionSlotCorrections.Where(x => x.SessionId == lab.Session).ToListAsync());
        Assert.Equal(1, Assert.Single((await Workspace(buyer, lab)).DecisionSlots!).Generation);
        Assert.Equal(HttpStatusCode.Accepted, (await Quote(buyer, lab, 0, new { price = 80, quantity = 1 }, "new-confirmation", generation: 1)).StatusCode);
        Assert.Equal("decision.slot_stale", await ErrorCode(await Reopen(owner, lab, "new-reopen-old-generation")));
        Assert.Equal("confirmed", Assert.Single((await Workspace(buyer, lab)).DecisionSlots!).State);
    }

    [Fact]
    public async Task V2_correction_isolated_from_other_sessions_and_revoked_designations()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2); var foreign = await Lab(seed, factory, policyVersion: 2);
        await Advance(factory, lab, "Decision"); using var owner = await Client(factory, lab.Instructor); using var buyer = await Client(factory, lab.Students[0]);
        Assert.Equal(HttpStatusCode.Accepted, (await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "original", generation: 0)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Reopen(owner, lab, "cross-session-team", team: foreign.Teams[0])).StatusCode);
        await seed.Platform.RoleAssignments.Where(x => x.Id == lab.Assignments[0]).ExecuteUpdateAsync(x => x.SetProperty(r => r.RevokedAt, DateTimeOffset.UtcNow));
        Assert.Equal("decision.designation_invalid", await ErrorCode(await Reopen(owner, lab, "revoked")));
        Assert.Equal(HttpStatusCode.NotFound, (await Quote(buyer, lab, 0, new { price = 80, quantity = 1 }, "revoked-new-key", generation: 0)).StatusCode);
        Assert.Empty(await seed.Platform.DecisionSlotCorrections.Where(x => x.SessionId == lab.Session).ToListAsync());
        Assert.All(await seed.Platform.DecisionSlots.Where(x => x.SessionId == foreign.Session).ToListAsync(), x => Assert.Equal(0, x.Generation));
    }

    [Fact]
    public async Task V2_racing_period_close_and_reopen_cannot_both_commit()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2); await Advance(factory, lab, "Decision");
        using var owner = await Client(factory, lab.Instructor);
        for (var i = 0; i < 4; i++)
        {
            using var client = await Client(factory, lab.Students[i]);
            Assert.Equal(HttpStatusCode.Accepted, (await Quote(client, lab, i, new { price = 80, quantity = 1 }, "quote-" + i, generation: 0)).StatusCode);
            await MarkReady(factory, lab, i);
        }
        var closeTask = owner.PostAsJsonAsync($"/api/v1/sessions/{lab.Session}/commands/advance-phase", new { targetPhase = "Locked" });
        var reopenTask = Reopen(owner, lab, "racing-reopen"); var responses = await Task.WhenAll(closeTask, reopenTask);
        var closed = responses[0].StatusCode == HttpStatusCode.NoContent;
        var reopened = responses[1].StatusCode == HttpStatusCode.OK;
        Assert.True(closed ^ reopened);
        var session = await seed.Platform.Sessions.AsNoTracking().SingleAsync(x => x.Id == lab.Session);
        var slot = await seed.Platform.DecisionSlots.AsNoTracking().SingleAsync(x => x.SessionId == lab.Session && x.TeamId == lab.Teams[0] && x.ActionCode == MarketActions.SubmitBid);
        Assert.Equal(closed ? "Locked" : "Decision", session.Phase);
        Assert.Equal(closed ? 0 : 1, slot.Generation);
        Assert.Equal(closed, slot.ConfirmationId is not null);
    }

    [Fact]
    public async Task V2_retry_racing_a_reopen_never_restores_the_historical_quotation()
    {
        await using var seed = await database.CreateScope(); using var factory = new RealJwtApiFactory(database.ConnectionString);
        var lab = await Lab(seed, factory, policyVersion: 2); await Advance(factory, lab, "Decision");
        using var buyer = await Client(factory, lab.Students[0]); using var owner = await Client(factory, lab.Instructor);
        Assert.Equal(HttpStatusCode.Accepted, (await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "old", generation: 0)).StatusCode);
        var replayTask = Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "old", generation: 0);
        var reopenTask = Reopen(owner, lab, "reopen"); var responses = await Task.WhenAll(replayTask, reopenTask);
        Assert.Equal(HttpStatusCode.OK, responses[1].StatusCode);
        Assert.Contains(responses[0].StatusCode, new[] { HttpStatusCode.Accepted, HttpStatusCode.Conflict });
        Assert.Equal("decision.confirmation_superseded", await ErrorCode(await Quote(buyer, lab, 0, new { price = 100, quantity = 1 }, "old", generation: 0)));
        var current = Assert.Single((await Workspace(buyer, lab)).DecisionSlots!);
        Assert.Equal(1, current.Generation); Assert.Null(current.ConfirmationId); Assert.True(current.CorrectionPending);
        Assert.Single(await seed.Platform.ActionSubmissions.Where(x => x.SessionId == lab.Session).ToListAsync());
    }
}
