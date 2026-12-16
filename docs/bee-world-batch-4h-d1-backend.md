# Batch 4H-D1 — Frozen gameplay recovery finalized on main

## Integration and approval

Verified on 2026-12-15 America/Chicago (2026-12-16 UTC). Both local and fetched remote main started at **`295afb083a19cb979a39c5e61e097c06e7f0348f`**. Remote main had not diverged. C1 local/remote both referenced **`160ee5b57b56f56b7e3137123fd6c97e19ca8469`**. Main was confirmed to be its ancestor.

The exact approved C1 history comprises:

| Commit | Scope |
|---|---|
| `22655191a91be7fe72c66ac3a562da14f839f988` | Frozen gameplay recovery metadata, opaque unavailable-policy handling, consumer contract and tests |
| `160ee5b57b56f56b7e3137123fd6c97e19ca8469` | C1 handoff and sanitized validation record |

Integration used clean branch `integration/bee-world-4h-d1` in `.artifacts/4h-d1/worktree`, created from main then fast-forwarded to C1. After fresh validation, the existing clean main worktree at `.artifacts/main-integration/worktree` was fast-forwarded to **160ee5b**. No conflicts, force operations, squash, rebase or history rewrite occurred. The original reliability and C1 branch refs remain unchanged.

GitHub branch metadata was checked: main was unprotected with no required status-check contexts. No additional repository approval gate was found; the user's D1 directive authorizes this integration. Publication uses ordinary non-force `git push origin main:main`, with a second fetch/ref check before publishing. This D1 report and its evidence are a subsequent documentation-only commit; the validated production integration remains160ee5b. Final main/origin ref equality is verified after publication. Obtain the reporting tip with `git log -1 -- docs/bee-world-batch-4h-d1-backend.md`.

## Exact approved changes and preservation

C1 contributes exactly **7 files,540 additions,2 deletions**:

1. `src/SimulationPlatform.Application/Classrooms/WorkflowContracts.cs`
2. `src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.cs`
3. `tests/Tests.Unit/FrozenGameplayRecoveryContractTests.cs`
4. `tests/Tests.Integration/FrozenGameplayRecoveryTests.cs`
5. `docs/contracts/session-recovery-gameplay-v1.ts`
6. `docs/bee-world-batch-4h-c-backend.md`
7. `docs/acceptance/4h-c1/validation.json`

The two production changes expose the existing binding from the frozen session manifest and allow authorized metadata-only recovery for an unavailable policy, withholding policy-controlled data. No historical manifest, equation, economic confirmation/correction, specialized workspace gate, migration, multiplayer protocol or classroom deletion rule changed. In particular, `MarketWorkspace.cs` and `EfClassroomWorkflow.Lobby.cs` match the original main implementation. Both C1 commits and the seven-file content were reviewed; no live credentials, JWTs, private keys or credential JSON keys were found. No private working-tree patch, backup or raw application log is committed.

All **13 previously reported dirty files** were copied again and SHA256-checked against the original preservation snapshot. Private D1 copies and patch: `.artifacts/4h-d1/preserved/`, `preservation.json`, `working-tree.patch`. The original checkout remains on `backend/bee-world-4g-reliability` at62fb62b. No stash/reset/clean, forced checkout or import of those dirty files was used. Their exact paths/hashes appear in [D1 validation](acceptance/4h-d1/validation.json).

Preserved work includes the active-session deletion change and its tests; native MarketWorkspace broadening and tests; old metadata DTO/emitter edits; role-isolation assertions; classroom/milestone documentation; local handoff and cleanup evidence. Some preserved metadata hunks now overlap approved C1, but the original files remain byte-identical. Reconcile those hunks separately rather than blindly applying the old patch to main.

## Fresh build and regression validation

The clean D1 candidate160ee5b ran:

| Check | Fresh result |
|---|---|
| Release solution build | PASS —0 errors,91 existing restore/advisory/compiler/analyzer warnings |
| Unit tests |151 passed,0 failed/skipped |
| Architecture tests |6 passed,0 failed/skipped |
| PostgreSQL integration tests |160 passed,0 failed/skipped;~102s |
| Total |**317 passed** |
| TypeScript consumer contract |PASS using existing `tsc --noEmit --strict --target ES2020` |
| Integrated-main API rebuild |PASS —0 errors,28 existing warnings |
| Final live API/proxy checks |**18 passed**,0 failed |

The full suite includes policy-v2 confirmation/correction/concurrency, admission/lifecycle, readiness, multiplayer authorization/recovery and the nine C1 PostgreSQL-backed HTTP cases. These are actual fresh results, not the historical C1 counts. Test fixtures create/dispose their own unique databases; no shared/production database was reset or downgraded. No dependency reference was changed. Existing dependency advisories remain unresolved by this integration.

### Frozen-binding behavior matrix

| Case | Fresh verification |
|---|---|
| Native CompetitiveMarket | PostgreSQL-backed authorized student/instructor recovery returns explicit `gameplay:null`, with and without world binding; specialized workspace still422 `market.lab_required` |
| Paired laboratory v1 | PostgreSQL-backed authorized student/instructor recovery returns `Honeyville.PairedQuotation` version1, including a fresh API host reading the same database |
| Paired laboratory v2 | Same regression coverage for version2; real development API and actual C2 proxy also verified with existing private accounts |
| Unknown identifier / unavailable version | PostgreSQL-backed HTTP tests return exact opaque identifier/version, null visible state and empty policy-controlled arrays; unauthorized callers rejected; specialized economic endpoint remains422 |
| Other model | ShortRunMacro's actual null binding verified |
| Frozen source | Later publication does not change the existing session's binding/hash; no inference from world/model/version/phase |
| Compatibility/isolation | Explicit null survives null-omitting serializer options; old consumers tolerate additive metadata; anonymous, cross-session/owner and privilege-escalation requests remain rejected |

The actual development database has22 unbound,10 v1 and37 v2 manifests, with no unknown binding. Configured private handoff accounts have v2 sessions, not authorized native/v1 memberships. Consequently native/v1/unknown behavior is verified through the fresh isolated PostgreSQL/API tests, **not claimed as direct live developer-database requests**. No existing binding or membership was changed to manufacture such a probe. The exact legacy session's authorized-member/browser check still requires its legitimate account; it was not impersonated.

## Running integrated main and frontend proxy

The API was rebuilt from the **main worktree after its fast-forward**, rather than reusing the C1 assembly. Actual serving build:

| Item | Verified value |
|---|---|
| Production source |`160ee5b57b56f56b7e3137123fd6c97e19ca8469` |
| Product version |`1.0.0+160ee5b57b56f56b7e3137123fd6c97e19ca8469` |
| Assembly SHA256 |`1EF2E1DAE2BC4A7AEAD3744B881659671E59CA459AD679D2953E4EF9AC27415D` |
| Working directory |`.artifacts/main-integration/worktree/src/SimulationPlatform.Api`, main checkout |
| API listeners |`http://localhost:5070` and compatibility listener `http://localhost:5071` |
| Instance count |**One process**, PID48036 at verification, owning both listeners and one presence store |
| Database |Existing local `simulation_platform`, PostgreSQL17.11, localhost5432 |
| Migrations |All16 applied, including `20261126062348_DecisionSlotsAndCorrections`; no schema change |
| Readiness |HTTP200 `Healthy` on both API listeners |
| Actual C2 frontend |`http://127.0.0.1:5174`, proxy target `http://localhost:5071` |

The current C2 handoff uses5174→5071, rather than the older5173→5070 assumption. An initial probe to5173 returned404 and was retained as a failed wrong-target diagnostic; that process also returned404 for `/auth`. Investigation found the older frontend C1 API still on5071 while main was on5070. Both known API processes were verified before stopping them. One rebuilt main process now serves both existing ports using standard `--urls http://localhost:5070;http://localhost:5071`. This preserves the C2 frontend configuration and consolidates in-memory presence authority. No frontend file or multiplayer implementation was changed, and the unrelated5173 process was left untouched.

The **final**18 checks all passed: readiness; three existing ordinary logins; authorized instructor/buyer/seller recovery with exact v2 binding and no raw manifest/config disclosure; both existing v2 workspaces; the actual5174 proxy returning the new metadata; anonymous401, instructor-view escalation403 and cross-session404; and both students retrieving their previously completed C2 result through main. That result remains period1, midpoint price50, quantity1. No quotation, correction or lifecycle transition was submitted by D1. Backend checks do not constitute a new browser acceptance run.

Operational metadata/logs are private under `.artifacts/4h-d1/`. Earlier PID11288 was an intermediate main process; PID33876 was the separate C2 C1 process. Both were stopped for consolidation. The final process is left available for manual acceptance; PIDs are snapshots and must be correlated with command/listener before later shutdown. A subsequent D1 reporting commit changes documentation/evidence only, so its production tree is verified equal to the running source above.

## Final checks and remaining limitations

Before push: verify the reporting commit contains only this report and sanitized D1 evidence; all runtime/tests/contracts still equal160ee5b. After ordinary push: confirm local main, origin/main and `git ls-remote origin refs/heads/main` agree; verify the C1/reliability refs and all13 original hashes remain unchanged. The clean main worktree remains available independently of the dirty original checkout.

No migration, cleanup, historical scenario conversion, economic equation change, native-workspace broadening, classroom deletion change or new multiplayer semantic is part of D1. Existing capacity/network/token-expiry/dependency-advisory limitations remain. Unknown policies are opaque metadata, not a support declaration. Native policies still require their generic workflow; a legitimate specialized-endpoint422 is not suppressed. Frontend C2 lifecycle success is the user-reported prior result; D1 verifies its read-only continuity, not a fresh browser execution or20–30-student capacity certification.
