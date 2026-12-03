# Batch 4E-A — Live backend integration acceptance

> **Current frontend handoff:** see [Batch 4E-H1 verified handoff](#batch-4e-h1--verified-frontend-handoff). The original 4E-A evidence below is preserved as historical evidence. H1 adds database-backed readiness, a clean committed build, a new live run, and usable privately provisioned accounts. This is the canonical report filename; do not substitute an inferred 4E-A/4E-B filename.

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

## Batch 4E-H1 — Verified frontend handoff

### Version and access

**Implementation commit: `97cf58fdf35bdaa487f613f4ed7448e27f2c3ab4`. Development branch: `backend/bee-world-4e-handoff`.** The later handoff commit adds only this documentation, evidence and a read-only verification helper; it does not change the API implementation identified here. The live API was rebuilt from a **clean detached worktree** at this implementation commit, not from the main working tree containing unrelated lobby edits. No unrelated classroom changes are in the focused commit.

Frontend access:

- [Canonical acceptance report on the handoff branch](https://github.com/nanasarf/Model-Simulator-backend/blob/backend/bee-world-4e-handoff/docs/bee-world-batch-4e-backend-acceptance.md).
- [Exact implementation commit](https://github.com/nanasarf/Model-Simulator-backend/commit/97cf58fdf35bdaa487f613f4ed7448e27f2c3ab4).
- [V2 consumer contract](contracts/paired-quotation-v2.ts), its [v1 dependency](contracts/paired-quotation-v1.ts), and [protocol/integration guide](bee-world-paired-quotation-v2.md).
- [Post-change live acceptance](acceptance/bee-world-4e-h1-live.json), [provisioning](acceptance/bee-world-4e-h1-provisioning.json), [independent account/database verification](acceptance/bee-world-4e-h1-verification.json), and [environment/build metadata](acceptance/bee-world-4e-h1-environment.json).

To obtain the handoff without overwriting local work:

```powershell
git fetch origin backend/bee-world-4e-handoff
# Read directly, or create a separate checkout; do not reset a dirty checkout.
git show origin/backend/bee-world-4e-handoff:docs/bee-world-batch-4e-backend-acceptance.md
```

The backend agent's clean runtime checkout is `.artifacts/4e-h1-verified`. On Windows, existing deeply nested tracked artifacts required `git -c core.longpaths=true worktree add ...`; no repository-wide Git setting or unrelated tracked files were changed. The process metadata records its full executable path and SHA-256 of `SimulationPlatform.Api.dll`. The live record has commit `97cf58f...` and the empty production-diff SHA-256 (`e3b0c442...`), so its source is not dependent on the uncommitted lobby work.

### Exact environment and readiness correction

The verified local API remains **http://localhost:5070**, environment **Development**, one API instance, running the clean Release build. The PostgreSQL target is **`simulation_platform` on localhost port 5432**, in `modelsimulator-backend-postgres-1`, PostgreSQL **17.11**. No credentials or connection secrets are included here. H1 startup reported that both EF contexts were already up to date; it applied **no new migration**. The required `20261126062348_DecisionSlotsAndCorrections` entry was independently verified again.

The Development initializer still catches startup migration failures so diagnostics can remain available. Previously an empty health-check registration let `/health` appear Healthy despite an incompatible schema. H1 adds `DatabaseReadinessHealthCheck` to **both `/health` and `/health/ready`**. It uses the same DI-configured Platform/Identity contexts as gameplay and authentication, with no independent probe connection string. It checks connectivity, pending migrations for both contexts, the explicit Batch 4C migration, actual slot/correction/Identity table reads and required Identity roles. Missing or unavailable prerequisites return **HTTP 503 Unhealthy**; compatible prerequisites return **HTTP 200 Healthy**. Provider errors, configuration and identity contents are not returned to callers. The registration has a five-second timeout; operators must treat any non-200 result or timeout as not ready.

This is a readiness correction, not a global request-blocking middleware: Swagger may remain reachable for diagnosis, but its availability is not classroom readiness. Readiness is a current database check, not a guarantee that the database will remain available after it returns. No destructive migration or new schema was introduced. Regression tests verify missing roles, missing migration, missing real tables despite history, recovery after repair and an unreachable configured API database; schema changes occur only in disposable test databases.

### Reproducible target verification

Do not use migration output from an arbitrary database as evidence for this API. From the backend handoff checkout, run:

```powershell
Invoke-WebRequest http://localhost:5070/health/ready | Select-Object StatusCode,Content
python -B scripts/verify-honeyville-handoff.py `
  --url http://localhost:5070 `
  --session d45dc91c-f672-4152-a6d7-6104b9a034d6 `
  --local-database `
  --output "$env:TEMP/modelsimulator-handoff-verification.json"
if ($LASTEXITCODE -ne 0) { throw 'Backend handoff is not verified' }
```

The helper performs real logins from private environment configuration, calls authenticated `/me` and the instructor/student APIs, validates different accounts in the same market, and correlates the **three IDs returned by this API** against `identity.users` in the named local database. It also verifies the required migration there. This correlation, combined with the API-scoped readiness check and explicit local API startup configuration, avoids claiming that a migration in another database validates this target. The helper prints only PASS/BLOCKED and an evidence path. It performs no membership, scenario or economic mutations; logins produce normal authentication audit/token records. Do not print its credential variables or raw login responses.

For direct SQL inspection (no password in the command):

```powershell
docker exec modelsimulator-backend-postgres-1 psql -v ON_ERROR_STOP=1 `
  -U simulation_platform -d simulation_platform `
  -c 'SELECT current_database(); SELECT "MigrationId" FROM "__EFMigrationsHistory" WHERE "MigrationId" = ''20261126062348_DecisionSlotsAndCorrections'';'
```

On a different machine/environment, provide private credentials locally, deploy the exact implementation commit and repeat the checks against its actual target. `localhost` refers to this machine; this report does not expose a remotely hosted service. The local-database correlation flag deliberately refuses a non-local API URL.

### Usable three-account setup

H1 created and independently reauthenticated **three different accounts**, all through actual registration/login. The instructor's platform grant follows the established local instructor bootstrap; classroom admission requests/approval, session join, team and role selection and readiness all use authenticated APIs. No fake runtime membership was inserted.

The reusable setup is separate from the completed acceptance experiments:

**Reverified 2026-12-02 America/Chicago (2026-12-03 UTC):** the originally provisioned session `d9ae276a-83f5-43f0-990b-e5e0cd32f6c9` has since reached Completion (buyer generation 5). It was preserved unchanged. A fresh session was launched through the normal APIs using the same published scenario and the same three independently authenticated accounts. Use the renewed IDs below. [Renewal metadata](acceptance/bee-world-4e-h1-renewed-session.json) and [six passing reverification checks](acceptance/bee-world-4e-h1-reverification.json) confirm ready database, three logins, same-team role assignments and database identity/migration correlation. The serving clean-worktree API assembly SHA-256 remains `31443AC53DB53772A895C75D714A9E01CBEA9048D2ABB9ABC45FF8578070A423`, matching the original H1 build. Credentials and runtime code were not changed. The 58-case live and 296-test regression results remain historical; no new full-suite run is claimed for this documentation/session refresh.

| Resource | Verified identifier/state |
|---|---|
| Provisioning run | `3c8ccd3e0013` |
| Classroom | `528168af-7829-4e5d-b263-375d38d124b2` |
| Published v2 scenario | `d0d8f9cd-fd49-446b-987e-fe6e43dce0b2` |
| Session | `d45dc91c-f672-4152-a6d7-6104b9a034d6` |
| Shared buyer/seller team | `9e98e452-ca11-440d-86d2-8c74a3b15ed3` |
| Current state | Running, Briefing, period 1, both quotation slots open |

The published scenario explicitly selects the Honeyville v2 template. Buyer private-information disclosure is deliberately disabled by its frozen toggle; seller own-side disclosure is enabled, as in the acceptance experiment. The buyer/seller accounts have the corresponding authorized action and objective. Both were marked lobby-ready before launch. No quotation, correction or execution was performed in this handoff session. The instructor may advance to Decision; students then confirm independently and mark period readiness before instructor close/execution. No movement, presence connection or Phaser rendering is required for economic access.

The initial-state verifier intentionally requires open slots. After the frontend consumes this session it may report BLOCKED on that assertion even though authentication still works. For another fresh experiment, the instructor creates a new session using the same published scenario, creates a team and opens admission; the same enrolled buyer and seller join, select that team and their respective roles, mark lobby readiness, and the instructor starts it. Record the new session/team IDs and rerun the verifier. Do not reopen or erase a completed period or replace credentials just to restore an initial-state test.

Credentials were generated and stored **only in the current Windows user's user-scoped environment configuration**, not in source, evidence, command arguments or this report. This is local user-profile configuration, not an encrypted credential vault; use the deployment's approved secret store on other systems. Required names, with no credential values:

| Purpose | Variable names |
|---|---|
| Instructor | `MODEL_SIMULATOR_4E_INSTRUCTOR_EMAIL`, `MODEL_SIMULATOR_4E_INSTRUCTOR_PASSWORD` |
| Buyer | `MODEL_SIMULATOR_4E_BUYER_EMAIL`, `MODEL_SIMULATOR_4E_BUYER_PASSWORD` |
| Seller | `MODEL_SIMULATOR_4E_SELLER_EMAIL`, `MODEL_SIMULATOR_4E_SELLER_PASSWORD` |
| Existing-instructor acceptance rerun | `MODEL_SIMULATOR_TEST_EMAIL`, `MODEL_SIMULATOR_TEST_PASSWORD` |
| Optional operator-chosen new-account password | `MODEL_SIMULATOR_TEST_NEW_ACCOUNT_PASSWORD` |
| API runtime secret configuration | `ConnectionStrings__Platform`, `Authentication__Jwt__Issuer`, `Authentication__Jwt__Audience`, `Authentication__Jwt__SigningKey` |
| API runtime environment | `ASPNETCORE_ENVIRONMENT`, `AiGeneration__Enabled` |
| Frontend proxy/origin | `API_PROXY_TARGET`, `VITE_API_ORIGIN` |
| Existing frontend live-world test | `WORLD_STUDENT_EMAIL`, `WORLD_STUDENT_PASSWORD`, `WORLD_PEER_EMAIL`, `WORLD_PEER_PASSWORD`, `WORLD_SESSION_ID`, optional `API_ORIGIN` |

Existing processes may not inherit newly written user variables. In a PowerShell process running as the same Windows user, load them without printing values:

```powershell
foreach ($role in @('INSTRUCTOR','BUYER','SELLER')) {
  foreach ($field in @('EMAIL','PASSWORD')) {
    $name = "MODEL_SIMULATOR_4E_${role}_${field}"
    $value = [Environment]::GetEnvironmentVariable($name, 'User')
    if ([string]::IsNullOrWhiteSpace($value)) { throw "Missing private setting: $name" }
    [Environment]::SetEnvironmentVariable($name, $value, 'Process')
  }
}
# Feed these process variables directly to the browser-test login fields; never echo them.
```

The read-only verification helper can read that user store directly, so the same-user frontend agent can verify this setup immediately without receiving passwords through chat. For the existing frontend `world-live.spec.ts`, privately map buyer variables to `WORLD_STUDENT_*`, seller variables to `WORLD_PEER_*`, and use the handoff session ID for `WORLD_SESSION_ID`; its two browser contexts remain independent. The complete three-role quotation browser exercise is still the frontend team's responsibility. Another OS user/CI runner cannot assume access to this profile; its operator must provision their own nonproduction accounts or supply approved secrets privately.

To create another disposable three-account setup, the committed opt-in runner supports:

```powershell
python -B scripts/live-honeyville-acceptance.py --allow-test-data `
  --bootstrap-local-instructor --prepare-only --store-user-environment `
  --output "$env:TEMP/modelsimulator-handoff-provisioning.json"
```

The storage flag is Windows/local-bootstrap/prepare-only and **refuses to overwrite existing handoff variables**. Do not rerun it over this working setup. Review and deliberately retire old variables/accounts first, or omit the storage flag and supply privately configured test credentials. The normal existing-instructor path uses `MODEL_SIMULATOR_TEST_*` and never grants instructor privileges itself. Local bootstrap is not a production provisioning mechanism. No product-owner action is needed for the already prepared same-user setup.

### Validated routes, SignalR and frontend configuration

Identity uses real JWT login, configured issuer/audience/signing key and server-side Identity roles; students cannot use instructor readiness/correction/execute endpoints. Session membership and frozen scenario roles remain server-enforced. Validated HTTP routes include:

- `/health`, `/health/ready`.
- `/api/v1/auth/register`, `/api/v1/auth/login`, `/api/v1/auth/me`.
- Normal classroom join-request/approval, session join, team/role and readiness APIs described above.
- `/api/v1/economics/competitive-market/scenario-authoring/templates`, draft publication APIs, and `/api/v1/world/templates`.
- `/api/v1/economics/competitive-market/sessions/{id}/workspace`, `/decision-readiness`, `/quotation-slots/reopen`.
- `/api/v1/sessions/{id}/world/bootstrap`, `/actions`, `/rounds/current/readiness`, `/rounds/current/execute`, `/commands/advance-phase`.

Actual WebSocket hubs `/hubs/sessions` (JoinSession/LeaveSession) and `/hubs/world` (EnterWorld/RecoverWorld/MoveWorld/LeaveWorld) passed again after the readiness change. The constructor-selection fix is in the implementation commit. Session invalidations, transient world presence and economic HTTP availability remain separate. Presence still requires one API instance; no distributed-state claim is made.

Use the existing Vite same-origin `/api` and `/hubs` proxy, targeting the verified API URL. Keep `VITE_API_ORIGIN` unset/empty for this proxy arrangement. Direct cross-origin browser access is not configured; Swagger or Node connectivity does not prove browser CORS access. The final team execution automatically releases Results; refresh authoritative phase instead of sending a second release command.

### Post-change validation, retention and constraints

Historical 4E-A: **57 live PASS**, **294 regression PASS**, before the readiness correction; that evidence is preserved unchanged. H1: **58 live PASS**, including the new API readiness assertion, against clean commit `97cf58f...`; the empty source diff is recorded. Separate provisioning and independent three-login/database-correlation verification each passed **6 checks**. The fresh handoff session was not consumed by the acceptance run.

H1 Release build passed with zero errors; restore/build emitted existing advisory/analyzer warnings. The two targeted readiness tests passed. Full clean-checkout regressions passed **141 unit**, **6 architecture**, **149 PostgreSQL integration** tests (**296 total**, zero failed/skipped); integration duration approximately 2m30s. The increase from 294 is the two new readiness tests, not additional economic features. These API results do not claim that Batch 4E-B browser acceptance has been performed.

Full live rerun (creates separate synthetic resources; does not consume the handoff session):

```powershell
python -B scripts/live-honeyville-acceptance.py --allow-test-data `
  --bootstrap-local-instructor `
  --signalr-module "C:/Users/ennxk/COMSCI/ModelSimulator/ModelSimulator-frontend/Model-Simulator-frontend/node_modules/@microsoft/signalr" `
  --output "$env:TEMP/modelsimulator-h1-live-rerun.json"
if ($LASTEXITCODE -ne 0) { throw 'Live acceptance failed; inspect sanitized evidence' }
```

Use the existing-instructor environment path instead of local bootstrap outside this local development environment. Never add a production target merely to make the test run. All scripts require explicit test-data authorization or are read-only verification helpers.

Cleanup remains owner-reviewed and non-destructive: identify this exact run/classroom and close/complete its test activity through supported APIs before archiving the classroom. Retain quotations/corrections/audit evidence. There is no supported full account/audit purge; do not invent cascade deletion SQL. Retire the six named user-scoped variables only when the frontend has finished and the operator approves; do not remove unrelated user environment values. The existing pre-migration backup remains outside the repository; no H1 database reset/restore occurred.

Remaining constraints: this is a local development process, not a remotely reachable deployment; Windows user-scoped credentials do not transfer to another operator or CI host; browser/proxy/accessibility acceptance and 20–30-participant/network testing remain NOT RUN. Runtime readiness failures must block classroom acceptance even if Swagger serves. No frontend, economic model, scores or gameplay policy was changed.
