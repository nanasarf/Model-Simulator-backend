> Integration update: E1 is integrated into main. See [Batch 4H-F2](bee-world-batch-4h-f2-backend.md) for the verified integrated API on port 5073. The staging details below describe the earlier E1 handoff.

# E1 to E2 — Published contract and verified live environment

Branch: `backend/bee-world-4h-e1`. Original reviewed delivery: `2a4c825142c57365c48aab4a61b95c34920aa6c1`. Running API build: `dabd4a060cf8a22e941ecb232fbd1dd7a199e1db`, ProductVersion `1.0.0+dabd4a060cf8a22e941ecb232fbd1dd7a199e1db`. This adds handoff/provisioning/reconnection test tooling only; all 167 recorded runtime source/configuration hashes match reviewed E1. Subsequent handoff documentation does not change runtime C#.

Main remains `4dc611979533b9a44f38db7fc9251b8c0fe49210`. Do not merge until E2 acceptance and integration review pass. All thirteen unrelated original modified/untracked files remain byte-for-byte unchanged.

## GitHub contracts and evidence

- [Detailed E1 report](https://github.com/nanasarf/Model-Simulator-backend/blob/backend/bee-world-4h-e1/docs/bee-world-batch-4h-e1-backend.md)
- [Exact TypeScript types](https://github.com/nanasarf/Model-Simulator-backend/blob/backend/bee-world-4h-e1/docs/contracts/session-workflow-v1.ts)
- [Exact C# records](https://github.com/nanasarf/Model-Simulator-backend/blob/backend/bee-world-4h-e1/src/SimulationPlatform.Application/Classrooms/LifecycleContracts.cs)
- [Full real response examples](https://github.com/nanasarf/Model-Simulator-backend/blob/backend/bee-world-4h-e1/docs/acceptance/4h-e1/frontend-response-examples.json)
- [Running environment and session IDs](https://github.com/nanasarf/Model-Simulator-backend/blob/backend/bee-world-4h-e1/docs/acceptance/4h-e1/frontend-environment-handoff.json)
- [Fresh 34-case HTTP/WebSocket/reconnection results](https://github.com/nanasarf/Model-Simulator-backend/blob/backend/bee-world-4h-e1/docs/acceptance/4h-e1/handoff-reconnection-acceptance.json)

These are tracked repository files, not private artifacts-only documents. Fetch the branch in a clean integration checkout.

## Available environment

**API: http://localhost:5072**, Development, one instance, process **44712** at verification. Dedicated database: **simulation_4he1_20261216060901_5185c8**, localhost:5432, local Docker PostgreSQL. All sixteen existing migrations are applied, including `20261126062348_DecisionSlotsAndCorrections`. `/health/ready` returns `Healthy`. No new E1 migration is needed.

The shared main API on 5070/5071 (process 48036) was not replaced. Do not silently repoint its frontend. This is a same-machine localhost handoff; remote users need a separately authorized reachable development environment/tunnel. No remote deployment is claimed.

Three separate accounts were registered and authenticated, with the buyer/seller designated in the same team. Registration, classroom admission/approval, session join, team/role selection and readiness used actual APIs. Only the established local synthetic-instructor Identity role assignment procedure used SQL; no runtime membership was inserted through SQL.

Credentials are configured privately in the current Windows user's environment:

```text
MODEL_SIMULATOR_E1_INSTRUCTOR_EMAIL
MODEL_SIMULATOR_E1_INSTRUCTOR_PASSWORD
MODEL_SIMULATOR_E1_BUYER_EMAIL
MODEL_SIMULATOR_E1_BUYER_PASSWORD
MODEL_SIMULATOR_E1_SELLER_EMAIL
MODEL_SIMULATOR_E1_SELLER_PASSWORD
```

Load these privately into browser automation, without echoing values or committing them. Already-open shells need an explicit refresh. Never place credentials in VITE-prefixed variables:

```powershell
foreach ($role in 'INSTRUCTOR','BUYER','SELLER') {
  foreach ($field in 'EMAIL','PASSWORD') {
    $name = "MODEL_SIMULATOR_E1_${role}_${field}"
    [Environment]::SetEnvironmentVariable($name, [Environment]::GetEnvironmentVariable($name,'User'), 'Process')
  }
}
```

Use `POST /api/v1/auth/login` with `{email,password}`, then bearer authentication. Use independent instructor/buyer/seller browser contexts. Main API tokens do not substitute for authentication against this database.

Fresh E2 session, left Running/Briefing:

- Classroom: `492756e2-0550-4045-b0cd-2e76d0907e34`
- Session: `738bd9cf-54ae-4b0e-bfa0-3d576f70ee53`
- Frozen scenario: `26a55868-4a4a-4f52-8c42-00a29a003123`
- Buyer/seller team: `fe5766c3-a121-4d71-a11b-7b3fba400e27`
- Gameplay: `Honeyville.PairedQuotation`, version 2, with Honeyville world binding.

Response examples were captured using a different newly created disposable classroom, subsequently closed; the fresh E2 session above was untouched. For further closure tests, create another classroom using these accounts, admit both students, publish/select v2, create the session/team, designate buyer/seller and launch through existing workflows. Never reopen cancelled historical outcomes.

Use a separate frontend development process with the existing Vite API/WebSocket proxy:

```powershell
$env:API_PROXY_TARGET = 'http://localhost:5072'
$env:VITE_API_ORIGIN = ''
npm run dev -- --port 5175
```

Use relative `/api` and `/hubs` URLs. No frontend files were modified. Leave the existing shared frontend process unchanged.

## Endpoints and workflow

| Endpoint | Authorization and behavior |
| --- | --- |
| `GET /api/v1/sessions/{id}/workflow` | Owning instructor or active participant; frozen graph, phase/period/status, readiness and commands |
| `GET /api/v1/sessions/{id}/state` | Existing recovery, including frozen nullable gameplay |
| `GET /api/v1/classrooms/{id}/closure-impact` | Owning instructor; current impact and fingerprint |
| `POST /api/v1/classrooms/{id}/closure` | Owning instructor; confirmed impact, reason and Idempotency-Key |
| `GET /api/v1/classrooms/{id}/closure` | Owning instructor; recover committed receipt after closure |
| `/hubs/sessions`, `/hubs/world` | Existing authenticated session/presence hubs |

Workflow protocol version is 1. `nextTransitions` comes from the frozen manifest; use each target, command and permission. Participant fields contain only caller-specific evidence; instructor permissions/counts are unavailable to students. `currentRoundReady:null` means no record. Lobby readiness is Draft-only. Round readiness requires Running plus a manifest-required phase. Setting true requires current-phase work and, for v2, a current confirmation; setting false does not require work. Pause disables round readiness. Start/Pause/Resume and per-team execution expose safe blockers. Every mutation revalidates; advisory availability is not a reservation.

Complete real examples in the linked JSON cover `instructorWorkflowDraft`, instructor/buyer/seller Briefing, `buyerWorkflowDecisionBeforeSubmission`, `buyerWorkflowConfirmedBeforeReadiness`, `buyerWorkflowReady`, `instructorWorkflowPaused`, closure impact, and `disposableClosureReceipt`. They contain no quotation values, answers or authentication material.

## Confirmed closure

```http
POST /api/v1/classrooms/{id}/closure
Authorization: Bearer <private token>
Idempotency-Key: <unique key retained with this exact request>
Content-Type: application/json

{"impactToken":"<fresh preview token>","confirm":true,"reason":"Instructor-approved closure of this test classroom"}
```

Explicit confirmation and a nonblank reason of at most 2,000 characters are mandatory; keys are 1–200 characters. Changed impact returns 409 `classroom.impact_changed`: refresh and reconfirm. Identical key/content retries recover the original HTTP 200 receipt; changed content with that key returns 409 `idempotency.conflict`. A new request against an already closed classroom returns 409 `classroom.closed`; use receipt GET. Missing confirmation/reason/key produces a specific 422 error. Anonymous requests receive 401, wrong platform roles 403, and unrelated owners/invisible sessions 404. Legacy DELETE remains compatible for empty classrooms; session history requires confirmed closure, with the existing active-session rejection preserved.

Draft/Ready/Running/Paused sessions become **Cancelled**, keeping the last academic phase/period. They are never marked economically Completed. Completed sessions retain their status, completion timestamp and results. Active participation becomes **Closed**; historical team IDs remain attached, role rows are revoked rather than deleted, and current readiness is cleared. Enrollment rows remain historical but cannot authorize access through the deleted classroom. Other classroom memberships and global Identity accounts remain usable. Join codes are revoked and pending requests cancelled.

Scenario manifests, quotations/submissions, slots, corrections, executions, snapshots/results and classroom-session foreign keys remain intact. Actor, reason, affected sessions and committed status are audited atomically with durable receipt and notification outbox records. Closure does not execute a partial market or release/recalculate outcomes.

Normal listings omit the closed classroom; direct session endpoints return 404, including to its owner. Do not expect `/state` to remain accessible with `status:Cancelled`: display cancellation from the closure receipt. The owner can recover that receipt.

Handle `SessionAccessRevoked` and additive `WorldAccessRevoked` with `{messageId,sessionId,status:"Closed"}` by stopping inputs, discarding pending messages for that session and navigating out. This is an access invalidation, not a presence revision. Do not terminate unrelated classroom access. Notifications may repeat; fresh HTTP authorization and reconnect admission remain definitive.

## Validation and operation

Original E1: 332 regression tests passed (151 unit, 6 architecture, 175 PostgreSQL integration), on runtime `2c648c0`; unchanged runtime hashes were verified for this build. Fresh handoff: Release build passed with zero errors; **34 real HTTP/WebSocket checks passed**, including cancellation, revoked access, both notifications, transport stop/start and denied re-entry after reconnect. The deterministic regression forces presence cleanup before outbox dispatch. These are backend checks, not frontend E2 browser acceptance.

Read-only checks:

```powershell
Invoke-RestMethod http://localhost:5072/health/ready
Get-NetTCPConnection -LocalPort 5072 -State Listen | Select-Object LocalPort,OwningProcess
docker exec modelsimulator-backend-postgres-1 psql -U simulation_platform -d simulation_4he1_20261216060901_5185c8 -Atc 'SELECT current_database(),count(*) FROM "__EFMigrationsHistory"'
```

The API is intentionally left running. To stop later, first verify that PID 44712 still owns 5072 and belongs to the E1 API, then stop only that process. Retain its database/audit records; deletion requires a separate approved scope. Do not stop all dotnet processes.

The bounded acceptance wrapper creates a fresh isolated database and stops its API by default. Optional `-PrepareFrontend -KeepApi` leaves a new unclosed session running and privately configures credentials, refusing to overwrite existing E1 account variables. Reuse the configured accounts for further sessions instead of resetting credentials. Coordinate port usage before rerunning the wrapper.

Single-instance presence remains required. Local success does not certify remote hosting or classroom-scale performance. Existing dependency advisories remain outside this handoff. Main integration, production deployment and frontend browser acceptance have not been performed.
