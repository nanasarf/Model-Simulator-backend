# Bee World Batch 4A backend delivery

Implemented 2026-11-21 under the constrained Batch 4A directive. **Backend only.** The supported end-to-end path is the Honeyville Paired Quotation Laboratory: author/publish a compatible scenario, launch through the existing classroom/session workflow, read assigned roles/information, accept quotations through the existing HTTP action handler, execute the unchanged model under instructor control, and inspect released matching/price outcomes through Reflection/Completion.

The proposed fixed-one-unit, single-confirmed-submission/no-amendment policy in D3 was not explicitly approved. It remains unresolved and was not silently implemented. Native input bounds remain 0–10000 price and 1–1000 integer quantity. The laboratory requires exactly one buyer and one seller quotation at execution; missing or ambiguous multi-quotation sets block rather than invoking fallback or choosing first/last winners. This leaves a documented classroom-readiness limitation for amendments or accidental distinct-key resubmission. A clarification was requested; no approval was inferred from elapsed time.

## 1. Scope and model integrity

Reused `Economics.CompetitiveMarket` / `1.0.0`, `ISimulationModel`, the model/projector registries, frozen manifests, market authoring/drafts, existing roles/capabilities, `SubmitActionHandler`, `ExecuteRoundHandler`, serializable transactions, snapshots, execution claims, history, outbox and `SessionReadAccess`. No second runtime, Phaser-specific transaction service, dependency, database table or migration was introduced.

The model's initialization formulas, pair matching, midpoint calculations, mean price, surplus/tax/subsidy calculations, shocks and persisted result state are unchanged. `ValidateActionAsync` now checks JSON kinds before numeric extraction, converting malformed order types into normal invalid-input results rather than exceptions. All previously valid native quotation inputs retain their model meaning.

The new experience is an opt-in **scenario policy**, `Honeyville.PairedQuotation` version 1, not a new mathematical model. It permits only the existing two quotation actions, BUYER/SELLER roles, one decision period, one configured synthetic entry/unit per side, compatible Honeyville binding, standard structured phase graph, no policy controls, zero tax/subsidy/ceiling/floor, and no shocks. Submitted quantities are still native model inputs, not synthetic endowments or personal stocks.

## 2. Exact file inventory

Created:

| Path | Responsibility |
|---|---|
| `src/SimulationPlatform.Application/Abstractions/RuntimeCommandGuard.cs` | Transactional access/context/input/metric hooks used by the existing handlers |
| `src/SimulationPlatform.Application/Classrooms/ScenarioGameplayPolicy.cs` | Optional compiled versioned scenario policy interface, binding and fail-closed resolution |
| `src/SimulationPlatform.Application/Classrooms/GameplaySessionContracts.cs` | Internal authorized evidence context and reader interface; not an HTTP response |
| `src/SimulationPlatform.Application/World/WorldTemplateCatalog.cs` | Generic installed-template descriptor and catalog interface |
| `src/SimulationPlatform.Infrastructure/Persistence/EfRuntimeCommandGuard.cs` | Membership/status/team/ownership/context rechecks inside command transactions; scenario input constraints and safe metric selection |
| `src/SimulationPlatform.Infrastructure/Persistence/EfGameplaySessionReader.cs` | Repeatable-read student workspace context, own submissions/roles, entitled visible state and release/execution evidence |
| `src/SimulationPlatform.Infrastructure/Persistence/ReleasedSnapshotSelector.cs` | Shared source selection using existing durable Results/Discussion lifecycle events |
| `src/SimulationPlatform.Infrastructure/World/WorldTemplateCatalog.cs` | Deterministic installed compatibility lookup without economic dependencies |
| `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/PairedQuotationLabPolicy.cs` | Template, compatible scenario validation, native input validation, supported execution boundary, visible-state/metric allowlists and limitations |
| `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/MarketWorkspace.cs` | Versioned academic DTOs and model-specific student workspace projection |
| `tests/Tests.Unit/PairedQuotationLabTests.cs` | Matching/price reference cases, determinism, redaction, malformed inputs and serialization compatibility |
| `tests/Tests.Integration/PairedQuotationLabAcceptanceTests.cs` | Real-JWT/PostgreSQL HTTP laboratory, binding/privacy/lifecycle and concurrent retry acceptance |
| `docs/contracts/paired-quotation-v1.ts` | Machine-readable HTTP consumer types and examples |
| `docs/bee-world-paired-quotation-v1.md` | Frontend/API integration guide, lifecycle/errors/privacy/limitations |
| `docs/bee-world-batch-4a.md` | This delivery report |

Modified:

| Path | Change |
|---|---|
| `src/SimulationPlatform.Application/Classrooms/WorkflowContracts.cs` | Optional omitted-when-null role objectives and scenario gameplay binding |
| `src/SimulationPlatform.Application/Actions/SubmitAction.cs` | Optional expected round/phase; transactional guard and replay-equivalence checks |
| `src/SimulationPlatform.Application/Runtime/ExecuteRound.cs` | Transactional guard and supported input checks; lab response/event metrics allowlist while raw mathematical state is retained |
| `src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.cs` | Validate optional policy; prevent missing/ambiguous lab closure and premature release; shared snapshot selection and lab student redaction; release-gated student execution history |
| `src/SimulationPlatform.Infrastructure/Persistence/EfWorldBootstrapReader.cs` | Shared released source and safe lab context fields; retain bootstrap contract |
| `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/CompetitiveMarketAuthoring.cs` | Optional binding/lab selection, compatible template, validation/warning, authored objectives and conditional information grants through publication |
| `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/CompetitiveMarketModel.cs` | JSON-kind validation only; no equation or allocation change |
| `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/World/CompetitiveMarketWorldProjector.cs` | Optional deterministic period/result/status indicators, safely handling absent/null result period |
| `src/SimulationPlatform.Api/WorldFoundationEndpoints.cs` | Authorized installed-template catalog |
| `src/SimulationPlatform.Api/CompetitiveMarketEndpoints.cs` | Authorized student workspace endpoint |
| `src/SimulationPlatform.Api/Program.cs` | DI registrations, additive request fields, stale-context 409 mapping |
| `docs/model-simulator-educational-foundations.md`, `docs/honeyville-nectar-market-scenario-design.md`, `docs/bee-world-batch-4a-proposal.md`, `docs/bee-world-architecture-proposal.md` | Implementation-status references, preserving the educational principles and dated design history |

The pre-existing changes to `docs/classroom-session-workflow.md`, `EfClassroomWorkflow.Lobby.cs` and `ClassroomSessionLobbyTests.cs` were preserved and are not part of this batch. No frontend, presence implementation, package/project file, migration or unrelated source was modified.

## 3. Scenario binding and role objectives

Instructor-only `GET /api/v1/world/templates?modelIdentifier=...&modelVersion=...` exposes installed exact-compatible bindings. The installed descriptor is Honeyville for CompetitiveMarket 1.0.0. Unsupported model/version combinations return an empty list. Market authoring accepts optional `world` and `pairedQuotationLaboratory`; incompatible template/projector/schema/hash/version combinations cannot publish through this authoring path.

The existing draft APIs now offer `HONEYVILLE_PAIRED_QUOTATION`. Publication preserves `World`, the gameplay policy binding, each authored role's objectives and actual capability grants. Existing manifest publication/hash/freeze storage handles session creation; later versions do not rewrite old sessions. Null additions are omitted from manifest/role JSON, preserving old fixtures. Generic legacy manual publication retains its prior structural binding/unavailable-projector behavior; the new lab policy enforces exact compatibility. Existing unbound scenarios remain unbound.

Role objectives are only authored data. They are not inferred from BUYER/SELLER labels or team results and are not evidence of student reasoning. An old absent objective remains null; an authored empty list remains empty. The template supplies explicit editable objectives only when an instructor selects it.

## 4. Academic HTTP contract and non-spatial access

New Student endpoint: `GET /api/v1/economics/competitive-market/sessions/{id}/workspace`, with active membership and own team resolution. It requires the opted-in laboratory binding; legacy workflows retain their existing APIs. The version-1 response contains session/scenario/model/world identity, own account/team/role/objectives, decision period, available actions/inputs, own submission receipts, entitled schedules, factual execution/release status, correctly originated results, limitations and session version.

Canonical submission remains `POST /api/v1/sessions/{id}/actions`, not a new world transaction endpoint. Optional `expectedRound`/`expectedPhase` become required for the new opt-in policy and remain optional for legacy scenarios. BUYER submits `SUBMIT_BUYER_BID`; SELLER submits `SUBMIT_SELLER_ASK`; payload remains numeric price and integer quantity. Identity/role/team/membership/status/phase/model validation, idempotency and transaction handling are reused and strengthened at the composed application boundary.

Neither workspace reads nor submissions consult Phaser, assets, presence, avatar speed, world SignalR, position or proximity. Building interaction can later open this same ordinary HTTP workspace. Failure of optional world projection does not prevent academic decisions.

## 5. Decision and result lifecycle

Accepted HTTP 202 means a recorded quotation, not execution or a personal trade. Identical-key retries return the same submission when access/context identity matches; changed payload/context under the key conflicts. Stale new-period context returns `decision.stale` (409). Concurrent duplicate requests commit once, with the existing conflict/retry path where necessary.

Instructor close/execution use the actual phase/readiness infrastructure. A buyer and seller quote must both exist before lab closure; unresolved multiple quotations block. Execution validates current owner/session/team/Running status and active participant/assignment inputs. Paused execution is rejected. All team markets must finish before Results publication; manual early release is rejected.

The workspace separates own submission status, this team's current-period execution status, session phase and released source period. An executed team can report `awaiting-release` while returning no numeric result. Results release is evidenced by the existing durable phase event, not a content hash or presence revision. Snapshot selection is shared across workspace, student recovery and bootstrap. Current outcomes remain available in Reflection/Completed; old results are not labeled as current. Legacy phase-based behavior is preserved where no gameplay binding exists, with recorded release evidence additionally retaining already-released Reflection outcomes.

Released results contain period, match/no-trade, exact decimal price text where a trade exists, quantity exchanged and unmatched order quantities. No-trade uses null workspace price rather than misrepresenting the model's numeric zero sentinel; an actual matched zero-price pair remains distinct. Source/result period inconsistency returns an explicit error instead of inventing an association.

## 6. Visibility and projection integrity

New market publications now honor `SeePrivateInformation`: only true grants the role's mapped own-side information capability. Existing frozen assignments retain their stored grants. The capability exposes the full configured own-side synthetic schedule; it is not a private personal wallet/value assignment. Counterpart information is not granted.

The workspace is private/no-store and includes only own submissions and safely released aggregates. For opted-in lab sessions, generic student recovery also strips raw transactions, quote-derived surplus, unsupported causal explanations and other non-allowlisted result fields. Student history no longer leaks execution metrics before release. Numeric lab execution receipts/history metrics include only price and quantity. Raw authoritative snapshots remain unchanged for existing owned-instructor diagnostic inspection; those legacy welfare fields are not validated teaching indicators. No private economic data is sent over presence or public session invalidation.

The existing deterministic projector retains its allowlisted results and adds optional laboratory `decisionPeriod`, `resultPeriod` and `periodStatus`. Source `round` remains the source model round; before any result it may be zero while decision period is one. Absent result-period data is handled without throwing. No wallets, inventory, production, employment, welfare, personal profit, inflation or assessment indicators are added. There are no new economic SignalR events or durable world delta streams.

## 7. D1–D8 disposition under this authorization

| Decision | Mapping / unresolved boundary |
|---|---|
| D1 scope | Approved by this directive: paired quotation/matching interpretation, not proof of competitive equilibrium or full strategic-market validity |
| D2 topology/roles | Approved paired BUYER/SELLER roles in independent team markets. GOVERNMENT/policy experiments and classroom-wide trading excluded |
| D3 opportunities/revisions | **Unresolved:** no approval inferred for fixed quantity one or first-confirmed/no-amendment semantics. Native input bounds retained. Multiple distinct quotes block execution; no first/last winner, withdrawal or rewrite is invented. Explicit review remains necessary before broad classroom deployment |
| D4 disclosure/release | Backend-enforced own-side capability toggle and aggregate-only new student workspace; no raw counterpart quotes/valuations/costs. Results retained after release through Reflection/Completed. Broader deliberate post-round quote transparency and configurable disclosure modes remain unapproved/excluded |
| D5 academic claims | Approved matching, executed quantity and implemented price only; explicit limitations and no-trade interpretation. Welfare, personal outcomes, equilibrium, policy and shock claims excluded |
| D6 model repair/ties | No math/clearing/tie repair. General multi-order/tie mechanics excluded from lab execution; future corrections require separate validation/versioning. JSON-type rejection is an input-validation fix, not new economics |
| D7 reasoning/evaluation | No proposal/approval evidence, prediction scoring, evaluator execution, individual quality inference or ranking. Instructor discussion/worksheet work is external and not fabricated as platform evidence |
| D8 fairness/accessibility | Ordinary HTTP access, instructor readiness/close/pause, no proximity or speed requirement, no automatic deadlines/technical-failure penalties. Expanded accommodations/late-work/revision mechanisms require explicit design |

## 8. Validation results

Final code build: **Release passed, zero errors**. Full suites: **138 unit**, **6 architecture**, **135 integration** tests passed, zero failures/skips in the final runs (**279 total**). Full PostgreSQL/container integration duration: approximately 2m09s. The independent TypeScript consumer file passed strict `tsc --noEmit`; no frontend source was edited. Whitespace checks passed with Git LF/CRLF notices.

```powershell
dotnet build SimulationPlatform.slnx --configuration Release --no-restore
dotnet test tests/Tests.Unit/Tests.Unit.csproj --configuration Release --no-build --no-restore
dotnet test tests/Tests.Architecture/Tests.Architecture.csproj --configuration Release --no-build --no-restore
dotnet test tests/Tests.Integration/Tests.Integration.csproj --configuration Release --no-build --no-restore -- xUnit.ParallelizeTestCollections=false
node ../ModelSimulator-frontend/Model-Simulator-frontend/node_modules/typescript/bin/tsc --noEmit --strict --target es2022 --module nodenext docs/contracts/paired-quotation-v1.ts
```

New unit cases verify positive/no-trade/equal/zero-price matching, unequal quantities, the existing unweighted aggregate price, deterministic projection, unsupported result exclusion, malformed/out-of-range JSON rejection and legacy role serialization. New PostgreSQL tests exercise authenticated catalog access, invalid bindings/policies/shocks, frozen binding/objectives, toggled private information, own-team workspace, buyer/seller decisions, cross-role/team rejection, stale/missing context, duplicate/concurrent submissions, paused instructor execution, all-team release, unreleased history/bootstrap protection, correct Reflection/Completed results, no-trade interpretation and fail-closed ambiguous quotation sets. Existing session, model, attribution and multiplayer suites pass unchanged.

The initial PostgreSQL attempt could not connect because Docker/PostgreSQL were offline. Docker Desktop was started hidden and the repository's existing `modelsimulator-backend-postgres-1` container started; no unrelated containers were altered. Subsequent targeted tests exposed/fixed null optional projection metadata and a stale test request scope; final suites passed. No live frontend/classroom smoke or capacity benchmark is claimed.

The existing dependency graph reports NU1902/NU1903 warnings for System.Security.Cryptography.Pkcs/Xml and SSH.NET, plus the existing xUnit2002 warning. No package/project dependency file was changed. These warnings remain separate maintenance work.

## 9. Frontend handoff and remaining classroom work

Consume [paired-quotation-v1.ts](contracts/paired-quotation-v1.ts) and the [integration guide](bee-world-paired-quotation-v1.md). Create conventional accessible React forms using the existing HTTP API, with an optional Honey Market entry point. Refresh workspace/state/bootstrap after submission and authorized lifecycle invalidation. Keep receipt, execution, release and originating period distinct. Show no-trade text, accurate price labels and limitations. Never hide required work behind a building visit or movement lease.

Before declaring the first complete classroom laboratory ready: resolve D3 and its recovery/amendment expectations; implement/review the frontend workspace in a separate batch; run live authenticated buyer/seller browser acceptance; verify instructor usability, accessibility and realistic classroom performance. Do not expose welfare/policy/shock or generalized tie/allocation experiments until separately validated. Recommendations/evaluation remain future work with auditable decision-time evidence; this batch does not create scores or proceed to Batch 4B.
