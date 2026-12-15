# Batch 4H-C1 — Authoritative frozen gameplay metadata

## Implementation and scope

Implemented on isolated branch `backend/bee-world-4h-c1`, based on integrated main `295afb083a19cb979a39c5e61e097c06e7f0348f`, in `.artifacts/4h-c1`. Production implementation commit: **`22655191a91be7fe72c66ac3a562da14f839f988`**. A subsequent documentation/evidence commit does not change that production tree. Main integration is not performed by this batch.

`GET /api/v1/sessions/{id}/state` now always includes **`gameplay`**, using the existing `ScenarioGameplayBinding` record directly from the session's persisted **frozen manifest**. It never resolves this value from the latest scenario draft/publication, model version, world binding, creation date or phase. Existing session authentication, ownership, active-participant authorization and known-policy disclosure remain in place.

The original dirty checkout stays on `backend/bee-world-4g-reliability`; all13 previously preserved files remain unchanged. Its DTO/emitter edits were inspected and independently implemented only to the extent required here. The uncommitted native `MarketWorkspace.cs` fallback, classroom-deletion changes, associated unfinished tests and other documentation were not merged, stashed, overwritten or pushed. No frontend, model equation, confirmation/correction, registry execution rule, database migration or historical frozen record was changed.

## Exact additive HTTP contract

The route stays under APIv1; this is an additive field, not a new endpoint or gameplay version. The existing response properties remain: `sessionId`, `status`, `phase`, `roundNumber`, `modelIdentifier`, `modelVersion`, `teamId`, `roleAssignments`, `availableActions`, `currentRoundSubmissions`, `visibleState`, `version`, `participants`.

| Property | Type and meaning |
|---|---|
| `gameplay` | Always present on a C1 response; `null` or an object containing the frozen binding |
| `gameplay.identifier` | String; opaque authoritative policy identifier |
| `gameplay.version` | Integer; exact frozen policy version, independent of model/world/API versions |

Machine-readable consumer addition: [session-recovery-gameplay-v1.ts](contracts/session-recovery-gameplay-v1.ts). It intersects with the existing recovery DTO rather than duplicating it. C# reuses `ScenarioGameplayBinding?`; the appended optional constructor parameter preserves existing source calls, and `[JsonIgnore(Condition = JsonIgnoreCondition.Never)]` ensures null is emitted even when other null properties are omitted.

Sanitized response **excerpts**, with unrelated existing fields omitted:

```json
{
  "sessionId": "11111111-1111-1111-1111-111111111111",
  "modelIdentifier": "Economics.CompetitiveMarket",
  "modelVersion": "1.0.0",
  "gameplay": null
}
```

```json
{
  "sessionId": "22222222-2222-2222-2222-222222222222",
  "modelIdentifier": "Economics.CompetitiveMarket",
  "modelVersion": "1.0.0",
  "gameplay": { "identifier": "Honeyville.PairedQuotation", "version": 1 }
}
```

```json
{
  "sessionId": "33333333-3333-3333-3333-333333333333",
  "modelIdentifier": "Economics.CompetitiveMarket",
  "modelVersion": "1.0.0",
  "gameplay": { "identifier": "Honeyville.PairedQuotation", "version": 2 }
}
```

Other registered models return their actual frozen binding or null; ShortRunMacro null is covered by integration tests. Null means **no gameplay binding**, not that the model must be CompetitiveMarket. Native scenarios are not upgraded to either laboratory policy.

## Unknown/unavailable binding and privacy

Recovery previously called the policy resolver and threw when a non-null policy was not registered. To satisfy opaque metadata recovery safely, the new path performs the **same authorization first**, then returns the actual unknown identifier/version with `visibleState:null` and empty `roleAssignments`, `availableActions`, `currentRoundSubmissions` and `participants`. Existing public session/model/status/version fields and the caller's team context remain. No private manifest, configuration, outcome or submission payload is returned when its policy-dependent disclosure rules cannot be applied.

For example `{"gameplay":{"identifier":"Future.UnregisteredLaboratory","version":7}}` reports a binding; it does not assert support. The same applies to a familiar identifier with an unsupported version such as99. Publication/action/execution policy resolution is unchanged. The specialized workspace still rejects unavailable policy operations with422; this limited recovery response does not enable economic actions or treat the binding as native gameplay.

For registered v1/v2 and unbound sessions, all other recovery fields retain their existing computation and visibility. The unknown-binding test fixtures simulate archived/uninstalled plugins **only in isolated test databases**; application code performs no writes to frozen manifests.

## Frontend compatibility and endpoint selection

- Existing consumers must continue tolerating additive JSON properties. Tests deserialize the new response using an older consumer shape; existing constructor/old-payload compatibility is covered.
- C1 always emits `gameplay`. During a rolling deployment an older backend can omit it: **absence means metadata unavailable**, not authoritative null. Check property presence before choosing an academic workflow. The TypeScript handoff includes a separate optional rolling-deployment shape.
- For null, select a native workflow according to the actual model identifier/version. Do not call the paired laboratory workspace merely because the model version is1.0.0.
- Enable known laboratory workflows only for the exact supported identifier/version pair: `Honeyville.PairedQuotation`1 or2. Unknown identifiers/versions require an unsupported-policy presentation; do not default to v1/v2.
- A binding is descriptive, not authorization or an action entitlement. Continue fetching the authorized workspace and respecting backend phase, role, capability, input, generation and idempotency checks.

The specialized native-workspace fallback remains excluded. Unbound CompetitiveMarket requests to that endpoint still return **422 `market.lab_required`**, now with metadata available from the generic recovery endpoint so the frontend can route correctly. This patch alone does not claim the frontend HTTP422 issue is fixed. The exact legacy session `59ca34c1-0160-4578-a1d4-7c478f55a83e` was previously verified as unbound; a real authorized-member request/browser check is still not claimed because the configured private handoff accounts do not belong to it. Cross-session access remains404; no impersonation or membership insertion was used.

## Changed files

1. `src/SimulationPlatform.Application/Classrooms/WorkflowContracts.cs` — nullable, explicitly serialized recovery binding.
2. `src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.cs` — reads binding from frozen manifest; unavailable-policy recovery withholds policy-controlled state.
3. `tests/Tests.Unit/FrozenGameplayRecoveryContractTests.cs` —5 serialization, null/opaque-version and old-consumer cases.
4. `tests/Tests.Integration/FrozenGameplayRecoveryTests.cs` —9 PostgreSQL-backed API cases using existing fixtures/authentication.
5. `docs/contracts/session-recovery-gameplay-v1.ts` — generic frontend consumer contract.
6. `docs/bee-world-batch-4h-c-backend.md` — this handoff.
7. `docs/acceptance/4h-c1/validation.json` — sanitized validation/provenance record.

No migration or extra dependency is required. In particular `MarketWorkspace.cs`, `EfClassroomWorkflow.Lobby.cs`, model equations and the original tests affected by unfinished work have zero diff from main.

## Fresh validation

Release solution build passed:0 errors,91 existing restore/advisory/compiler/analyzer warnings. Committed API rebuild also passed,0 errors,28 warnings. No package reference was changed. TypeScript consumer contract passed the existing installed compiler with `--noEmit --strict --target ES2020`.

| Suite | Result |
|---|---|
| Unit |151 passed,0 failed/skipped |
| Architecture |6 passed,0 failed/skipped |
| PostgreSQL integration |160 passed,0 failed/skipped,~71s |
| Total |**317 passed** (303 existing plus14 new cases) |
| Focused C1 selection |5 unit and9 integration passed; included in317 |
| Live local API/proxy checks |**16 passed**, no frontend browser result claimed |

Coverage includes native CompetitiveMarket with and without a world binding (both null); v1/v2 for student/instructor; a new API host reading the same PostgreSQL session; later publication of policy1 leaving an existing policy2 frozen session unchanged; ShortRunMacro; unknown identifier/unsupported version with disclosure withheld; anonymous, foreign-owner/session and instructor-view escalation rejection; older JSON consumers. Existing quotation/correction, privacy, lifecycle and multiplayer regressions all remain enabled and passed.

An initial focused integration filter used the source filename as though it were the test class and selected zero tests. That invocation is not counted. The corrected method-name filter explicitly selected9 tests; the full160-case suite then ran. Private raw logs/TRX remain in `.artifacts/4h-c1-validation`; the sanitized record contains counts/provenance, not credentials or private response bodies. Full tests compiled the same patch sources before the scoped commit; the final API rebuild records its exact source revision.

## Local frontend handoff

The single local Development API was rebuilt/restarted from the feature branch and **left running** at `http://localhost:5070`, using the existing `simulation_platform` database and its16 applied migrations. No shared data reset or schema change occurred. Actual build source is `22655191a91be7fe72c66ac3a562da14f839f988`; product version `1.0.0+22655191a91be7fe72c66ac3a562da14f839f988`; assembly SHA256 `2459963FCA21E5D7BFAEA860A5D8EC8458A2E871125D1732CDD82766DF26A388`; PID24084 at verification. A reporting-only child commit does not change this production tree. Main remains295afb0 until a separate integration decision.

Existing private instructor/buyer/seller credentials were used for normal login. All three retrieved authoritative v2 metadata from the existing authorized session; buyer/seller specialized v2 workspaces still returned200. Real Vite5173 `/api` proxy to5070 returned the new recovery field. Anonymous recovery401, student instructor-view403 and foreign legacy session404 remained enforced. `/health/ready` is Healthy. No quotations, corrections or session progression were submitted by these live checks.

Frontend configuration stays `API_PROXY_TARGET=http://localhost:5070`, `VITE_API_ORIGIN` unset/empty for the existing same-origin `/api` and `/hubs` proxy. Credentials remain in the same private Windows user settings described by the earlier handoff; none are included here. Fetch the generic state with the normal bearer token and inspect `gameplay` before choosing an economic endpoint. Restarting the API resets transient presence, recovered through existing epoch/snapshot behavior; no protocol change was made.

This batch stops at the backend contract patch. No frontend routing implementation, browser acceptance, legacy workspace broadening, active-classroom deletion change, scoring or new economic mechanic is included. Existing dependency advisories and the previously documented deployment/classroom-capacity conditions remain separate work.
