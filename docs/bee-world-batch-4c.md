# Bee World Batch 4C backend delivery

Implemented 2026-11-26: approved D3 gameplay policy v2, atomic confirmations and instructor-controlled corrections for the Honeyville Paired Quotation Laboratory. Backend only. The mathematical model remains `Economics.CompetitiveMarket` 1.0.0, with no equation/native-input changes, new economy, rankings, proximity requirement or frontend modification.

The approval supersedes the earlier decision record's no-correction/new-session-only recommendation: an authorized instructor may now reopen a confirmed slot during Decision before execution, with a reason. There are still no automatic or student-controlled amendments. The prior [decision record](bee-world-d3-decision.md) is retained as design history.

## 1. Final policy semantics

- Explicitly select `Honeyville.PairedQuotation` gameplay version **2**. Each independent team market has one designated BUYER and SELLER, fixed before launch through existing assignments; they are different accounts. Submitted quantity is exactly one; native price bounds remain 0–10000.
- One durable slot exists for each session/team/period/action. Only its designated account/assignment can confirm. The first successfully committed confirmation occupies it; other distinct confirmations conflict. **Contradictory concurrent requests from the same account are commit-order dependent.** No claim of order-independent intent selection or academic arrival-time priority is made.
- Matching idempotent retries recover the original active acknowledgment. Different keys are distinct operations, including identical payloads. No second effective quotation is created by clicking/retrying faster.
- An owned instructor can reopen a confirmed slot with exact period/team/action, expected generation and a required reason. Decision may be Running or Paused; Locked is already closed. Any execution record for the period prohibits a new reopen. Students cannot submit while paused.
- Reopen atomically clears the effective confirmation, increments generation, preserves the original submission, appends correction/audit/event evidence and clears only that side's readiness. The other side is unchanged. The slot is correction-pending until that student explicitly confirms a new quotation/key/current generation and marks readiness again.
- A historical key cannot restore a voided confirmation. Old keys receive `decision.confirmation_superseded`; stale new requests receive `decision.slot_stale`. A repeated instructor correction key returns the original historical correction receipt without reopening again, even if the period has since executed.
- Closure/execution requires two current, active, designated unit confirmations and normal readiness. Only their IDs are supplied to the unchanged model; superseded rows remain evidence and are excluded. Double execution remains protected by the existing execution claim/unique key. Executed outcomes are never retrospectively changed.

The restriction is scenario-specific. V1 and legacy scenarios retain native quantities and their existing ambiguity behavior; no frozen version/hash/session is rewritten or upgraded in place. Additional rules that could defeat reopened opportunities are rejected for the introductory v2 policy.

## 2. Implementation and atomicity

`PairedQuotationLabPolicyV2` composes the existing policy's compatibility, projection/redaction and metric behavior, adding unit validation and confirmation-slot use. Existing authoring gains optional `gameplayPolicyVersion`; absent still means v1. The new template is `HONEYVILLE_PAIRED_QUOTATION_V2`. Unsupported versions fail validation. Existing templates remain available in their existing order.

`IDecisionSlotService` / `EfDecisionSlotService` own the operational slot lifecycle, correction receipts and instructor readiness. Slots are initialized during existing session start, inside its transaction. Confirmation is linked to the existing `ActionSubmission` inside the existing serializable handler transaction. The slot composite primary key identifies its opportunity; a concurrency-token version protects confirmation/reopen updates. The source submission, slot update, immutable event and outbox invalidation commit or roll back together.

Concurrent losers cannot leave an extra committed input. The API's `DecisionConflictRecovery` makes at most one retry in a **fresh scope/DbContext** after serialization/unique/optimistic contention for slot-enabled policies. This resolves an identical retry to the existing receipt or a distinct loser to a specific current business conflict. It does not retry over dirty tracked EF state or infer a preferred price. Remaining contention uses the existing conflict response; clients recover authoritative state and retain operation keys.

Reopen uses the same serializable transaction infrastructure, a generation precondition, unique instructor/key and slot/generation correction identities, plus a session version update. This fences concurrent phase closure. A correction cannot both commit and allow closure on its old state; tests cover that race. Missing `expectedGeneration` is rejected with 422 `decision.slot_context_required` rather than defaulting silently to zero.

The existing execution guard now returns effective input selection before model calculation. Closure and execution both validate current slot state, designated membership/assignment and unit/count requirements. All historical submission rows remain accessible to authorized audit inspection. No arbitrary sorting, first/last choice among historical orders or model-rule change is used to resolve corrections.

## 3. API and consumer contracts

Full handoff: [v2 integration guide](bee-world-paired-quotation-v2.md), [machine-readable TypeScript](contracts/paired-quotation-v2.ts). The v1 contract file is unchanged.

| API under `/api/v1` | Behavior |
|---|---|
| Existing market `/scenario-authoring/templates` and drafts | Explicit v2 template/content selection, validation, publication and session freezing |
| Existing market `/sessions/{id}/workspace` | V2 returns workspace `protocolVersion:2`, gameplay version 2, quantity 1/1, own slot/generation/correction history, effective/superseded receipt status and quota-aware `canSubmit` |
| Existing `/sessions/{id}/actions` | Additive optional envelope `expectedSlotGeneration`, required only by v2; existing JWT, idempotency and expected period/phase remain |
| Market `/sessions/{id}/quotation-slots/reopen` POST | Instructor-owned command with `{teamId,period,actionCode,expectedGeneration,reason}` and `Idempotency-Key`; immutable correction acknowledgment |
| Market `/sessions/{id}/decision-readiness` GET | Instructor-owned private/no-store per-team slots, designation/readiness/correction/execution blockers and `canExecute`, without quotation prices |
| Existing state/recovery, readiness, close and execute | Superseded status, current-confirmation readiness and effective-input selection for v2; legacy behavior retained |

New conflict codes include `market.quotation_already_confirmed`, `decision.slot_stale`, `decision.confirmation_superseded`, `decision.correction_closed`, `decision.slot_not_confirmed`, `decision.correction_pending` and `decision.designation_invalid`. Quantity/context/reason errors are explicit validation responses. Foreign/missing slots use 404, consistent with session access conventions. See the guide for request examples and the complete error table.

The workspace distinguishes initial open, confirmed and instructor-reopened slots; pending correction, prior reopen and current resubmission permission are separate fields. Old receipt status/eligibility becomes superseded without changing its payload. Generic session recovery also marks such rows Superseded. After a correction the student must confirm again; previous work cannot satisfy current readiness.

Existing `SessionStateChanged` remains the harmless invalidation channel. The new outbox payload contains only session identity. Correction details/reasons are obtained by authorized HTTP views; no quotation price, reason or private side information is broadcast through presence or the shared session group.

## 4. Audit, privacy and fairness

Original quotations remain in `runtime.action_submissions`; current slot pointers and append-only correction rows determine execution eligibility. Each correction records its session/team/period/side, new generation, voided submission ID, instructor account, reason, timestamp and idempotency identity. It also appends existing audit/lifecycle evidence. The mutation API has no price/quantity replacement field and cannot secretly author the student's new quotation.

Students receive only their own slot/correction/receipt history. The correction command neither reads nor copies opposing quotation payloads. The instructor readiness endpoint contains operational metadata and blockers, not prices or welfare. Existing owned-instructor raw inspection remains privileged diagnostic/audit access. Instructor-authored reasons must not be used to disclose counterpart information; the system does not claim to determine whether a teacher's correction rationale is pedagogically fair.

Only the corrected side loses readiness; its opposing confirmation and readiness remain intact. No activity count, correction count or team outcome is converted into an individual score. Readiness is an operational condition, not a grade. Academic HTTP access remains independent of avatar movement, facility arrival, world connection, rendering or gaming ability.

Current-results release and Reflection/Completed retention are reused unchanged. The v2 policy delegates the existing safe result allowlist: no unvalidated welfare, personal profit, inventory, tax/subsidy or efficiency claims become exposed as academic outputs. Multiplayer presence and the world projector's mathematical meaning are unchanged.

## 5. Database migration and compatibility

Migration **`20261126062348_DecisionSlotsAndCorrections`** adds:

| Table | Purpose / constraints |
|---|---|
| `runtime.decision_slots` | Composite session/team/period/action primary key; designated account/assignment; generation; current confirmation foreign key; optimistic version |
| `runtime.decision_slot_corrections` | Immutable-through-application correction receipts; unique instructor/idempotency key and slot/generation; foreign keys to slot and voided submission |

The correction workflow requires durable generations and voiding provenance, so this additive migration is necessary despite the earlier no-correction proposal's migration-free possibility. It adds no wallet, transaction ledger, mathematical state or new scenario/session table. Referenced submissions are deletion-restricted. Existing tables, model snapshots, published/frozen JSON and hashes are not rewritten. New authoring fields are omitted when null. V1 responses omit optional v2 fields.

Apply the migration before publishing/starting v2 sessions. Empty-table rollback/forward compatibility with existing legacy state is tested. Down refuses to remove the new tables if any slot/correction data exists; retention must use an explicit archive/restore procedure. This protects against accidental migration rollback, not arbitrary administrator mutation. No universal database append-only trigger or tamper-proof audit claim is made.

Slot/correction state survives restart and is shared through PostgreSQL; it is not another in-memory presence store. Existing world-presence single-instance limitations remain. Deploy a backend supporting both policy versions and an updated consumer before enabling v2; the v1 frontend intentionally does not understand protocol 2. Returning to an old binary that cannot resolve v2 would make those new sessions unavailable, not convert them into v1.

## 6. Exact change inventory

Created production files:

- `src/SimulationPlatform.Application/Classrooms/DecisionSlotContracts.cs`
- `src/SimulationPlatform.Infrastructure/Persistence/DecisionSlotRows.cs`
- `src/SimulationPlatform.Infrastructure/Persistence/EfDecisionSlotService.cs`
- `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/PairedQuotationLabPolicyV2.cs`
- `src/SimulationPlatform.Api/DecisionConflictRecovery.cs`
- `src/SimulationPlatform.Infrastructure/Persistence/Migrations/20261126062348_DecisionSlotsAndCorrections.cs`
- `src/SimulationPlatform.Infrastructure/Persistence/Migrations/20261126062348_DecisionSlotsAndCorrections.Designer.cs`

Modified production files:

- `src/SimulationPlatform.Application/Classrooms/ScenarioGameplayPolicy.cs`: optional confirmation-slot capability, false by default.
- `src/SimulationPlatform.Application/Classrooms/GameplaySessionContracts.cs`: internal optional slot evidence context.
- `src/SimulationPlatform.Application/Actions/SubmitAction.cs`: optional generation and transactional confirmation hook.
- `src/SimulationPlatform.Application/Abstractions/RuntimeCommandGuard.cs`: effective-input selection and confirmation hook.
- `src/SimulationPlatform.Application/Runtime/ExecuteRound.cs`: consume the guard's effective inputs.
- `src/SimulationPlatform.Infrastructure/Persistence/PlatformDbContext.cs`: additive tables, foreign keys, indexes and concurrency token.
- `src/SimulationPlatform.Infrastructure/Persistence/Migrations/PlatformDbContextModelSnapshot.cs`: generated model snapshot.
- `src/SimulationPlatform.Infrastructure/Persistence/EfRuntimeCommandGuard.cs`: v2 slot checks, confirmation and effective-input dispatch.
- `src/SimulationPlatform.Infrastructure/Persistence/EfGameplaySessionReader.cs`: own authorized slot history.
- `src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.cs`: initialize slots, enforce current readiness, select effective inputs at close and label superseded recovery rows.
- `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/CompetitiveMarketAuthoring.cs`: explicit optional version/template/validation; old defaults retained.
- `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/MarketWorkspace.cs`: protocol-2 status, constraints, slot metadata and eligibility.
- `src/SimulationPlatform.Api/Program.cs`: registrations, request/recovery wiring and error mapping.
- `src/SimulationPlatform.Api/CompetitiveMarketEndpoints.cs`: instructor reopen/readiness endpoints.

Tests: created `tests/Tests.Unit/DecisionSlotPolicyTests.cs`, `tests/Tests.Integration/DecisionSlotAcceptanceTests.cs`, and `tests/Tests.Integration/DecisionSlotMigrationTests.cs`. Modified only the shared helper signatures/content selection in `tests/Tests.Integration/PairedQuotationLabAcceptanceTests.cs` so existing v1 cases remain unchanged and new cases explicitly select v2.

Documentation: this report, `docs/bee-world-paired-quotation-v2.md`, `docs/contracts/paired-quotation-v2.ts`, an approval-status addendum to the pre-existing D3 decision record, and implementation-status references in `docs/model-simulator-educational-foundations.md` and `docs/bee-world-architecture-proposal.md`. Existing `docs/classroom-session-workflow.md`, `EfClassroomWorkflow.Lobby.cs`, and `ClassroomSessionLobbyTests.cs` changes were present before this task and remain untouched. No frontend, model-equation, dependency/project or unrelated feature file is changed.

## 7. Validation

Release build succeeds with zero errors. Full suites passed **141 unit**, **6 architecture**, **146 integration** tests (**293 total**, zero failures/skips). The final full PostgreSQL run took approximately 2m24s and includes required-generation validation. Both v1 and v2 standalone TypeScript contracts pass strict `tsc --noEmit`. No frontend runtime or browser testing is claimed.

Commands:

```powershell
dotnet build SimulationPlatform.slnx --configuration Release --no-restore
dotnet test tests/Tests.Unit/Tests.Unit.csproj --configuration Release --no-build --no-restore
dotnet test tests/Tests.Architecture/Tests.Architecture.csproj --configuration Release --no-build --no-restore
dotnet test tests/Tests.Integration/Tests.Integration.csproj --configuration Release --no-build --no-restore -- xUnit.ParallelizeTestCollections=false
node ../ModelSimulator-frontend/Model-Simulator-frontend/node_modules/typescript/bin/tsc --noEmit --strict --target es2022 --module nodenext docs/contracts/paired-quotation-v1.ts docs/contracts/paired-quotation-v2.ts
```

New tests cover v2 quantity/explicit opt-in versus unchanged native validation; ordinary and wrong-side/unauthorized/team requests; same/different-key concurrency and receipt recovery; atomic effective ownership; instructor authorization/reason/generation/idempotency; own audit history and opposite-side isolation; paused correction; superseded/stale requests; correction readiness blocking; reconfirmation yielding the corrected mathematical result; double execution and post-execution immutability; role revocation; foreign-session targets; close/reopen and retry/reopen races; and migration preservation/rollback refusal. Existing v1, model, session, world, attribution and multiplayer suites are retained.

The local Docker/PostgreSQL service was initially stopped; Docker Desktop was started hidden and the repository's existing PostgreSQL container started for testing. No unrelated container was changed. The first migration scaffold required an explicit local-development connection setting for the existing design-time factory. Expanded acceptance identified the foreign-slot 422/404 mapping and the application's treatment of a JSON required-field exception as 500. The corrections were scoped to the slot API: explicit foreign-slot mapping and nullable binding followed by an explicit generation validation error, without changing unrelated malformed-body handling. New test analyzer issues were cleaned up. Existing dependency advisory warnings for cryptography packages/SSH.NET and the existing xUnit analyzer warning remain; no dependencies were changed.

## 8. Frontend handoff and remaining limitations

Use the [v2 guide](bee-world-paired-quotation-v2.md) precisely: explicitly select the v2 template, accept workspace protocol 2, render fixed quantity one, key pending operations by generation, distinguish effective from superseded receipts, expose the audited instructor reopen form, and consume the dedicated instructor readiness view rather than counting historical rows. A correction receipt is historical acknowledgment; recover current state before deciding whether new confirmation is allowed. Student reconfirmation is deliberate, with a new key/current generation; it is never automated.

The prior Batch 4B implementation targets protocol 1 and native bounds. This backend batch does not upgrade it. Coordinate that consumer work separately, then perform real instructor/buyer/seller browser acceptance, accessibility checks and classroom/network capacity measurements. Historical frontend/browser fixtures are not evidence of live corrected-slot behavior. Existing policy-1 ambiguous sessions are not repaired in place. Closed/executed periods cannot be reopened; use new scenarios/sessions for another experiment. Broader model validity, individual reasoning/evaluation and rankings remain outside this batch. No later batch is started automatically.
