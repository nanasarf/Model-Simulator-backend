# Bee World: existing platform audit

Audited 2026-11-07. Baseline HEAD: `f6979a88986498b7666b3b44355f90a30a274357` plus the existing, uncommitted classroom/lobby/participant changes. This is a working-tree audit, not a claim about HEAD alone. Those changes were preserved. No game implementation or migration was added by this audit.

Implementation addendum, 2026-11-14: [Batch 3A](bee-world-batch-3a.md) adds a dedicated world SignalR hub using the existing JWT/Identity/session-access infrastructure, bounded in-memory presence and server navigation validation. See the [v1 protocol](bee-world-presence-v1.md) for current contracts, polling-based lifecycle cleanup and single-instance limitations. The historical findings below remain dated audit evidence; this addendum does not imply multiplayer frontend integration or economic proximity authorization.

Educational alignment addendum, 2026-11-20: [foundations](model-simulator-educational-foundations.md), [source-grounded market scenario](honeyville-nectar-market-scenario-design.md), and [revised Batch 4A proposal](bee-world-batch-4a-proposal.md) govern future work. Essential academic actions must not be proximity/presence gated. Current market execution does not implement such gates, personal wallets or individual transaction attribution. Source review additionally confirms: independent per-team markets; submitted quotes used in recorded surplus; fallback-only shock effects; unchecked per-order endowments/counts by default; unordered equal-price inputs; market authoring omits world binding and role objectives and ignores its private-information toggle; Results/Discussion release checks do not cover Reflection/Completed; status/membership prechecks need transactional review. These are documented readiness findings, not runtime fixes or newly executed model tests. Assessment and numerical welfare claims remain restricted pending evidence and academic validation. Earlier references to trusted economic proximity below are superseded as development requirements.

Read with [research](bee-world-open-source-research.md) and [architecture proposal](bee-world-architecture-proposal.md). Paths below are relative to the backend unless marked frontend. Findings describe inspected source; risks explicitly identify interpretations requiring tests.

## 1. Solution and dependencies

`SimulationPlatform.slnx` contains seven production projects, three test projects, and `tools/AiScenarioBenchmark`. All inspected project files target `net10.0`.

| Project | Actual responsibility and references |
|---|---|
| `src/SimulationPlatform.Domain` | Definitions, `SimulationSession`, phase transitions, role/action/event/snapshot records; no economics reference |
| `src/SimulationPlatform.Simulations.Core` | JSON-based model contracts and blueprint validation; no Phaser dependency |
| `src/SimulationPlatform.Application` | Action/round use cases, workflow abstractions, declarative rule engine, AI-assisted authoring; references Domain and Simulations.Core |
| `src/SimulationPlatform.Infrastructure` | EF/Npgsql persistence, transactions, model registry, outbox, provider integrations; references Application/Core/Domain/Identity |
| `src/SimulationPlatform.Identity` | ASP.NET Identity, JWT, refresh tokens, resource authorization |
| `src/SimulationPlatform.Simulations.Economics` | SupplyDemand, ShortRunMacro, CompetitiveMarket, model-specific authoring/gameplay/analytics; references Application/Core |
| `src/SimulationPlatform.Api` | Minimal APIs, composition root, `SessionHub`, integration-event publisher; composes the above |
| `tests/Tests.Unit`, `tests/Tests.Integration`, `tests/Tests.Architecture` | xUnit 2; integration uses ASP.NET test hosting, PostgreSQL and Testcontainers |

EF Core and Npgsql provider references are 10.0.0; API JWT package is 10.0.0, Swashbuckle 10.2.3. Identity is separate from `PlatformDbContext`. The modular monolith is a suitable deployment boundary.

## 2. Model contracts, registration, and execution

Source: `src/SimulationPlatform.Simulations.Core/Contracts/SimulationContracts.cs`.

`ISimulationModel` exposes `Descriptor`, `InitializeAsync`, `ValidateActionAsync`, `ExecuteRoundAsync`, and `GenerateVisibleStateAsync`. Inputs/outputs use `JsonElement`; descriptor selects identifier plus version. `RoundExecutionContext` contains state, ordered-by-caller actions, seed, and round. `RoundAction` contains only code and payload: actor/team identities are not carried into model execution.

`src/SimulationPlatform.Infrastructure/SystemServices.cs`: `SimulationModelRegistry` builds a dictionary keyed by `(Identifier, Version)` and fails unresolved versions. `Program.cs` registers SupplyDemand, ShortRunMacro, and CompetitiveMarket as singleton implementations. There is no discovered dynamic assembly upload mechanism. Preserve this trusted, compile-time registration approach.

`src/SimulationPlatform.Application/Actions/SubmitAction.cs`:

1. `SubmitActionHandler` runs within `ITransactionRunner`.
2. Requires an idempotency key; checks prior submission by user/key and deep-compares the request.
3. Loads session, frozen scenario, unrevoked assignment; validates team, scenario action, capability, phase, declarative rules, and model payload against latest team snapshot.
4. Adds immutable-style submission and `ActionSubmitted` event. Persistence queues `ActionSubmissionStatusChanged` in the same unit of work.

`Program.cs`'s HTTP action endpoint separately enforces authenticated Student, active participation/team membership and session status `Running`; identity comes from claims. **These guards are split across endpoint and handler.** A future world transport must use a shared orchestration boundary containing all of them, not invoke the handler assuming it checks membership/status itself.

`src/SimulationPlatform.Application/Runtime/ExecuteRound.cs`:

1. Instructor endpoint checks owned session; handler accepts Locked/Simulation phases.
2. Claims unique session/team/round execution and loads latest team snapshot/actions.
3. Derives seed using SHA-256 of session seed, team, round; invokes pinned model.
4. Persists snapshot, execution completion, metrics event and audit; transitions to Results when all teams complete.
5. One serializable transaction commits the operation. Model failure before commit rolls back persisted changes.

Important gaps: `EfRuntimeStore.GetRoundActionsAsync` has no `OrderBy`, so stable input order is not guaranteed. `BitConverter.ToInt32` is platform-endian; define an explicit byte order for cross-platform deterministic reconstruction before promising it. Existing `RoundAction` cannot support per-user settlement without a separately versioned model-contract change. Do not add that change just to animate the world.

## 3. Scenario authoring and persistence

Sources: `Application/Classrooms/WorkflowContracts.cs`, `Application/Classrooms/ScenarioAuthoringContracts.cs`, `Infrastructure/Persistence/EfScenarioDraftStore.cs`, `EfClassroomWorkflow.cs`, `Simulations.Core/Authoring`, `Simulations.Economics/Authoring/BlueprintAdapters.cs`, and API `AuthoringEndpoints.cs`, `ScenarioProposal*`, `AiScenarioEndpoints.cs`.

`ScenarioManifest` already includes pinned model/configuration versions, configuration JSON, phases, allowed transitions, roles/capabilities, actions/constraints, rules, readiness phases, maximum rounds and presentation metadata. Reuse it; do not create a second scenario orchestrator aggregate.

`definitions.scenario_drafts` tracks mutable content, status, optimistic version and published-version link. `definitions.scenario_versions` stores model version, configuration, manifest JSON/hash, publication time, and unique definition/version. Publishing validates and freezes a new version. `runtime.session_manifests` copies the manifest/hash when creating a session. Later draft changes therefore need not mutate running sessions.

Model-specific services support templates, draft create/update/clone/archive, validation, preview and publication. AI-assisted proposals have revisions, validation and approval workflows. World binding must participate in these validation/publish/freeze paths, including manually published manifests; an AI presentation hint alone must never grant capabilities. Declarative rule evaluation is already available; keep world metadata data-only and reject uploaded scripts, assemblies or expression code.

## 4. Classroom, session, role and student lifecycles

Sources: `Api/ClassroomEndpoints.cs`, `Infrastructure/Persistence/EfClassroomWorkflow.cs`, `EfClassroomWorkflow.Lobby.cs`, `Domain/Runtime/RuntimeRecords.cs` and `Application/Classrooms/WorkflowContracts.cs`.

Current flow: course/classroom ownership → classroom join code/request → instructor approval/enrollment → classroom session listing → join open Draft session → team/role selection or instructor assignment → readiness → instructor start. `SetSessionOpenAsync` controls admission, independently from Running/Paused state. Participant episodes retain Active/Left/Removed history. Active participation and current unrevoked assignment are necessary for new actions. Classroom soft deletion filters sessions from normal queries.

**Prior-development claim corrected:** `/session-join-requests` and `/session-joins` explicitly invoke `RejectLegacySessionJoin`; do not build Honeyville around a legacy session join code. Preserve the classroom-code/open-session flow in the working tree.

Session status and model phase are distinct. Status follows Draft/Running/Paused/Completed; CompetitiveMarket phases are Briefing/Decision/Locked/Simulation/Results/Reflection/Completed. Instructor services enforce ownership, setup/readiness and allowed transitions. Read-only completed-session access must follow existing permissions. Do not invent a universal continuous tick for the mathematical models.

Roles are scenario-defined, and assignments carry capability JSON. CompetitiveMarket authoring creates BUYER/SELLER/GOVERNMENT slots with minimum/maximum 1 per enabled role per team. Therefore 30 students are not automatically 30 agents in one market; teams currently have separate mathematical state. A 30-person shared market would require explicit scenario/model work. First slice: team-isolated Honeyville instances with the existing role capacity; instructor can inspect all teams.

## 5. Actual CompetitiveMarket behavior and academic limitations

Sources: `Simulations.Economics/CompetitiveMarket/CompetitiveMarketModel.cs`, `CompetitiveMarketTypes.cs`, `CompetitiveMarketAuthoring.cs`, `CompetitiveMarketGameplay.cs`.

Identifier/version: `Economics.CompetitiveMarket` / `1.0.0`. Supported actions: `SUBMIT_BUYER_BID`, `SUBMIT_SELLER_ASK`, `SUBMIT_MARKET_PREDICTION`. Authoring exposes these during Decision. Capability codes include MARKET_SUBMIT_BID/ASK/PREDICTION and role-specific information views.

The model sorts bids descending and asks ascending and matches quantities in a round. Missing bid/ask sides fall back to configured synthetic agents. Transactions record valuations, costs, price and quantity, without participant IDs. State has configuration, synthetic buyer/seller information, last result and history. There are **no persistent wallets, per-player inventories, physical production facilities, delivery vehicles or instant purchases**. Display market activity and units exchanged, not owned stock balances or settled personal wealth.

Academic review is needed before making strong welfare claims:

- Result `Price` is an unweighted mean of transaction prices; the explanation mentions a marginal matched midpoint. The executed rule and label should agree.
- Ceiling/floor handling clamps transaction prices after checking bid against effective ask; inspect whether binding controls can produce prices outside willingness-to-pay/cost bounds.
- Surplus/tax/subsidy accounting and deadweight-loss/potential calculations need reference examples; current formulas should not become accepted educational truth merely through attractive visualization.
- Submitted order quantity is bounded to 1–1000 but not allocated to a particular participant's endowment. Different idempotency keys can create multiple orders unless scenario rules constrain counts.
- `GenerateVisibleStateAsync` restricts buyer/seller information by capabilities but returns `lastResult`, whose transactions include valuations/costs. Determine whether post-round disclosure is intended; never publish these private fields through generic public indicators by accident.

These are source-based risks, not assertions that tests have demonstrated every failure. Fix confirmed mathematical behavior in an explicitly versioned model release and retain old executable versions for existing sessions.

## 6. Realtime and frontend integration

`Api/Program.cs`: `[Authorize] SessionHub` at `/hubs/sessions`; methods `JoinSession(Guid)` and `LeaveSession(Guid)`, disconnect cleanup. Join validates active student membership or instructor ownership. Connections join `session:{id}`; `SessionConnectionRegistry` tracks user/session/connection IDs in-process.

`SignalRIntegrationEventPublisher` consumes outbox payloads, evicts departed/removed participant connections and sends `SessionAccessRevoked`. For normal changes it broadcasts only `SessionStateChanged { messageId, payload: { sessionId } }`. This intentionally avoids private payload disclosure. There are no movement methods, revision deltas, proximity rules or world snapshots today. Existing groups mix teams: world state/presence must use additional server-authorized team-instance groups.

Frontend exists at `../ModelSimulator-frontend/Model-Simulator-frontend`. Inspected package manifest declares React/ReactDOM `^19.1.0`, Vite `^6.3.6`, TypeScript `~5.9.2`, React Query `^5.90.0`, SignalR client `^8.0.7`, router 7, Vitest 3. These are declared ranges, not verified installed versions. No Phaser dependency in that manifest.

`src/lib/signalr/session-connection.ts` already owns a connection per mounted session, automatically reconnects, re-joins and calls authorized HTTP recovery. React Query is already available for requests. `src/lib/api/client.ts`, `query.ts`, `concurrency.ts`, and `src/lib/permissions/index.ts` are integration points. Reuse connection lifetime and invalidation mechanisms; do not send rendering coordinates through React state each frame. SignalR 8-client/.NET 10-server compatibility should be exercised with the intended pinned versions before deciding an upgrade is needed.

## 7. Persistence, transactions, concurrency and recovery

Sources: `Infrastructure/Persistence/PlatformDbContext.cs`, `EfRuntimeStore.cs`, `EfTransactionRunner.cs`, `Infrastructure/Outbox/OutboxDispatcher.cs`.

Verified constraints include unique user/idempotency key, session/team/round snapshot and execution, filtered active participant membership, active role assignment tuple, scenario definition/version, plus session/participant/draft optimistic concurrency tokens. EF/Npgsql stores manifests/state/events as `jsonb`. `EfTransactionRunner` starts Serializable under EF execution strategy. Serialization conflicts and unique violations map to HTTP 409 in API middleware; this does not itself prove a safe fresh-context retry after every failure.

Outbox claims up to 50 due records using `FOR UPDATE SKIP LOCKED`, claim ID and two-minute lease; publishes then saves processed status; exponential retry caps at 300 seconds. Delivery is at least once. A publish-success/process-crash window duplicates messages. Parallel workers, retries, timestamp ties, or lease expiry can reorder them. A generic invalidation tolerates that; ordered world deltas must do their own sequencing and gap recovery.

Events and snapshots are appended by services; the inspected DbContext/migrations do not establish a database immutability trigger or a SaveChanges append-only guard for these tables. Distinguish application convention from storage enforcement. Events have a database-generated global identity `Sequence` and unique `(SessionId, Sequence)`: gaps within one session are normal and do not establish contiguous session revisions or commit order.

Recovery uses persisted session rows and snapshots, not a general event-fold engine. `RecoverAsync` filters active participant, own assignments/submissions and visible model state; it gates current-round snapshots until released phases. Instructor history/inspection and model-specific replay exist. `CompetitiveMarketGameplay.ReplayAsync` builds latest team consoles from inspection rather than offering a frame-by-frame reconstruction of all historical states. Movement replay is absent. Do not describe this as full event sourcing with deterministic reconstruction from events alone.

## 8. Existing HTTP surfaces to reuse

| Surface | Source and usage |
|---|---|
| `/api/v1/models` | Program: model descriptors |
| Classroom admission, session/lobby/team/role/readiness | `ClassroomEndpoints.cs`; `GET /classrooms/{id}/sessions`, `GET /sessions/{id}/lobby`, `POST /sessions/{id}/join` |
| Session start/pause/resume/phase | `/sessions/{id}/commands/*`; preserve instructor ownership |
| `GET /sessions/{id}/state`, `/history` | Authorized recovery/history via workflow |
| `POST /sessions/{id}/actions` | Existing Student command, `Idempotency-Key`, 202 accepted submission |
| `POST /sessions/{id}/rounds/current/execute` | Owned instructor execution, team and execution ID |
| CompetitiveMarket authoring/console/replay | `CompetitiveMarketEndpoints.cs` |
| Macro authoring/gameplay/analytics | `AuthoringEndpoints.cs`, `MacroGameplayEndpoints.cs` |
| General scenario discovery/proposals/AI | `ScenarioDiscoveryEndpoints.cs`, `ScenarioProposalEndpoints.cs`, `AiScenarioEndpoints.cs` |

Swashbuckle is present. No generated-TypeScript pipeline was established by the inspected frontend API files. Add generation for new DTOs deliberately; SignalR event schema generation also needs an explicit contract source.

## 9. Verification baseline

- `dotnet build SimulationPlatform.slnx --no-restore`: passed, zero errors. Two NU1903 warnings identify SSH.NET 2024.2.0 in the integration test dependency graph (GHSA-mggc-4xg6-vcxf and GHSA-q939-rpr3-3284); no dependency changes made.
- Unit tests: 107 passed, zero skipped/failed.
- Architecture tests: 5 passed, zero skipped/failed. These already check economics isolation in core layers.
- PostgreSQL integration suite: 123 passed, zero skipped/failed, approximately 1m21s test duration; existing suite run against Docker-backed test infrastructure after the successful build.
- No frontend build, browser gameplay test, benchmark, production database migration, or world capacity measurement was performed. The proposed world code does not exist yet.

Priority gaps for review: model academic correctness; guard reuse across transports; team-versus-session world scope; release/privacy policy; explicit source/world revisions; deterministic action ordering; replay claims; invalidation recovery races; trusted proximity; and outbox failure isolation. Existing runtime functionality should be extended at these boundaries, not rebuilt.

## 10. Individual attribution and evaluation audit addendum

Additional requirement audited against the working tree on 2026-11-07. This addendum is a source inspection and proposal update, not an implemented grading subsystem. See architecture sections 15–16 for contracts, database/API additions, rubric and staged implementation.

| Evidence or existing service | Verified source | Reuse and limitation |
|---|---|---|
| Accepted decision authorship | `Domain/Runtime/RuntimeRecords.cs`: `ActionSubmission`; `Application/Actions/SubmitAction.cs`; `Persistence/EfRuntimeStore.cs` | Submission ID, user, session/team, round, role-assignment ID, action code, exact payload, phase/time and idempotency key are recorded. This proves the authenticated submitting account, not who originated a collaborative idea. Retries return the same submission. |
| Action event authorship | `SubmitActionHandler` appends `ActionSubmitted` with actor and submission ID | Useful cross-reference; preserve actor versus subject semantics. An instructor's RoleAssigned event is not an action by the assigned student. |
| Historical roles | `RoleAssignmentRow` plus `20261012090000_RoleAssignmentHistory` | Retains assignment IDs, role code, team, capability JSON and assigned/revoked times. Join a submission to its exact historical assignment, not the student's current role. Missing/inconsistent references must be reported, not guessed. |
| Participant episodes | `ParticipantRow`, `EfClassroomWorkflow.cs`, `.Lobby.cs` | Retained episodes help explain participation/absence. `InspectAsync` currently returns active participants and unrevoked assignments only, so it is insufficient as the sole historical individual-attribution reader. Use a scoped retained-history query; never erase contributions because the student left. |
| Scenario objectives | `CompetitiveMarketAuthoring.cs`: `CompetitiveMarketRole.Objectives` versus `Manifest(...)` | Draft contains role objectives and `SeePrivateInformation`, but published `RoleManifest` carries code/name/capacities/capabilities, not objectives. Presentation preserves global learning objectives and assessment dimensions, not role objective lists. Do not recover immutable historical objectives from today's mutable draft. The authoring role mapping also grants its view capability without consulting `SeePrivateInformation`; historical entitlement must come from the actual frozen capabilities. |
| Available information | `EfClassroomWorkflow.RecoverAsync`, `CompetitiveMarketModel.GenerateVisibleStateAsync` | Role view may contain entire synthetic buyer/seller arrays. No exact view/context-at-decision snapshot, personalized buyer/seller identity, delivery receipt or proof of information read is persisted. Reconstructable entitlement is distinct from verified delivery or understanding. |
| Observed consequences | Model snapshots, `ExecutionRow`, `ExecuteRoundHandler` | Exact aggregate result can be linked to team/round, subject to release policy. `RoundAction` drops submission/user/role IDs and `MarketTransaction` has no order/student IDs. Quantity/price similarity does not establish an individual's fill, profit or causal contribution. No explicit immutable execution-input manifest is present. |
| Prediction evidence | `MarketPrediction` in `CompetitiveMarketTypes.cs`; validation/execution in `CompetitiveMarketModel.cs` | Individual submitted price/quantity/shortage-surplus/welfare/explanation strings are observable. Prediction text is not consumed by the market-clearing branches or automatically graded. Parseability/non-null validation is not proof of reasoning quality. |
| Proposals/approvals | `ScenarioProposal*` API services versus market action set | Existing proposals/approvals concern instructor scenario authoring, not student team decision proposals or endorsements. CompetitiveMarket supports no student proposal→approval→submission workflow. Never manufacture those stages from authoring approvals or infer collaborators from team membership. |
| Existing learning analytics | `Macroeconomics/MacroLearningAnalytics.cs` | `IMacroLearningAnalytics` provides instructor reports/exports; preserve its endpoints. It is model-specific, query-time aggregation, not a versioned individual evaluation record store. See risk below. |
| Assessment comments | `Application/Assessment/AssessmentCommentContracts.cs`, `Persistence/EfAssessmentCommentStore.cs` | Reuse owner authorization, idempotency/audit conventions and existing comments. Allowed target types are Student/Role/Team/Session; edits overwrite text while incrementing Version. No original comment text revisions, typed evaluation target, private student feedback release, or automated-result override history is implemented. Target existence is not established by its target-type check alone. |

**Existing analytics validity risk:** `MacroLearningAnalytics.Slice` selects a student's non-prediction action-code set, then selects report assessments across all inspected team/round snapshots by action code. This can conflate another team's or round's assessment with that student. It also assigns all snapshot objectives/conflicts and a final snapshot OutputGap-derived score to student slices. Identical collective metrics are therefore not evidence of identical individual reasoning. Current-role selection and active-participant enumeration can additionally omit historical contributors. These are verified code paths, not a claim that a new failing test was executed. Keep the existing API intact but do not feed these values into the new individual rubric or any leaderboard; isolate and correct them in a separately tested analytics change.

CompetitiveMarket 1.0.0 currently supports reliable attribution of **accepted bids, asks and prediction submissions to the submitting account and historical assignment**. It does not support attributing proposal authorship, approval decisions, individual endowments, exact trade settlement, unrecorded explanations, peer influence, information actually read, or marginal welfare contribution. Default rubric findings for those are `InsufficientEvidence` or `NotApplicable`, never numeric zero. No-action evidence alone cannot distinguish nonparticipation from an unavailable opportunity or an off-platform discussion.

New prerequisite gaps: frozen objective/rubric assignments, immutable information/constraint context, explicit execution input membership and optional future provenance stages. These should be added without changing existing market outcomes. Evaluation runs must have independent model/evaluator/rubric/evidence versions and append-only instructor review history. Evaluators must never write authoritative submissions, snapshots or market state.
