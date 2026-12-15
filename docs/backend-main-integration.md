# Backend main integration — 2026-12-15

## Result and original state

The approved reliability history was integrated by **fast-forward**, with no conflicts, rebase, squash or history rewrite:

- Original local/remote `main`: `a792323fd1ad31724476a17de24ad826de8d96df`.
- Integrated production/evidence commit: **`62fb62be3d47680003d433cea8351384388e590b`**.
- Preserved branch: `backend/bee-world-4g-reliability`, still at62fb62b in the original dirty checkout.
- Preparation branch: `integration/bee-world-main-20261215`, created from main in separate `.artifacts/main-integration/worktree`, fast-forwarded to the reliability candidate, validated, then the clean worktree switched to main for its fast-forward.

`git merge-base --is-ancestor main backend/bee-world-4g-reliability` succeeded before integration. `git fetch origin` confirmed that remote main had not diverged. GitHub branch metadata reported main unprotected, with no required status checks; no repository CONTRIBUTING/AGENTS/PR-only procedure was found. The requested integration therefore uses ordinary non-force publication to `origin/main`. This report and its verification JSON form a subsequent **documentation-only** commit; they do not change the validated production tree. The exact reporting tip can be obtained with `git log -1 -- docs/backend-main-integration.md`. Final local/remote ref equality is checked after publication; the original reliability branch is retained.

## Uncommitted work preserved and excluded

All13 original modified/untracked files were inspected, copied individually, hashed and preserved, plus binary working-tree/index patches, under private `.artifacts/main-integration/20261215230058/`. No stash, reset, clean, forced checkout or indiscriminate commit was used. The original checkout remains on its reliability branch. Every original file's SHA256 was rechecked unchanged after validation. Ignored existing artifacts/databases/backups remain untouched.

| Original path | Classification and disposition |
|---|---|
| `docs/bee-world-batch-4g-backend.md` | Completed local live-environment handoff additions; excluded from the eight-commit integration |
| `docs/acceptance/4g/live-environment-handoff-20261215.json` | Untracked local handoff evidence; preserved/excluded |
| `docs/bee-world-test-environment-cleanup.md` | Completed inventory/approval plan, not authorization to delete data; preserved/excluded |
| `docs/acceptance/4h-b/cleanup-inventory-20261215.json` | Untracked local cleanup inventory; preserved/excluded |
| `docs/classroom-session-workflow.md` | Mixed unfinished documentation for active-session deletion and recovery gameplay metadata; excluded |
| `docs/milestone-7-competitive-market.md` | Draft legacy workspace support description; excluded |
| `src/SimulationPlatform.Application/Classrooms/WorkflowContracts.cs` | Adds nullable `gameplay` to recovery DTO; unfinished compatibility contract, excluded |
| `src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.cs` | Emits frozen gameplay in recovery; paired with unfinished DTO, excluded |
| `src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.Lobby.cs` | Removes active-session deletion guard; changes product lifecycle semantics, excluded |
| `src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/MarketWorkspace.cs` | Broadens workspace to unbound native models, changes limitations/submission descriptions; separate unvalidated compatibility work, excluded |
| `tests/Tests.Integration/ClassroomSessionLobbyTests.cs` | Changes expectations to permit active-classroom deletion; excluded |
| `tests/Tests.Integration/PairedQuotationLabAcceptanceTests.cs` | New native workspace test/helper and recovery metadata assertions; excluded |
| `tests/Tests.Integration/RuntimeRoleIsolationTests.cs` | New nullable gameplay assertion; excluded |

These exclusions do not mean the changes are discarded or incorrect. Their complete implementation has not been approved/validated as part of the reliability history. In particular the running integrated API retains the active-session deletion guard. No cleanup approval or physical database removal follows from this merge.

## Eight-commit review

| Commit | Reviewed purpose |
|---|---|
| `97cf58f` | Database/Identity readiness, unhealthy-schema detection, explicit SessionHub constructor selection, regression tests, live acceptance tooling/report |
| `ab91c1e` | Verified environment and private three-account handoff, sanitized IDs, existing verifier; credentials stay outside Git |
| `a28200f` | Documentation/evidence for renewed handoff session; no runtime change |
| `37d00dd` | Preserves4F load tooling, bounded network/restart helpers and measured evidence; no runtime feature |
| `c694e15` | Pre-Serializable session advisory lease, focused event-ID lookup, bounded per-session/epoch ordered presence dispatch, concurrency/queue tests |
| `76b8ffa` | Bounded movement timing wait with fresh authorization; strict lease/sequence/speed/geometry checks retained |
| `a47e22c` | Advances existing classroom admission-review concurrency token; rejects losing terminal-review race and rolls back enrollment/audit; strengthens test |
| `62fb62b` | Measured before/after4G report/evidence, protocol clarification and harness diagnostics; no economic semantics change |

No CompetitiveMarket equations, policy-v2 slot semantics, frontend files, package references or migrations differ in these eight commits. Session execution, idempotency, original Serializable isolation, authorization and correction history remain authoritative. Presence remains transient and single-instance.

## File inventory, large files and sensitive-data audit

The reviewed comparison is **108 files,55,178 additions,46 deletions**. Classification:15 production runtime files,6 regression/integration test files,4 documentation files,12 acceptance scripts and71 generated/sanitized evidence files. Exact paths, sizes, SHA256 values and per-commit lists are in [integration-verification.json](acceptance/main-integration/integration-verification.json). The additional report/evidence files in this reporting commit are separate from that108-file count.

All117 distinct historical blob versions touched across the eight commits were scanned, including earlier forms of files that later changed.57 historical evidence JSON blobs parsed successfully. The review found no JWTs, private keys, GitHub/AWS credentials, sensitive credential JSON keys, embedded live connection passwords, non-synthetic evidence email addresses, private quotation payloads or student performance records in the changed evidence. Fixed dummy credentials in negative database-readiness tests are test inputs for an unreachable target, not live secrets. Acceptance scripts use generated/in-memory credentials or privately configured variables and explicit local/nonproduction opt-ins. No `.env`, private backup or raw application/SQL log was added.

The largest additions are pretty-printed measurements, not binaries:4F summary162,991 bytes,4G after-summary156,836 bytes and4F staged resource samples119,519 bytes. Other leading files are structured result/resource JSON/JSONL around60–81KB. Their content comprises latency distributions, resource counts, expected rejection codes and synthetic resource IDs. Absolute development paths and synthetic UUIDs remain in historical evidence; no real student identity/assessment data was identified. Pattern/structured-data review is scoped evidence, not a guarantee against every possible secret format. Acceptance history was preserved, not deleted to reduce the diff.

## Fresh validation

All commands ran against the **clean candidate62fb62b**, not the dirty original checkout:

| Check | Fresh result |
|---|---|
| Release solution build | PASS —0 errors,91 restore/build advisory/analyzer warnings |
| Unit | PASS —146/146,0 skipped |
| Architecture | PASS —6/6,0 skipped |
| PostgreSQL integration | PASS —151/151,0 skipped,~79s |
| Total | **303 passed** |
| Relevant included cases |56 test cases selected by admission/lobby, v2, correction, presence, readiness and session-lease names; included within303, not additional tests |
| Live integrated API checks | **14 PASS** using existing independently authenticated accounts, plus the legacy member-access blocker below |

The integration suite includes admission approval/rejection races; active-classroom deletion rejection and soft-delete/list preservation; policy-v2 identical/distinct concurrent confirmations; instructor correction/audit/generation fencing; stale retries; correction/close races; thirty-client admission/confirmation/readiness; presence authorization/isolation/recovery; ordered queue bounds/cancellation; real API migration/table/Identity readiness checks. Full names/outcomes are in the verification JSON. Database fixtures create/dispose only their own unique test databases; no production/shared database was reset or downgraded.

Fresh restore emitted existing Identity, SSH.NET and PKCS/XML dependency advisories plus analyzer warnings. Package reference files are unchanged; resolved restore assets can differ from older builds, so the new assembly fingerprint below is recorded. No unrelated package upgrade was introduced, and a passing regression suite is not a security advisory clearance. Private build logs/TRX remain under `.artifacts/main-integration/validation/`.

## Legacy session59ca34c1 — separate compatibility finding

Read-only verification against the actual local database found:

- Session `59ca34c1-0160-4578-a1d4-7c478f55a83e`, classroom `1d5b4fb0-d3a1-449e-9192-0860faf636a8`, Running/Briefing at inspection.
- Model **`Economics.CompetitiveMarket`1.0.0**; frozen `gameplay:null`, `world:null`; frozen hash equals publication.
- This is **native legacy CompetitiveMarket, neither Paired Quotation v1 nor v2**. Model version1.0.0 does not imply gameplay policy-v1.

The committed `MarketWorkspaceReader` explicitly throws `market.lab_required` for this missing gameplay binding; the middleware maps that domain error to422. Integrating the eight commits does not change that gate. Generic native model/session APIs remain the intended route; do not automatically opt the old session into a lab policy or weaken unsupported-policy rejection to suppress an error.

The uncommitted workspace change would make a null-binding native workspace return200, while rejecting unknown non-null policies; it also alters limitations/submission descriptions and includes a new test. That is necessary only if the product chooses to extend this workspace to native sessions. It is not required to integrate the tested reliability fixes and is not silently merged here. It needs separate contract/privacy/input/lifecycle review and validation.

The uncommitted DTO/emitter changes address a real metadata gap: the **committed** `/sessions/{id}/state` response currently omits `gameplay`, even for v2 (confirmed live). Future frontend endpoint selection should use an explicit authoritative frozen gameplay field, not infer it from model version, classroom age or world visuals. No new contract or frontend fallback was implemented in this integration.

**Authorized member HTTP retest of this exact legacy session is BLOCKED:** the configured private handoff accounts are neither its owner nor its members. Their workspace request correctly returns404. No JWT impersonation, direct membership insertion, password reset or role grant was used. Thus422 is verified from the frozen record plus committed gate, not claimed as a freshly observed authorized-member/browser response. The owning instructor/student must privately sign in and recheck generic session recovery and the lab-only endpoint; no credential should be pasted into this report/chat. Browser resolution remains NOT VERIFIED.

## Actual running API after integration

The old API PID17800 was verified against its recorded command before stopping. A freshly built integrated-main API was launched through the existing local dotnet/Development process, on the same port and database, then left running:

| Item | Verified value |
|---|---|
| Build source / product version | `62fb62be3d47680003d433cea8351384388e590b` / `1.0.0+62fb62be3d47680003d433cea8351384388e590b` |
| Assembly SHA256 | `9C4E3A1963D7678C9B94055ABE89FDB53A02976484B7DB622D8FB35A3D894DA0` |
| Working directory | `.artifacts/main-integration/worktree/src/SimulationPlatform.Api`, checked out on main |
| URL / process at verification | `http://localhost:5070`, PID31740, one API instance; no API on5072 |
| Database | Existing local `simulation_platform`, PostgreSQL17.11, localhost5432;16 migrations including `20261126062348_DecisionSlotsAndCorrections` |
| Readiness | `/health/ready` HTTP200 `Healthy`; platform/Identity migrations and required tables/roles pass |
| Frontend proxy | Running Vite `http://localhost:5173`, `/api` and `/hubs` target `http://localhost:5070`; authenticated workspace request through proxy passed |
| Live policy-v2 session used for checks | `fc1dd9f5-658d-4451-b6bf-ab21ac400346`; authorized buyer/seller workspace200, instructor readiness200, Honeyville bootstrap ready |
| Authorization | Anonymous workspace401, student instructor-readiness403, unrelated legacy-session access404 |
| SignalR | Actual WebSockets on `/hubs/sessions` and `/hubs/world`: three-account session join/leave, two-player roster, accepted idle pose, snapshot recovery and departure cleanup passed |

No economic submission, correction or session progression was needed for these live checks. Restart discards transient presence as designed; clients use existing snapshot/epoch recovery. The subsequent reporting commit contains documentation only: the runtime's explicit source revision above is not claimed to change when Markdown is committed. Its production tree is verified identical to main. No browser acceptance, new classroom capacity benchmark or resolution of HTTP422 is claimed.

## Final verification and remaining work

Before ordinary push, verify the reporting commit contains only this document and its sanitized verification JSON; production/scripts/tests still equal62fb62b. After push, verify `git rev-parse main origin/main` and `git ls-remote origin refs/heads/main` agree; no force option is used. The original reliability ref and every preserved dirty-file hash must remain unchanged. The original dirty checkout is intentionally **not switched to main**; use the clean main worktree to avoid accidentally running its unfinished code.

Remaining blockers are separate from the completed branch reconciliation: authorized-member/browser validation of the legacy session; review of nullable gameplay recovery metadata and native workspace support; unapproved active-session deletion changes; outstanding dependency advisories; previously measured thirty-student latency/deployment conditions. No database cleanup is authorized by this batch. Do not confuse an integrated Git history with a resolved frontend policy-selection issue.
