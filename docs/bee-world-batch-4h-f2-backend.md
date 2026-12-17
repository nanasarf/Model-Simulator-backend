# Batch 4H-F2 — Verified E1 integration into main

## Integration outcome

E1 was integrated by a normal fast-forward and non-force push. The application integration point is **0d9817a3db29b0195354d1e5d4495a89d8b4dd41**. This contains the approved E1 HEAD `110c87a84e56c8e5aab95e4eb28c63638c7154ea` plus a test-only change allowing a separate localhost:5073 target and F2 credential namespace. The application source, existing test assertions, economic models and versioned consumer contracts are unchanged from approved E1. Subsequent F2 report/evidence commits are documentation only.

Original main was `4dc611979533b9a44f38db7fc9251b8c0fe49210`. Fetch confirmed local/remote equality and ancestor relationship. GitHub reported main unprotected with no required status checks. No AGENTS.md or additional repository approval gate was found; the explicit F2 integration directive authorized publishing. Main's clean worktree was advanced with `merge --ff-only`, then pushed normally. No history rewriting, force push, squash or removal of source branches occurred.

Validation used a new clean worktree at `.artifacts/4h-f2/worktree` on `integration/bee-world-4h-f2`. The original dirty reliability checkout, original E1/C1 branches and existing API environments were preserved. All thirteen unrelated backend files and all ninety-two existing modified/untracked frontend files were fingerprinted and verified unchanged.

## Commit and scope review

| E1 commit | Reviewed scope |
| --- | --- |
| `b628bd9` | Workflow projection, confirmed audited closure, transaction fence, authorization/revocation integration, contracts and focused tests |
| `fd11915` | Execution availability follows frozen transitions and initialized state |
| `2c648c0` | Notification targets survive presence cleanup/outbox races |
| `2a4c825` | E1 report and sanitized validation evidence |
| `dabd4a0` | Private frontend preparation and cancelled-session reconnect testing |
| `110c87a` | Published frontend handoff, UTF-8 report and complete response examples |

The comparison contained 33 files, 3,189 additions and 18 deletions before the F2 test-tool configuration change. The large response-example and test files were inspected; generated evidence contains synthetic session/classroom IDs, counts, versions and status observations, not passwords, JWTs, refresh tokens, private quotation values or real student information. E1's retained failed-notification evidence was not discarded.

F2 commit `0d9817a` changes only three existing test scripts: API target may be localhost:5072 or localhost:5073, credential profile may be E1 or F2, and the SignalR driver accepts that allowlisted local URL. Defaults preserve the original E1 procedure. This was necessary to avoid replacing the active E1 API or its private test credentials. No application service, equation, scenario manifest, gameplay policy, migration or frontend source changed in F2.

See [scope and validation summary](acceptance/4h-f2/validation-summary.json) and [review manifest](acceptance/4h-f2/integration-review.json).

## Fresh backend validation

| Check | Result |
| --- | --- |
| Full Release build | PASS; 0 errors, 91 existing dependency/environment/analyzer warnings |
| Unit suite | PASS; 151 |
| Architecture suite | PASS; 6 |
| PostgreSQL integration suite | PASS; 175 |
| Total backend regressions | **332 PASS, 0 failed, 0 skipped** |
| Live HTTP/SignalR acceptance at the integrated commit | **34 PASS** |
| Post-integration Release build | PASS; 0 errors, 34 incremental warnings |
| Post-integration E2 browser acceptance | **2 PASS, 0 failed, 0 skipped** |

The full suites ran against the clean candidate at the same immutable commit that main then received. After main integration that exact commit was rebuilt, launched and used by the browser tests. A successful build was not substituted for live tests.

Coverage includes frozen/nonstandard workflow graphs; participant readiness and instructor commands; native/v1/v2 compatibility; owner versus unauthorized access; Running/Paused/Draft cancellation; genuinely executed Completed-history preservation; multiple sessions; current readiness/role revocation; durable duplicate receipts; stale impact/generation rejection; join/confirmation/correction/execution races; rollback before commit; presence cleanup before outbox delivery; and session/world authorization and reconnect recovery. Existing model, mathematical, privacy and ordered presence regressions remain enabled.

The 34 live HTTP/WebSocket checks use independent authenticated participants and a newly created test database. They verify confirmed closure, audited receipt recovery, old-quotation retry rejection, revoked access, both hub notifications and denial after physically stopping/reconnecting transports. This run used port 5073 before the fast-forward; it tested exactly the commit then integrated. Evidence: [live-http-signalr.json](acceptance/4h-f2/live-http-signalr.json).

## Post-integration combined E1/E2 browser validation

The existing frontend E2 source was tested without modifying or committing it. Its Git HEAD was `8ff00946c626a565b62cbb9dca8fa27b01340468`, with the previously implemented E2 working-tree changes still uncommitted. Do not interpret backend integration as a frontend merge or a production frontend release.

Copies of the actual `session-workflow-live-e1.spec.ts` and `classroom-closure-live-e1.spec.ts` ran from backend artifacts. Only module import locations, output directories and hardcoded evidence version labels were adapted; test assertions and application interactions were unchanged. A separate Playwright configuration used the integrated API through a new Vite proxy. Traces/video were disabled; raw screenshots/logs remain in ignored backend artifacts. Original frontend test/source/evidence files remained byte-for-byte unchanged.

1. **Three-account workflow visibility: PASS.** Independent instructor, buyer and seller browser contexts logged in through the actual UI. All received authorized Briefing workflow. Students received paired-v2 workspaces and their respective roles. Briefing exposed no round-ready control and the running instructor view exposed no Start control. The prepared session was not mutated.
2. **Confirmed React closure: PASS.** The test created a separate classroom with one Running and one Paused v2 session, two students in each, using authorized APIs. The React dialog previewed two active sessions, four active participations and two distinct affected students. It required reason and explicit confirmation. Closure returned HTTP 200 and a committed receipt. Both students were redirected to `/student`; direct session requests returned 404. Owner receipt recovery succeeded.

Database verification confirmed both sessions are Cancelled, both retain the original classroom foreign key and frozen manifests, there are zero active participants and zero live role assignments. Existing completed-result preservation is covered by the fresh PostgreSQL integration tests; these two browser scenarios did not claim to execute/revalidate an entire market round.

Sanitized evidence: [browser-workflow.json](acceptance/4h-f2/browser-workflow.json), [browser-closure.json](acceptance/4h-f2/browser-closure.json), [database-verification.json](acceptance/4h-f2/database-verification.json).

## Running integrated environment

- API: **http://localhost:5073**; Development; process **46912**.
- ProductVersion: **1.0.0+0d9817a3db29b0195354d1e5d4495a89d8b4dd41**.
- Assembly SHA-256 and exact build/source context: [runtime-environment.json](acceptance/4h-f2/runtime-environment.json).
- This API was built from the clean integration worktree at the exact main integration commit, not from the old dirty checkout or an old main assembly. A documentation-only main commit does not change its application source.
- Dedicated database: **simulation_4he1_20261217053454_56bfcc**, local Docker PostgreSQL, localhost:5432.
- Sixteen migrations applied, including **20261126062348_DecisionSlotsAndCorrections**. No migration was added.
- `/health/ready`: Healthy.
- Separate E2 frontend proxy: **http://127.0.0.1:5176**, process **8924**; `/api` and `/hubs` target localhost:5073.
- One API instance per database/session universe. Other local API processes serve separate databases and do not provide distributed presence.

The fresh unclosed F2 classroom is `0a6f8028-36ec-47cf-b7c7-11f1905c1103`; its Running/Briefing session is `a1074ae9-dc69-4dec-a806-d8a365397fd5`, scenario `5f029402-c4e0-4e08-8efa-513c22a27eba`, team `dbaf4577-7043-483f-904a-22e43a209d0e`. The buyer and seller are independently authenticated and designated in that same team. The browser closure used a different newly created classroom, leaving this prepared session intact.

Private account values are stored only in the current Windows user's environment as `MODEL_SIMULATOR_F2_{INSTRUCTOR,BUYER,SELLER}_{EMAIL,PASSWORD}`. The browser runner privately mapped these to the existing E2 test process's E1-named input variables and supplied the F2 prepared-session ID. No E1 credential variable was overwritten, and no password/token is committed or printed. Keep credentials out of VITE-prefixed variables, source files and public evidence.

The original shared API on 5070/5071 and original isolated E1 API on 5072 were not restarted or replaced. In particular, changing Git main does not upgrade the still-running protected shared API; use **5073** for the verified integrated build. Both the new API and test frontend proxy are intentionally left available. Stop only their verified process IDs when finished; do not stop all dotnet/node processes.

## Shared-data and audit safety

All closing/cancelling requests targeted newly created fixture/test databases. The shared `simulation_platform` database was queried read-only for before/after verification. Its complete classroom and session row fingerprints and counts are identical: [before](acceptance/4h-f2/shared-database-before.json), [after](acceptance/4h-f2/shared-database-after.json). No shared classroom was closed and no shared session was cancelled. The historical session from the earlier 422 investigation was not modified.

No database reset, shared TRUNCATE/DROP, foreign-key nulling, audit deletion or economic-outcome edit occurred. The ordinary integration fixture suite disposes only the unique databases it creates, using its established fixture procedure. Live acceptance databases and their audit records are retained. Any later database removal needs separately approved exact scope.

## Reproduction

From a clean main checkout, build Release and run each of `Tests.Unit`, `Tests.Architecture` and `Tests.Integration`; the integration suite requires the existing local PostgreSQL/Docker fixture setup. The live harness now supports a separate target:

```powershell
pwsh -NoProfile -File scripts/run-classroom-closure-acceptance.ps1 -AllowIsolatedTestData -ApiPort 5073 -CredentialProfile F2 -SignalRModule <existing-frontend-node_modules/@microsoft/signalr>
```

This requires coordinating the occupied port first; it refuses to replace an existing process. By default it creates a new isolated database, runs bounded acceptance and stops only its API. `-PrepareFrontend -KeepApi` prepares an unclosed v2 session but refuses to overwrite existing F2 private account configuration. Reuse current accounts through supported workflows rather than resetting credentials/history.

For browser reproduction, point a separate Vite process at 5073 using `API_PROXY_TARGET=http://localhost:5073`, leave `VITE_API_ORIGIN` empty, and use port 5176. Load private F2 credentials into the browser test process, map them to its expected E1-named variables, and set `MODEL_SIMULATOR_E1_PREPARED_SESSION_ID` to the F2 session. Backend-local test copies/configuration are retained under `.artifacts/4h-f2`; their assertion-preserving adaptations are described above. Redirect all evidence into that backend directory to preserve the frontend working tree.

## Remaining limits

Single-instance presence is still required. These tests do not certify remote deployment, renewed 20–30-student capacity, physical-device rendering performance or accessibility. Existing dependency/security advisories and local MSVC LIB-path warnings remain; no unrelated package upgrades were introduced. Frontend E2 changes remain uncommitted and require the frontend team's own integration workflow. No visual redesign or new economic feature was started.
