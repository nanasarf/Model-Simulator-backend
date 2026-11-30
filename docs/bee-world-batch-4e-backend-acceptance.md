# Batch 4E-A — Live backend integration acceptance

## Outcome and scope

**PASS — the local backend completed a real policy-v2 quotation laboratory through Reflection and Completion against PostgreSQL, using separate instructor and student accounts and actual authenticated HTTP workflows.** The final opt-in run has **57 PASS cases, zero FAIL, zero BLOCKED**. The case-by-case expected/actual evidence, timestamps, account IDs, source fingerprints, scenario IDs and session IDs are in [the sanitized JSON record](acceptance/bee-world-4e-live.json). These are real network calls to a running Kestrel API, not WebApplicationFactory, mocked responses or browser fixtures.

The only runtime patch is explicit constructor selection for `SessionHub`. No economic equations, gameplay policy, frontend, presence architecture, authorization policy or database schema was introduced or changed. Existing classroom joining is exercised unchanged. The report does not certify live browser operation or classroom capacity.

## Environment and migration verification

Validated on 2026-11-29 America/Chicago (2026-11-30 UTC). Backend URL: **http://localhost:5070**, ASP.NET Core Development, .NET 10 SDK 10.0.404; PostgreSQL 17 in the existing `modelsimulator-backend-postgres-1` Docker container, local port 5432. This is the repository's local development environment, not a production deployment. One API instance was used.

Source baseline: `a792323fd1ad31724476a17de24ad826de8d96df`, plus the constructor-selection patch below. The evidence records `Program.cs` SHA-256 and the SHA-256 of the tracked `src` diff. The working tree already contained unrelated classroom deletion changes in `EfClassroomWorkflow.Lobby.cs`, its tests and workflow documentation; those were preserved, not implemented by this batch. The acceptance therefore describes the recorded working tree, not an assertion that the clean baseline commit contains the fix.

Initially no API listened on 5070/8080; PostgreSQL was healthy. Before API startup, SQL verified `current_database() = simulation_platform`, the local development database role and 15 applied migration rows. Batch 4C was absent. A successful custom-format `pg_dump` backup was taken **before startup**, at:

```text
%TEMP%\modelsimulator-before-4e-20261129225432.dump
```

The 169,248-byte archive is outside the repository. `pg_restore --list` successfully reads it (197 table-of-contents entries). This verifies archive readability, not a completed restore rehearsal. The container also retains `/tmp/modelsimulator-before-4e.dump`; do not overwrite the backup when repeating acceptance.

The established deployment mechanism is `DatabaseInitializer.StartAsync`, which migrates `PlatformDbContext` and `IdentityDataContext`, then creates missing Identity roles. Starting the API applied **20261126062348_DecisionSlotsAndCorrections**, bringing the shared migration history to **16 rows**. SQL verified both `runtime.decision_slots` and `runtime.decision_slot_corrections`. No database was reset and no existing user, scenario or session was deleted. No new migration was created in this batch. The v2 workflow subsequently persisted and read confirmations and correction history through the real API.

Rollback: prefer stopping the acceptance API and diagnosing/forward-fixing. The Batch 4C down migration deliberately refuses to discard populated slot/correction evidence. If recovery is necessary, restore the archive into a **different, explicitly verified recovery database** with `pg_restore --no-owner --dbname=<recovery-target> <archive>` and validate it before any cutover. This batch did not restore over the active database or authorize `--clean`, dropping databases, or deleting audit history.

`GET /health` returns Healthy, but Development initialization catches database startup exceptions; health alone is not database proof. Migration SQL and successful authenticated persisted workflows provide that proof here.

## Live acceptance record

Final run: `e51d060cc872`, 2026-11-30T05:12:06.692904Z through 05:12:11.977146Z. All identities are synthetic and use `example.invalid`. Passwords and bearer/refresh tokens are not included in evidence or documentation.

| Resource | Identifier | Final state |
|---|---|---|
| Classroom | `06a9ec07-5725-4c96-9fa2-1e2daddaa994` | Authorized synthetic classroom |
| Completed v2 scenario | `be0b78b0-2c3a-4daf-9f27-a414f42826e6` | Published/frozen |
| Completed v2 session | `3e41a544-aaf6-4734-8703-307573900e67` | Completed, period 1 |
| Compatibility v1 session | `9a88e2c1-cc52-4ec2-be6c-da5c4e5b353a` | Completed, period 1 |
| Fresh v2 scenario | `738fa115-cf77-4d8b-9d72-771c1eb203f8` | Published/frozen |
| Fresh v2 session | `02c92050-9fcf-4a23-9eb3-caca981d96a0` | Running, Briefing, no confirmations |

Two independent team markets are used, each with one designated buyer and seller (four student accounts total). Registration and login use Identity APIs. The local-only bootstrap uses the existing `scripts/assign-instructor-role.sql` pattern to grant Instructor to the newly registered synthetic instructor; it does not write participants, enrollments or simulation assignments. All admission requests, approvals, joins, team/role selections and readiness changes then go through authenticated APIs. Using a pre-provisioned instructor instead avoids the bootstrap entirely.

| Acceptance area | Status | Actual outcome |
|---|---|---|
| API startup, database access, migrations | PASS | Healthy API; durable v2 tables and successful persisted operations |
| Instructor/student authentication and classroom admission | PASS | Separate logins, instructor approval, normal session/team/role/readiness workflow |
| Model, Honeyville and v2 opt-in publication | PASS | Backend template published, session frozen, workspace reports protocol 2/policy 2 and world binding |
| Fixed quantity and role validation | PASS | Quantity 2 rejected with `market.quantity_fixed`; wrong side rejected with `capability.denied` |
| Confirmation and receipt recovery | PASS | HTTP 202; identical retries return same durable submission ID |
| Concurrent confirmations | PASS | Distinct requests produce one 202 and one 409; concurrent same-key retries recover the original ID |
| Atomic ownership semantics | PASS | Confirmed slot is not replaced; concurrent distinct selection remains commit-order dependent |
| Incomplete decision periods | PASS | Missing confirmations and unresolved correction prevent close; readiness identifies missing seller |
| Instructor correction | PASS | Student gets 403; empty reason rejected; instructor reopening preserves voided ID and increments generation |
| Resubmission and stale retries | PASS | Superseded retry rejected; old generation rejected; deliberate generation-1 confirmation accepted |
| Team/session isolation | PASS | Wrong-team action/bootstrap and action directed at another existing session rejected with 404 |
| Privacy and information disclosure | PASS | Frozen buyer private-information toggle is enforced; seller retains own-side information; only own quotation receipts returned |
| Readiness and instructor execution | PASS | No blockers after confirmations/readiness; `canExecute` becomes true in Locked, not Decision |
| Duplicate execution and post-execution correction | PASS | Duplicate execution conflicts; reopening after execution rejected |
| Unreleased results | PASS | First team's execution stays hidden from its workspace/projection while the other team is unexecuted |
| Release lifecycle | PASS | Premature Results advance rejected; final instructor execution automatically transitions to Results |
| Matching, price and superseded exclusion | PASS | Corrected 80/20 pair: quantity 1 at 50; separate non-crossing pair: quantity 0 |
| Reflection and Completion | PASS | Released result retains originating period 1 and price 50 |
| Fair access without movement/presence | PASS | Entire v2 economic cycle completes before any world or session hub connection is opened |
| Earlier policy compatibility | PASS | v1 omits slots; native two-unit quotations accepted without generation; quantity 2 executes at midpoint 60 |
| Live SignalR | PASS | Real WebSocket session authorization and two-account world presence; movement, pause, cleanup and reconnect checks below |
| Fresh classroom acceptance session | PASS | Additional launched v2 session left in Briefing with empty slots |
| Browser UI, Vite proxy and browser CORS chain | NOT RUN | No live browser acceptance claimed; frontend configuration below |
| Browser credentials for the recorded random-password accounts | BLOCKED | Passwords were deliberately not retained; rerun with privately supplied credentials as described below |
| 20–30 participants, latency/loss/load and long idle expiry | NOT RUN | No capacity or extended-network certification |
| Remote deployment, TLS and multi-instance behavior | NOT RUN | Local single-instance acceptance only |

Every individual scripted case has a PASS/FAIL status and actual HTTP codes or non-sensitive expected/actual values in the JSON record. Unexpected errors stop the sequence, mark remaining work BLOCKED, and exit nonzero; they are not counted as passes. If the optional SignalR dependency is omitted, that case is explicitly NOT RUN. Additional human/network cases above are outside those 57 scripted passes.

## Economic integrity and result lifecycle

`CompetitiveMarketModel.ExecuteRoundAsync` sorts submitted bids descending and asks ascending. With policy None and no tax/subsidy, a bid matches only when bid >= ask. Executed quantity is the minimum remaining quantity of the matched pair; pair price is the midpoint. The reported market price is the unweighted mean of executed pair prices. There is only one pair per v2 team, with quantities fixed to one.

The live correction first confirms bid 100, voids that confirmation with an instructor reason, then deliberately reconfirms bid 80 at generation 1 against ask 20. Expected and actual result: `(80 + 20) / 2 = 50`, quantity 1. Consuming the superseded bid would have produced 60; the actual result therefore also verifies that execution selected the current slot confirmation. Another market confirms bid 50 or 55 (whichever request commits) against ask 80; either permitted winner cannot match, and the released result reports zero exchanged quantity. No assumption is made that arbitrary quotations must trade.

The native v1 compatibility cycle submits quantity 2 at bid 100/ask 20 and executes two units at 60. V2 restrictions do not globally rewrite model inputs or equations. No personal settlement, inventory, valuation attribution, welfare, efficiency, tax, subsidy or academic score is claimed. The intentionally disabled buyer information toggle in the acceptance scenario tests confidentiality; it does not create a private valuation or cost not captured by the model.

The first execution transitions Locked → Simulation. With another market pending, student results remain unreleased; manual Results advance fails with `round.not_executed`. The final team execution transitions automatically to Results through the existing handler. This is still instructor-controlled execution, but **there is no additional manual release gate after the final execution**. The frontend must recover phase after execution instead of blindly issuing Simulation/Results advances. Reflection and Completed preserve the durable released result and original period.

## SignalR defect and diagnostics

Initial live session-hub connection failed with:

```text
Multiple constructors accepting all given argument types have been found in type 'SessionHub'.
There should only be one applicable constructor.
```

The compatibility one-argument constructor and primary two-argument constructor were both eligible for SignalR's `ActivatorUtilities.CreateFactory`. Directly constructed hub tests had not exercised this activation path. The one-line `[method: ActivatorUtilitiesConstructor]` annotation selects the primary constructor that receives the shared `SessionConnectionRegistry`. The new integration regression uses that exact factory path and proves joins appear in the injected shared registry. No authorization bypass or replacement registry is introduced.

After the fix, actual WebSockets passed:

- `/hubs/sessions`: authenticated JoinSession/LeaveSession; unrelated session ID rejected.
- `/hubs/world`: two separately authenticated players enter, recover a two-player roster, and leave cleanly.
- A stationary valid MoveWorld is accepted using server-issued epoch/lease, protocol 1, sequence and `south` facing.
- Implausible out-of-bounds jump is rejected as `world.speed_invalid`; stale sequence is rejected as `world.sequence_invalid`. This is not a separate exhaustive collision-geometry traversal test.
- Instructor pause causes `world.paused`; resume succeeds. Peer leave yields a one-player roster. Explicit stop/start reconnect, re-entry and snapshot recovery succeed.

The probe respects the existing 90 ms movement-attempt throttle. Presence revisions remain separate from economic world revisions; presence is in-memory and **single API instance only**. WebSocket negotiation success alone would not prove hub activation, so the probe invokes authenticated methods. No reproducible disconnect remained after the constructor fix in this short run; this is not evidence about all networks or prolonged sessions. HTTP economic availability is independent of both hub connections.

## Regression validation and diagnostic history

Final Release build: **PASS**, zero errors, 22 existing dependency-advisory/analyzer warnings. Full final suites: **141 unit PASS**, **6 architecture PASS**, **147 PostgreSQL integration PASS**, zero failures/skips (**294 total**); final integration duration approximately 2m21s. Python script syntax and Node syntax checks pass. No new dependency or frontend test was introduced.

The first regression invocation inherited `AiGeneration__Enabled=false`, which was intended only for the local API; three existing hosted-AI tests failed. Removing that override from the test process and rerunning the entire suite resolved those failures. The local API still has AI disabled. A rebuild while the acceptance API held its apphost executable also failed with a file lock; only the API processes started by this batch were stopped, then rebuild and restart succeeded. Runner assumptions were corrected to use `platformRoles`, to respect Locked-phase `canExecute`, automatic final Results release, compass facing and movement pacing. These are not changes to the economic model or evidence that failed exploratory probes passed.

Reproducible regression commands:

```powershell
dotnet build SimulationPlatform.slnx -c Release --no-restore
dotnet test tests/Tests.Unit/Tests.Unit.csproj -c Release --no-build --no-restore
dotnet test tests/Tests.Architecture/Tests.Architecture.csproj -c Release --no-build --no-restore
dotnet test tests/Tests.Integration/Tests.Integration.csproj -c Release --no-build --no-restore -- xUnit.ParallelizeTestCollections=false
```

Keep API-only overrides in the API process environment, not inherited by regression tests. Local diagnostic logs are under `%TEMP%\modelsimulator-4e-*`; the final API log is `modelsimulator-4e-api-fixed.log`. They were not committed. Expected domain rejections currently produce error-level exception logs; use trace IDs and rejection codes rather than treating every such entry as an unexpected server failure. Do not enable sensitive EF logging or log Authorization headers or quotation bodies for diagnosis.

## Executable live acceptance and frontend handoff

The API was left available at `http://localhost:5070` for local follow-up; recheck `/health` and database operations because a development process is not a hosted deployment. On restart, use the repository Development configuration with the existing local PostgreSQL container. Inspect migration history and take a fresh uniquely named backup before starting a build with pending migrations, since the initializer applies them automatically.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
# In this API shell only; do not pass this override to the regression shell.
$env:AiGeneration__Enabled = 'false'
dotnet run --project src/SimulationPlatform.Api -c Release --no-build --no-launch-profile --urls http://localhost:5070
```

For normal test use, supply an existing nonproduction instructor's email/password privately via environment variables `MODEL_SIMULATOR_TEST_EMAIL` and `MODEL_SIMULATOR_TEST_PASSWORD`; never put them in command arguments, a committed `.env`, or the JSON evidence. Optionally supply `MODEL_SIMULATOR_TEST_NEW_ACCOUNT_PASSWORD` privately for the newly created synthetic student accounts so separate browser profiles can log in. Without that variable, the runner uses random passwords held only in memory; the recorded run used this safer non-reusable default.

From the backend root:

```powershell
python -B scripts/live-honeyville-acceptance.py --allow-test-data `
  --url http://localhost:5070 `
  --signalr-module "../ModelSimulator-frontend/Model-Simulator-frontend/node_modules/@microsoft/signalr" `
  --output "$env:TEMP/modelsimulator-live-acceptance.json"
```

The SignalR path is the existing installed package in the sibling frontend checkout; no package is installed by this batch. Use an absolute path if your checkouts differ. The Node probe normalizes a relative path before loading it.

If there is no pre-provisioned instructor on the repository's **local** database, add `--bootstrap-local-instructor`. That flag is restricted to `http://localhost:5070`, verifies the known local Docker database and grants only the new synthetic account. It must not be used as a production provisioning mechanism. To make its synthetic instructor reusable in a browser, supply `MODEL_SIMULATOR_TEST_NEW_ACCOUNT_PASSWORD` privately before running. Do not use the old hard-coded sample account creation script or copy credentials from it.

The output `run` identifies generated account email addresses: `acceptance-<run>-instructor@example.invalid` in local-bootstrap mode, and `acceptance-<run>-student0@example.invalid` through `student3`. Students 0/2 are buyers; 1/3 are sellers. The JSON contains account IDs, not credentials. An existing-instructor run retains that account's own login. The runner performs the entire v2 cycle, v1 compatibility cycle, then leaves a **fresh v2 Briefing session** as the last `resources` entry. Use that new run/session for a live three-profile instructor/buyer/seller browser exercise. The recorded random-password accounts cannot be recovered from this report; rerunning with privately chosen credentials is the exact required action, not a claim that human login credentials are available.

Frontend Development configuration verified from the adjacent checkout:

```text
API_PROXY_TARGET=http://localhost:5070
VITE_API_ORIGIN=
```

Start the existing Vite app normally in that frontend checkout. Its `/api` proxy and `/hubs` proxy (`ws: true`) provide same-origin browser access. No frontend files were modified. A direct GET from Origin `http://localhost:5173` returns HTTP 200 **without** `Access-Control-Allow-Origin`; this API has no configured cross-origin browser policy. Do not configure a cross-origin `VITE_API_ORIGIN` and assume browser access will work. Remote hosting needs an explicit same-origin reverse proxy or a separately reviewed CORS deployment configuration. Node's successful direct WebSockets do not establish browser CORS acceptance.

Confirmed routes: `/api/v1/auth/register`, `/login`, `/me` under the auth prefix; normal classroom admission and session lobby APIs; `/api/v1/world/templates?modelIdentifier=Economics.CompetitiveMarket&modelVersion=1.0.0`; `/api/v1/sessions/{id}/world/bootstrap`; `/api/v1/economics/competitive-market/sessions/{id}/workspace`, `/decision-readiness`, `/quotation-slots/reopen`; `/api/v1/sessions/{id}/actions`, `/rounds/current/readiness`, `/rounds/current/execute`, `/commands/advance-phase`; `/hubs/sessions` and `/hubs/world`. Refer to [policy-v2 guide](bee-world-paired-quotation-v2.md) and [consumer contract](contracts/paired-quotation-v2.ts) for bodies, generation-aware keys and errors. Readiness is a separate explicit student action after confirmation and must be renewed after correction.

## Test-data retention, changed files and remaining work

All runs were additive; exploratory attempts also created synthetic `4E-<run>` courses/classrooms and `acceptance-<run>-...@example.invalid` accounts. Nothing was automatically cleaned up or deleted. The final JSON identifies the final run's resources. For safe cleanup, review the exact run, owner and IDs; complete/close its test sessions through normal authorized controls, then archive its test classroom through the existing owner-authorized workflow if desired. This is not physical erasure of snapshots/audit records. There is no supported full user/course/audit purge API; do not invent cascade SQL or delete shared records. Any later physical purge needs an administrator-reviewed plan and backup. Do not restore the pre-run archive over an active shared database just to remove test data. Do not delete unrelated scenarios or accounts.

Created:

- `scripts/live-honeyville-acceptance.py` — explicit opt-in synthetic HTTP runner, privacy-safe evidence, optional narrowly scoped local instructor bootstrap; fail-fast/nonzero exit.
- `scripts/live-honeyville-hubs.cjs` — real SignalR WebSocket method probe using existing client dependency and environment-only tokens.
- `docs/acceptance/bee-world-4e-live.json` — final 57-case sanitized live record.
- `docs/bee-world-batch-4e-backend-acceptance.md` — this report and executable handoff.

Modified:

- `src/SimulationPlatform.Api/Program.cs` — one constructor-selection attribute for live session-hub activation.
- `tests/Tests.Integration/RuntimeRealtimeIsolationTests.cs` — factory activation and shared-registry regression.

The three pre-existing classroom files are untouched. No changes were committed/pushed as part of this assignment. Backend local API acceptance is demonstrated. Remaining classroom readiness work is the separate live browser exercise with privately provisioned credentials, accessibility/proxy verification, and realistic participant/network testing. No scoring, new economic mechanics, distributed infrastructure or later batch has been started.
