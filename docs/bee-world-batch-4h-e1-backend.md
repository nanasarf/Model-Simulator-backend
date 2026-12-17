> Integration update: E1 is integrated into main. See [Batch 4H-F2](bee-world-batch-4h-f2-backend.md) for the verified integrated API on port 5073. The staging details below describe the earlier E1 handoff.

# Batch 4H-E1 — Session workflow visibility and confirmed classroom closure

Implemented on isolated branch `backend/bee-world-4h-e1`, implementation commit `2c648c0217cc24a8fbf9da03baf6c291c54f2047`, based on main `4dc611979533b9a44f38db7fc9251b8c0fe49210`. Main and the original reliability checkout were not changed. The original thirteen modified/untracked files were copied privately and verified byte-for-byte with SHA-256. The previously excluded native-workspace and deletion patches were not imported.

## Authoritative advisory workflow contract

`GET /api/v1/sessions/{sessionId}/workflow[?view=instructor|student]` requires authentication and the same owner/active-participant boundary and platform-role mode selection as session recovery. Owners use instructor mode by default. Students cannot request instructor access. Unauthorized or deleted-classroom sessions return 404; anonymous requests return 401. Existing mutation endpoints still revalidate every operation.

The exact C# records are in `src/SimulationPlatform.Application/Classrooms/LifecycleContracts.cs`; the machine-readable consumer contract is [session-workflow-v1.ts](contracts/session-workflow-v1.ts). Protocol version is 1. The existing `/state` contract remains unchanged.

The response includes `sessionId`, `status`, `roundNumber`, `phase`, `version`, the actual frozen nullable `gameplay`, `nextTransitions`, nullable `participant`/`instructor` projections, and `progress`.

- `nextTransitions` comes exclusively from the frozen session manifest's `AllowedTransitions[currentPhase]`. Each entry contains `targetPhase`, `command`, `advancesRound`, and `{canInvoke, blockers:[{code,message}]}`. No generic phase sequence is substituted. Actual existing command semantics distinguish `execute-round` for Simulation from `advance-phase`; a Simulation target from a phase that the execution handler cannot accept is explicitly blocked.
- `participant` contains only the caller's lobby flag/permission, whether this phase requires and currently accepts round readiness, nullable own current readiness, own current-phase submission evidence, current-confirmation requirement/evidence, `mustSubmitBeforeReady`, and separate `setReady`/`setNotReady` permissions. An absent readiness record is `null`, distinct from a recorded false value. Lobby readiness remains Draft-only and requires team/role setup. Round readiness remains Running-only and accepts only manifest-designated phases. Setting false does not require a prior submission; setting true follows the existing submission/current-confirmation requirements. Paused sessions do not accept either round-readiness mutation.
- `instructor` contains Start/Pause/Resume permissions and per-team `teamExecutions` with execution status and availability. This allows remaining teams to execute during Simulation without presenting already-executed teams as executable. Structural start checks mirror the existing setup requirements; this read does not initialize or calculate a model. Execution input checks reuse the actual runtime guard; no quotations are returned.
- `progress` includes terminal status and instructor-only active/ready participant and team/executed-team counts. Counts are null for students. Instructor mode has no participant projection; student mode has no instructor projection.

The read uses one RepeatableRead snapshot. It executes no mathematical model and writes no state. Unknown frozen policy identifiers/versions remain opaque metadata; model-specific commands are blocked with `scenario.gameplay_unavailable`, without inferring a policy from world or model version. Status-only Pause/Resume remain governed by their actual validators.

Representative student fragment in Briefing:

```json
{
  "protocolVersion": 1,
  "status": "Running",
  "roundNumber": 1,
  "phase": "Briefing",
  "gameplay": { "identifier": "Honeyville.PairedQuotation", "version": 2 },
  "participant": {
    "roundReadinessRequired": false,
    "roundReadinessAccepted": false,
    "currentRoundReady": null,
    "setReady": {
      "canInvoke": false,
      "blockers": [{ "code": "readiness.phase_not_required", "message": "This phase does not accept round readiness." }]
    }
  },
  "instructor": null
}
```

This is a fragment; use the TypeScript definition for the full response. Availability is advisory and can change immediately. Recover after `SessionStateChanged`, command completion, correction, reconnect, or a conflict. Start can still fail model initialization; execution can still fail validation/calculation or database availability. The projection is not a reservation or a promise of successful execution. Transition blockers contain safe explanations, not private input values.

## Confirmed classroom closure API

All closure endpoints require Instructor authorization **and ownership**; unrelated instructors receive 404, students 403.

| Method | Route | Behavior |
| --- | --- | --- |
| GET | `/api/v1/classrooms/{id}/closure-impact` | Preview current impact and obtain `impactToken` |
| POST | `/api/v1/classrooms/{id}/closure` | Confirm the reviewed impact atomically |
| GET | `/api/v1/classrooms/{id}/closure` | Recover the owner's committed receipt, including after soft deletion |

The preview lists affected session IDs, prior/intended status, phase and period; active-session/participation/distinct-student counts; enrollment, live-role, round-readiness, active-code and pending-admission counts; and preserved submission/correction/snapshot counts. `activeSessions` includes Draft/Ready/Running/Paused sessions that will be cancelled. `readyFlags` counts stored true round-readiness flags, including historical periods. Enrollment counts represent preserved records, not continued access. Unsupported lifecycle statuses block closure rather than being silently reinterpreted.

```http
POST /api/v1/classrooms/{id}/closure
Idempotency-Key: <new unique key, retained for retries>
Content-Type: application/json

{"impactToken":"<from fresh preview>","confirm":true,"reason":"Instructor-approved end of test classroom"}
```

`confirm:true`, a nonblank reason of at most 2,000 characters, and an explicit key of 1–200 characters are required. The reason is trimmed. The preview token fingerprints affected state, including session versions, participation, role/readiness state, admissions/enrollments and economic evidence counts. It is an optimistic confirmation fingerprint, not authorization, a presence revision, or an academic outcome hash.

If activity changes after preview, HTTP 409 `classroom.impact_changed` requires a new preview and explicit reconfirmation. An identical committed key/body recovers HTTP 200 with the original receipt; a reused key with different content returns 409 `idempotency.conflict`. A new closure request for an already closed classroom returns 409 `classroom.closed`; the receipt GET remains available to its owner. Missing confirmation/reason/key yields a specific 422 validation error. A successful receipt contains `operationId`, classroom/actor IDs, reason, `completionStatus:"Committed"`, `closedAt`, and the confirmed `impact` with affected sessions.

Legacy `DELETE /classrooms/{id}` remains compatible for classrooms without sessions. Running/Paused classrooms still return `classroom.active_session`; other classrooms with session history now return 409 `classroom.closure_confirmation_required`, directing clients to the explicit preview/confirmation workflow. This intentional tightening avoids silently abandoning Draft participation or removing historical session visibility without reviewing impact.

## Lifecycle and preservation rules

Closure is soft deletion with terminal cancellation, not economic completion:

1. Draft, Ready, Running and Paused sessions become `Status="Cancelled"`; their last phase/period remain unchanged. `IsOpen=false`. `CompletedAt` is not fabricated. Already Completed/Cancelled statuses and any legitimate completion timestamp remain intact.
2. Active participation becomes `Closed`; lobby readiness is cleared and removal actor/time/reason are recorded. Historical `TeamId` is retained. Live role assignments are revoked, not deleted. Current-period readiness flags are cleared; prior-period rows and immutable readiness events remain historical evidence.
3. Classroom and retired session join codes are revoked; pending classroom/session requests become Cancelled with reviewing actor/time and version increment. Enrollment rows remain historical, but cannot authorize anything through the deleted classroom.
4. Classroom `DeletedAt`/`DeletedBy` are set. Session `ClassroomId` and all other historical relationships remain intact. Identity users, unrelated classrooms and unrelated memberships are untouched.
5. Frozen manifests, submissions, quotation slots/generations, confirmations, executions, snapshots/results, corrections and their audit records are retained without recalculation or edits. Cancellation does not execute a partial market, release results, or reopen an executed period.
6. `Classroom.Closed` audit metadata records actor, reason, affected session before/after states, counts, operation ID and committed completion status. Each affected session also receives an immutable `ClassroomParticipationClosed` event. Audit, lifecycle changes, durable idempotency receipt and notification outbox records commit in the same Serializable transaction.

No EF schema migration is required: existing string status fields, soft-deletion columns, audit/outbox and durable receipt storage support the new operation. The existing sixteen platform/Identity migrations, including `20261126062348_DecisionSlotsAndCorrections`, remain compatible.

## Concurrency, rollback and access revocation

A PostgreSQL classroom advisory fence is acquired **before** transaction snapshot creation. Ordinary classroom admission/enrollment/session creation/code administration and session commands take the shared side; preview, confirmed closure and empty deletion take the exclusive side. Existing per-session serialization remains, always ordered classroom-before-session. Different classrooms do not share a global lock. No database transaction waits on SignalR network delivery.

This also covers quotation confirmation, correction and execution through their existing `ExecuteForSessionAsync` lease. If an ordinary command commits first, a changed impact must be reviewed again. If closure commits first, subsequent authorized operations see the deleted-classroom query filter and fail. Confirmed economic evidence is never discarded to make closure succeed. Legacy workflow idempotent replays also check filtered session visibility before returning an old acknowledgment.

An interrupted/failed transaction rolls back all closure mutations, receipts, audit and outbox writes. A new HTTP attempt with the same key can retry. Lost successful acknowledgments recover the original receipt. No temporary Pending closure row or partially cancelled classroom is externally committed.

Session hub group entry and world admission/movement/recovery participate in the classroom fence. Durable `SessionAccessClosed` outbox messages notify known session connections using existing `SessionAccessRevoked` with `status:"Closed"`, remove session groups, and notify world connections using additive `WorldAccessRevoked` with `{messageId,sessionId,status:"Closed"}` before removing presence. This event is deliberately distinct from the existing `SessionClosed` event, which only closes Draft admission.

Outbox dispatch retries transport failures; duplicate notifications are possible. The existing connection registry tracks both session and world transports independently of active presence. World targets are retained across authorization cleanup until notification succeeds, explicit leave, transport disconnection, or entry into another world; only one world target is retained per transport. Registry entries are cleared only after both hub notifications and group removal succeed. Every new hub operation rechecks authoritative access. Existing periodic presence authorization cleanup remains a fail-closed fallback. A physically connected socket may remain open for other classrooms; closure revokes the affected subscriptions/access rather than terminating the account's transport. SignalR does not guarantee receipt by a disconnected browser; HTTP recovery and fresh authorization remain definitive. A read already authorized in a database snapshot before closure may finish with that older snapshot; subsequent requests fail. On revocation, the frontend should stop inputs, discard pending presence updates for that session and leave its world/workspace. The out-of-band access revocation event is not a presence revision.

Presence v1 epoch/revision/message schemas and quotation policy-v1/v2 semantics are unchanged. A frontend may ignore the new world event initially and will still encounter authoritative access rejection; it should handle the event to leave the closed world promptly.

## Validation and evidence

Final Release build: PASS, 0 errors. Existing dependency-advisory, local MSVC LIB-path and test-analyzer warnings remain; no unrelated package changes were made.

Final regression results on commit `2c648c0`: **332 passed, 0 failed, 0 skipped** — 151 unit, 6 architecture, and 175 PostgreSQL integration tests. The published TypeScript contract also passes strict `tsc --noEmit`; Python/Node acceptance scripts pass syntax checks. The completed-history variant runs the actual quotations/execution/reflection/completion flow before closure and compares stored results unchanged.

Coverage includes real PostgreSQL transactions and actual SignalR JSON/WebSocket calls through TestServer: Running/Paused/Draft/Completed closure; multiple sessions; owner versus student/unrelated instructor; buyer/seller participation and role revocation; retained completed economic results and timestamp; native/v1/v2 behavior; direct access/listing/code invalidation; pending admission; unchanged Identity/other classrooms; rollback after SaveChanges but before commit; identical concurrent closure receipts; join/confirmation/correction/execution races; stale preview and replay handling; frozen nonstandard graphs; unknown policies; per-team partial execution; connected session/world revocation. Fifteen E1 integration cases were added; existing policy, privacy, session and ordered presence regressions remain enabled.

Live acceptance on commit `2c648c0`: **32 PASS, 0 FAIL per run, repeated three times** (96 passing assertions, 32 distinct cases). API `http://localhost:5072`; final isolated database `simulation_4he1_20261216052306_e9f3b6`; one temporary API instance per run; localhost Kestrel and Docker PostgreSQL. Migration/readiness checks target each run's exact database. The three run environments and assembly hashes are preserved. An earlier pre-fix run failed world notification after 16 passing assertions: periodic presence cleanup removed delivery targets before outbox dispatch. Access denial and session notification remained correct. This failure is retained in `notification-race-before-fix.json`; subsequent cases in that run were NOT RUN. The deterministic regression now explicitly sweeps presence before dispatch, and all three post-fix live runs passed. These use actual Kestrel HTTP and WebSockets, four independent synthetic accounts (owner, buyer, seller, unrelated instructor), and normal classroom admission/team/role/scenario workflows. Only the established local synthetic-instructor platform-role assignment procedure uses SQL; no fake runtime membership is inserted. Evidence contains no credentials/tokens or private quotation payloads. SQL verification is limited to the isolated database.

Sanitized artifacts are under [acceptance/4h-e1](acceptance/4h-e1/live-results.json): live case statuses, runtime/environment identity, runtime source fingerprints and fresh regression totals. Raw TRX/logs remain local under `.artifacts/4h-e1-validation` outside the integration worktree; raw API logs remain ignored in the worktree's `.artifacts/4he1`. Earlier exploratory runs are not counted as final results.

## Reproduction and frontend handoff

From this branch/worktree, with the existing local Docker PostgreSQL available:

```powershell
dotnet build SimulationPlatform.slnx -c Release
dotnet test SimulationPlatform.slnx -c Release --no-build
pwsh -NoProfile -File scripts/run-classroom-closure-acceptance.ps1 -AllowIsolatedTestData -SignalRModule <absolute-path-to-existing-frontend-node_modules/@microsoft/signalr>
```

The opt-in wrapper refuses an occupied port 5072, creates a new `simulation_4he1_*` database, applies established Development startup migrations, disables AI generation, starts one selected Release API, runs bounded HTTP/WebSocket checks, and stops only that API in `finally`. The Python driver restricts its target to that local database prefix and localhost:5072. Supplying the existing SignalR module runs the live WebSocket checks; omitting it runs HTTP-only and must not be reported as WebSocket acceptance. Generated passwords and tokens stay in memory; no private credentials are required or printed. The test database is retained for audit inspection. No DROP, reset or shared-data cleanup is performed. Disposal of fixture-only databases in the normal integration suite follows its existing established fixture procedure.

For UI integration: use `GET /workflow` rather than guessing readiness or the next phase. Offer lobby versus round readiness according to their separate permissions. Use per-team execution availability during Simulation. Preview classroom closure, show its impact and require reason/confirmation; preserve the exact key/body for retry, and refresh impact after 409. Handle revocation and navigate away from affected sessions. Treat 404 after closure as access revoked, not an empty economic result.

The currently running shared development API on ports 5070/5071 remains the prior main build (PID 48036 at inspection), intentionally untouched. E1's temporary port 5072 process is stopped after validation. Main is not updated or pushed by this batch. Build/deploy this reviewed branch before frontend live integration; updating Git alone does not update the running API. The historical shared session `59ca34c1-0160-4578-a1d4-7c478f55a83e` was neither closed nor modified. No frontend browser acceptance is claimed.

## Exact changed files

See [changed-files.txt](acceptance/4h-e1/changed-files.txt) for the complete file inventory. Implementation changes are limited to the new lifecycle contracts, workflow projection/closure partials and classroom fence; existing session leases/workflow transactions and admission endpoints; SignalR revocation integration; focused integration tests; the TypeScript handoff and guarded live scripts. No economic model implementation, frontend file, package reference or migration was changed.

## Limitations and next action

- Single API instance remains required for in-memory presence/connection registries. PostgreSQL transaction fences do not make transient registries distributed.
- All API instances touching this database must use the new fence before enabling closure; an older instance would not participate. Database-direct/manual writes are outside the application fence.
- Existing dependency advisories remain outside this feature patch. Classroom-scale movement throughput with the additional fence has not been rebenchmarked; prior 4G capacity results must not be presented as a fresh E1 load assessment.
- Browser frontend integration and manual closure UX are NOT RUN in this backend-only batch. Network outage notification timing and process-restart outbox recovery use existing infrastructure and were not separately failure-injected in live Kestrel; PostgreSQL rollback, retry recovery and TestServer socket revocation were exercised.
- The shared historical session has not been exercised as its owner here. Its native frozen transition graph can be retrieved by its authorized owner through the new endpoint once this branch is deployed; unsupported laboratory endpoints remain correctly rejected.

Next action: review and integrate the additive backend contract, then implement frontend workflow/confirmed-closure UI and run an authorized manual acceptance against disposable classroom data. No real/shared classroom should be closed implicitly as part of that handoff.

## Published E2 handoff

The feature branch is now published without merging main. See [the verified frontend handoff](bee-world-e1-frontend-handoff.md) for the separate running port-5072 API, private test-account setup, exact session IDs, complete real response examples, and fresh 34-case cancellation/reconnection evidence. The earlier stopped temporary API describes original E1 validation; the new isolated E2 API is intentionally left available. No shared classroom or shared main API was changed.
