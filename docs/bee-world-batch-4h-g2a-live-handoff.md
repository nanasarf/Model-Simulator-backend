# Batch 4H-G2A — Secure live Honeyville prerequisites

## Ready for frontend G1 diagnosis

The isolated API and intended F2 accounts are usable. A new, separately published Honeyville Paired Quotation v2 scenario and new disposable classroom/session were created through ordinary authenticated workflows. The session is **Running / Briefing**, with two active students in one team and their BUYER/SELLER roles. Both world bootstraps return `ready`; both students entered `/hubs/world`, recovered a two-player roster and received controller leases.

**Movement acceptance is NOT RUN. No movement defect is established or fixed.** Setup invoked only `EnterWorld`, `RecoverWorld` and `LeaveWorld`, then disconnected its test transports. It did not call `MoveWorld`, submit quotations, execute a period, complete a session or close the new classroom. No application, frontend, physics, geometry or movement-rule changes were made.

## Verified environment and identifiers

| Item | Verified value |
| --- | --- |
| API | **http://localhost:5073** |
| API process | **46912**, existing process retained |
| Runtime commit | `0d9817a3db29b0195354d1e5d4495a89d8b4dd41` |
| ProductVersion | `1.0.0+0d9817a3db29b0195354d1e5d4495a89d8b4dd41` |
| API assembly SHA-256 | `dbe498cbf04480e49d776f6d5952dc718bbf8d69b8ed1c801cf991c074902cab` |
| API readiness | HTTP 200, `Healthy` |
| Database | **simulation_4he1_20261217053454_56bfcc**, local PostgreSQL, localhost:5432 |
| Migrations | 16 applied; `20261126062348_DecisionSlotsAndCorrections` present |
| Frontend | **http://127.0.0.1:5176**, existing Vite process retained |
| Proxy | `/api` and `/hubs` to localhost:5073; fresh-session authenticated recovery through proxy verified |
| New classroom | `1cea0dba-51a9-40c8-b550-c1e28426acea` |
| New Running session | **e8df12fa-a0c7-4a1d-b081-11ed941e91bb** |
| Newly published scenario | `9f945403-1f94-463c-8d49-eaee7e410c2a` |
| Buyer/seller team | `543badbc-3ca3-4485-bcdc-f4ac9521b744` |
| Frozen gameplay | `Honeyville.PairedQuotation`, version 2 |
| World template | `honeyville.market-foundation`, version `1.0.0` |
| Projector | `Economics.CompetitiveMarket.World`, version `1.0.0`; schema 1 |

Runtime application source still matches main; later integration commits were documentation only. No API was restarted or replaced. The historical prepared session `a1074ae9-dc69-4dec-a806-d8a365397fd5` was not reopened or modified; do not use that Completed session for movement acceptance.

### Non-secret test identities

| Role | Account ID | Private configuration prefix |
| --- | --- | --- |
| Instructor | `98f2f3b1-19f2-49cb-b189-4e455ff9e66c` | `MODEL_SIMULATOR_F2_INSTRUCTOR_` |
| Buyer / controlled bee | `6c3e76bc-00c6-438e-85f8-a0ba4740f1ae` | `MODEL_SIMULATOR_F2_BUYER_` |
| Seller / peer bee | `10de0962-d271-4fbd-9699-a82f1f167a9d` | `MODEL_SIMULATOR_F2_SELLER_` |

Each prefix has `EMAIL` and `PASSWORD` values in the current Windows user's private environment. All three authenticate to this exact database/API. E1 and legacy 4E profiles return 401 on this API; those identities belong to other databases. Do not interchange profile credentials or tokens. F2 credentials were verified and left unchanged.

Only non-secret session/classroom selectors were newly configured as `MODEL_SIMULATOR_G2A_SESSION_ID` and `MODEL_SIMULATOR_G2A_CLASSROOM_ID`. Do not print password variables, tokens or lease identifiers, and do not put credentials in VITE-prefixed variables.

## Credential incident and containment

The exposed value was **MODEL_SIMULATOR_4E_BUYER_PASSWORD**, for synthetic legacy buyer account `7468bc28-6890-43df-85ef-a6c15e0b5890`. It was found in two retained frontend command-output records. The value itself is intentionally absent from this report, artifacts and commands.

Read-only inventory located matching copies of that identity in `simulation_platform` and disposable clone `simulation_cleanup_verify_20261215212931`; the exposed password was valid in both. A narrowly scoped administrative helper used the existing ASP.NET Identity `UserManager` reset and security-stamp APIs, inside transactions, for exactly that account in those two databases. It did not add a password-reset endpoint or directly manufacture a password hash.

Both copies received separate randomly generated replacements and changed security stamps. **146 existing refresh-token rows** were revoked in the primary database and **111** in the clone. A non-secret `Identity.TestCredentialRotated` audit event was appended in each transaction. The primary replacement was stored privately in the existing legacy variable; the unused clone's unique replacement was not retained. Restoring access to that archive copy would require an authorized reset.

Actual API verification on the legacy account's own API confirmed:

- Old password: rejected with HTTP 401.
- A pre-rotation access token: rejected with HTTP 401.
- A pre-rotation refresh token: rejected with HTTP 401.
- Privately configured replacement: authenticates successfully.

This security operation necessarily updated only the confirmed compromised synthetic Identity account in the shared development database and its clone. Classroom/session row fingerprints were unchanged in both. No historical classroom, economic submission, result or scenario data was edited. New Honeyville preparation took place only in the separate port-5073 database.

### Revocation and retained-output limits

HTTP JWT validation rechecks security stamps on each request; old access tokens therefore fail immediately, independently of expiry. Refresh tokens were explicitly revoked. Default lifetimes are ten minutes for access and fourteen days for refresh, with thirty seconds of JWT clock skew.

Already established transports are not an immediate per-account kick mechanism. The world hub has `CloseOnAuthenticationExpiration=true` and closes at its authentication-ticket expiry; reconnecting with the old token is rejected. The session hub is not configured for equivalent automatic expiry closure, so an already-open session transport should be explicitly disconnected. Protected HTTP reads/decisions still require fresh valid authorization. No claim is made that every pre-existing transport was synchronously aborted; unrelated APIs were not restarted to force that result.

The retained transcript's ACL permits only the local user, SYSTEM and Administrators. It was preserved as restricted audit evidence, not copied into Git or rewritten/deleted. Any exported or managed-service copies require the operator's own access/retention review; this task cannot erase historical chat output. Do not upload that raw transcript. Credential rotation contains current use but does not make credential-containing history suitable for public release.

Review also found no additional same-value aliases in user configuration and no plaintext copy in 10,269 scanned backend/frontend source, configuration and text-artifact files. Git object storage, compiled binaries/dependencies, files over 100 MB, immutable backups and managed remote history were outside that plaintext scan. Five old invalid fixture databases reject all connections (`datconnlimit=-2`) and could not be inspected. Any repaired/restored database or backup must have this legacy test identity reset/disabled before being exposed to a running API. No backup or invalid database was deleted or modified.

## Exact existing movement test command

Run from the frontend project directory. The prepared backend-local config selects the current frontend/proxy, retains the existing browser/viewport/renderer settings, redirects test output to backend artifacts and disables traces/video that could retain authentication data. It changes no test assertions or application code. `--list` was run successfully; **the movement test itself was not run**.

```powershell
$env:API_ORIGIN = 'http://localhost:5073'
$env:WORLD_SESSION_ID = [Environment]::GetEnvironmentVariable('MODEL_SIMULATOR_G2A_SESSION_ID','User')
$env:WORLD_STUDENT_EMAIL = [Environment]::GetEnvironmentVariable('MODEL_SIMULATOR_F2_BUYER_EMAIL','User')
$env:WORLD_STUDENT_PASSWORD = [Environment]::GetEnvironmentVariable('MODEL_SIMULATOR_F2_BUYER_PASSWORD','User')
$env:WORLD_PEER_EMAIL = [Environment]::GetEnvironmentVariable('MODEL_SIMULATOR_F2_SELLER_EMAIL','User')
$env:WORLD_PEER_PASSWORD = [Environment]::GetEnvironmentVariable('MODEL_SIMULATOR_F2_SELLER_PASSWORD','User')
node .\node_modules\@playwright\test\cli.js test e2e/world-live.spec.ts --config C:/Users/ennxk/COMSCI/ModelSimulator/ModelSimulator-backend/.artifacts/4h-g2a/playwright.g1.config.mts
```

The config is available on this verified host. A sanitized copy is provided with the handoff evidence. Keep these environment values private; assignments above produce no credential output. Already-open shells and automations must explicitly reload user configuration rather than reuse stale inherited values. Use separate buyer/seller browser contexts, not the instructor account for a controlled bee.

The existing `world-live.spec.ts` is movement-only. Do not substitute the combined quotation/economic lifecycle test during preparation: that test can submit decisions/complete sessions and currently has a separate API allowlist requiring frontend review.

## Expected conditions and G1 diagnostic scope

- Session stays Running, not Paused or Completed; both students remain active, in the same team, with their assigned roles.
- Each student must enter the authorized world and own its current lease. Close other tabs controlling the same account/session. Setup connections have been explicitly released, so they retain no controller lease.
- Presence protocol remains v1. Both admissions returned geometry hash `d9e984756b42489ee9fc7abb97c026d26c2187fd6ce20762b66effe4009dd5b9`; the server's existing bounds, speed, collision, sequence and lease rules remain unchanged.
- No proximity, movement or world connectivity is required for economic access. This task submitted **zero economic actions and zero executions**.
- Frontend G1 should capture document visibility/focus, canvas `activeElement`, actual keydown/keyup delivery, Phaser frame/velocity/local-position samples, controller state, invocation sequence/count, SignalR success/error and owner/peer position changes for the same input interval. Record lease presence/ownership, not the raw lease secret; never log authentication material.
- Headless SwiftShader rendering and multi-page focus remain diagnostic variables. Lease issuance and a two-player roster do not prove successful keyboard movement or physics.

## Validation record and remaining work

PASS: credential identification/rotation in both confirmed copies; stamp/token invalidation; three F2 logins and session authorization; fresh publication/admission/role assignment/start; two ready bootstraps; two hub admissions, controller leases and two-player recovery; correct proxy target; API readiness and sixteen migrations; zero decisions/executions; original thirteen unrelated backend files preserved. No application files or movement rules changed.

NOT RUN: live movement acceptance, focus/physics diagnosis, movement throughput, new reconnect/pause/revocation exercises for this fresh session, and a new full regression/build of unchanged application code. The temporary Identity maintenance helper built successfully; its administrative result was checked against actual APIs. Prior batch test totals are not counted as fresh results here.

The API and proxy remain available. This is a single-instance local test environment, not a remote deployment. Frontend should now resume G1 using the exact fresh session and capture the missing diagnostics before attributing a movement defect.
