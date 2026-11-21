# Bee World foundation — Batch 1 implementation

Scope: additive backend foundation and read-only submitting-account attribution. No movement, NPCs, inventory, new transactions, equations, scoring, ranking, leaderboard, frontend changes, paid dependencies or database migration.

Educational alignment, 2026-11-20: this historical delivery remains unchanged. The [educational foundations](model-simulator-educational-foundations.md) supersede earlier future proximity-gating suggestions. Attribution still means submitting account only; current welfare fields and role-objective/disclosure metadata do not establish validated individual performance. Binding authoring and Reflection release gaps are carried into the [revised Batch 4A proposal](bee-world-batch-4a-proposal.md), which remains unimplemented and pending approval. Test results below are the original batch results, not a new readiness validation.

## Exact source file inventory

Created:

- `src/SimulationPlatform.Simulations.Core/World/WorldContracts.cs`
- `src/SimulationPlatform.Application/World/WorldBootstrapContracts.cs`
- `src/SimulationPlatform.Application/Assessment/DecisionAttributionContracts.cs`
- `src/SimulationPlatform.Infrastructure/World/WorldProjectorRegistry.cs`
- `src/SimulationPlatform.Infrastructure/Persistence/SessionReadAccess.cs`
- `src/SimulationPlatform.Infrastructure/Persistence/EfWorldBootstrapReader.cs`
- `src/SimulationPlatform.Infrastructure/Persistence/EfDecisionAttributionReader.cs`
- `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/World/CompetitiveMarketWorldProjector.cs`
- `src/SimulationPlatform.Api/WorldFoundationEndpoints.cs`
- `tests/Tests.Unit/WorldFoundationTests.cs`
- `tests/Tests.Integration/WorldFoundationAcceptanceTests.cs`
- `docs/bee-world-batch-1.md`

Modified:

- `src/SimulationPlatform.Application/Classrooms/WorkflowContracts.cs`: optional `WorldBinding` at the end of `ScenarioManifest`, omitted on serialization when null.
- `src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.cs`: binding structure/schema validation at existing publication boundary.
- `src/SimulationPlatform.Api/Program.cs`: DI registrations and endpoint mapping only for this batch; pre-existing user changes preserved.
- `tests/Tests.Architecture/DependencyTests.cs`: renderer/model independence checks.
- `docs/bee-world-architecture-proposal.md`: implementation-status link to this report.

Existing classroom/lobby/participant edits and migrations were already present before this batch and are not attributed to it. CompetitiveMarket equations and existing model runtime interfaces were not changed.

## Interfaces and responsibility

| Interface / service | Responsibility |
|---|---|
| `IWorldProjector` | Pure, synchronous transformation from a model-generated visible view to generic regions/entities/cues; exact descriptor and binding compatibility. No persistence or model execution. |
| `IWorldProjectorRegistry` | Optional resolution by exact model ID/version and projector ID/version, followed by template/schema/hash support. Unknown combinations return null; duplicate registrations fail at construction. |
| `IWorldBootstrapReader` | Authorized, consistent, read-only snapshot bootstrap from frozen binding and released team source; no cache/revision allocation. |
| `IDecisionAttributionReader` | Authorized paginated attribution of existing accepted submissions, with historical assignment and explicit evidence limitations. |
| `SessionReadAccess` | Shared owned-course instructor / active-participant student boundary for the two new readers; same scope conventions as existing workflow recovery. Not a new session lifecycle. |

Core DTOs include versioned binding, transform, region, visual, indicator, entity, cue, projection result and snapshot. There are no Phaser types or economic properties in Core. Indicator values are invariant decimal text to preserve precision in JavaScript. Snapshot creation orders entities/regions/indicators ordinally, rejects duplicates/invalid references/unsafe visual keys, bounds counts/serialized size and computes a deterministic SHA-256 content hash.

The registered CompetitiveMarket projector supplies a versioned bootstrap market board with a single region. It allowlists round and released price/quantity/unmatched-demand/supply indicators. It excludes private buyer/seller information, raw transaction valuations/costs, configuration, personal trade claims and unvalidated welfare displays. It emits no historical cues during bootstrap. `WorldProjectionContext.VisibleModelState` is an internal trusted-plugin input: existing model visibility can still include private result details, so it must never be serialized wholesale; the adapter is the public-field allowlist boundary.

## HTTP contracts

All new responses use camelCase and `Cache-Control: private, no-store`.

### `GET /api/v1/sessions/{sessionId}/world/bootstrap`

Authenticated Student, Instructor or Administrator. Students must be active session participants and cannot select a team using query parameters. Instructors/admins use owned-session access and explicitly select a team with `?teamId=...`; this does not broaden existing ownership rules.

Response shape: `{ protocolVersion: 1, status, snapshot }`.

- `ready`: full generic snapshot for the authorized team.
- `not-bound`: frozen scenario has no world binding; snapshot null. Legacy models/sessions remain valid.
- `team-required`: owned instructor session has a binding but no team selected, or participant has no team yet.
- `projector-unavailable`: optional model/projector/template/schema combination is unsupported; snapshot null, simulation remains usable.
- `projection-unavailable`: registered projector failed or produced invalid output; HTTP 503 with no leaked exception/private payload. Other statuses use HTTP 200.

Foreign/missing sessions and foreign team requests return the existing 404 convention; anonymous access returns 401; non-platform world roles return 403. A repeatable-read transaction keeps authorization, phase, binding and snapshot selection consistent. No SaveChanges or model execution occurs. Initialization may be called purely for an initial view when no released snapshot exists, as in existing recovery. Student/public world source selection mirrors existing recovery's round/Results/Discussion release gate; even instructor world bootstrap uses the public released view. Existing instructor inspection remains available for privileged data.

### `GET /api/v1/sessions/{sessionId}/decisions/me?page=1&pageSize=25`

Student policy plus active-participant session access. Identity from JWT; returns only that account's accepted submissions. `subjectId` is not a supported self-route selector. Query parameters cannot broaden access.

### `GET /api/v1/sessions/{sessionId}/decisions?subjectId=...&page=1&pageSize=25`

Instructor policy plus owned-session access. Optional subject filter; retained submissions include departed participants. Foreign instructor receives 404; students cannot call this route (403).

Both return `{ items, page, pageSize, totalCount }`; pageSize is 1–100, page is positive and overflow-checked. Ordering is round/time/submission ID. Pagination/count/assignment joins use one repeatable-read transaction. Every item carries submission/user/assignment IDs, team at submission, historical role if verifiable, phase/round/time, exact authorized payload, `attribution: "submitting-account"`, `stage: "submitted"`, `contextStatus: "missing"`, `consequenceLink: "round-context-only"` and evidence limitation codes.

Missing context is explicit: assigned objectives, information, constraints, proposal/approval evidence, exact episode, execution-input membership, individual outcome, and authorship beyond the submitting account. If the exact historical role reference cannot be verified, role is null with `HistoricalAssignmentUnavailable`; today's role is never substituted. No profit, approval, contribution, quality, score or rank fields exist. Existing idempotency means a retry remains one submission/evidence identity. No event-log/role aggregation is used to fabricate additional decisions.

## Binding, storage and compatibility

No database/schema/migration changes. Optional world metadata lives in the existing published/frozen manifest JSON, with the same existing hash/freezing path. Null world bindings are omitted from serialization; legacy manifest fixture bytes round-trip unchanged. No historical stored JSON/hash is rewritten.

For a new manually published scenario, set `ScenarioManifest.World` to `CompetitiveMarketWorldProjector.DefaultBinding`. That binding includes exact template/projector versions, schema 1 and the hash of the in-code static board definition. Publication validates bounded safe identifiers, schema and hash shape; availability/compatibility is resolved at bootstrap. A well-formed unavailable binding intentionally does not disable mathematical execution. Model-specific draft/AI authoring UIs do not acquire world-binding authoring automatically in this batch.

No existing scenario/session is automatically opted in. There is no runtime template upload, map/asset URL loader or arbitrary code execution. The board definition is not a completed Tiled map or licensed asset bundle; it establishes the contract/adapter seam only.

## Deliberate scope adjustments from the broader proposal

- **Snapshot-only identity:** `contentHash` and `sourceStamp` identify complete derived state and selected source. They are not ordered revisions. No revision counter, epoch/delta recovery, world tables or transactional-outbox world stream is created before the persistence/recovery batch. This avoids misleading ordering guarantees without a durable sequencer.
- **Pure synchronous projector:** projections perform bounded in-memory transformations, so `Project` is synchronous rather than a ValueTask. No new async I/O/plugin runtime is needed. Only trusted compiled projectors are registered; arbitrary plugin isolation and preemptive timeouts are not provided.
- **Minimal binding:** asset packs and world interaction metadata are deferred until those catalogs/actions exist. The implemented binding covers exact template/projector/hash/schema identities only. No asset availability is implied by a ready board snapshot.
- **Offset pagination:** initial bounded decision-history pages use deterministic ordering rather than the proposed cursor protocol. Historical inserts can shift page offsets across requests; no cross-request snapshot/cursor consistency is claimed. A single response is consistent.

## Tests and execution evidence

New tests cover all existing models executing with an empty world registry, legacy/bound manifest serialization, exact optional registry matching, deterministic culture-independent market projection, public-field exclusion, canonical snapshot ordering/hash/precision, cue serialization, malformed/duplicate output rejection, real-JWT bootstrap authorization, team/session isolation, frozen binding, release gating, unchanged model execution, accurate market bid attribution, idempotency, retained/revoked/orphan assignment handling, evidence limitations, owned-instructor historical reads, denied peer/foreign/anonymous access and projector failure isolation. Architecture test checks generic contracts remain independent of economics, EF and renderer, and model interface does not depend on world contracts.

Final results:

| Check | Result |
|---|---|
| Solution build, Release | Passed, zero errors |
| Unit tests | 112 passed, zero failed/skipped (5 new) |
| Architecture tests | 6 passed, zero failed/skipped (1 new) |
| PostgreSQL integration tests | 129 passed, zero failed/skipped; exit code 0, approximately 2m03s (6 new) |
| `git diff --check` | Passed; existing CRLF conversion notices only |

Commands:

```powershell
dotnet build SimulationPlatform.slnx --configuration Release --no-restore
dotnet test tests/Tests.Unit/Tests.Unit.csproj --configuration Release --no-build --no-restore
dotnet test tests/Tests.Architecture/Tests.Architecture.csproj --configuration Release --no-build --no-restore
dotnet test tests/Tests.Integration/Tests.Integration.csproj --configuration Release --no-build --no-restore --logger trx --results-directory TestResults/Batch1 -- xUnit.ParallelizeTestCollections=false
```

Release configuration is used because an existing running Debug API process locks its output DLLs; that server was not stopped or changed. An attempted custom solution configuration was unsupported; the supported Release build succeeded. Build warnings are two existing NU1903 SSH.NET 2024.2.0 advisories and an existing xUnit2002 Guid assertion warning in `AiMvp1PublishAcceptanceTests.cs`. No dependencies or unrelated tests were changed.

The first integration pass passed its then-current 127 cases but exited with Npgsql fixture cleanup errors in multiple test classes. The final rerun used serialized fixture collections and passed all 129 cases with exit code 0; no test fixture/lifecycle implementation was modified. Result artifact (ignored by Git): `TestResults/Batch1/ennxk_NANA_2026-11-07_01_18_33_net10.0.trx`. This run validates the requested PostgreSQL behavior; it does not establish reliable parallel teardown on this environment or classroom-scale performance.

## Known limitations and next prerequisites for Phaser

This is a read-only backend seam, not a playable world. Before Phaser integration: author/validate a real map and navigation geometry, define allowlisted prefab/asset manifests and licenses, extend selected authoring paths for bindings, and generate frontend contracts from OpenAPI. Frontend bridge/scene lifecycle and accessible forms remain frontend work. Movement/proximity and ordered delta/reconnect protocols require their own reviewed batches.

Bootstrap is deterministic for the same committed source and binding, but does not claim to reproduce historical movement or every transient effect. Release semantics intentionally follow the current workflow, including its Reflection-phase limitations; this batch does not change that policy. Full private grading/evidence capture, role-objective preservation, evaluations, annotations/overrides and leaderboards remain deferred. Former participants have no new self-history grant; instructor historical access remains available. Offset pagination, trusted plugin execution and lack of a world cache are explicit first-batch limits.
