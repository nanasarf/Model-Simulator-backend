# Paired Quotation Laboratory HTTP integration v1

Batch 4A backend handoff, 2026-11-21. Machine-readable [TypeScript contracts](contracts/paired-quotation-v1.ts) match the C# HTTP DTOs. This does not change `/hubs/world`, presence protocol v1, model version 1.0.0, classroom admission, or frontend source.

## Scope and approval limits

The installed experience is `Honeyville.PairedQuotation`, version 1, using `Economics.CompetitiveMarket` version `1.0.0`. Each team is an independent market with one buyer role and one seller role and one decision period. There is no classroom-wide market, equilibrium guarantee, personal account/inventory, individual settlement, production, policy/shock experiment, welfare assessment, score or leaderboard.

D3's proposed one-unit, one-confirmed-submission/no-amendment policy remains unresolved. Backend inputs retain the existing model bounds: price 0–10000 and integer quantity 1–1000. Retrying an identical request/key does not add an order. A different key represents a distinct accepted input, not a replacement/draft/approval. **Multiple distinct quotations on either side block laboratory closure/execution** with `market.lab_ambiguous_quotations`; the backend does not select a first/last winner. This is a supported-scope safety boundary, not an amendment policy. Until D3 is resolved, explain the limitation and do not offer an amendment button or repeatedly submit with fresh keys. Recovery from ambiguous accepted work needs an instructor-led new session or a separately approved revision workflow; history is not deleted. Authoring validation emits `LAB_OPPORTUNITY_POLICY_UNRESOLVED`.

## Author and launch

1. Instructor: `GET /api/v1/world/templates?modelIdentifier=Economics.CompetitiveMarket&modelVersion=1.0.0`. Returns installed compatible descriptors with complete bindings. Other model/version combinations return an empty list. Anonymous callers receive 401; students 403.
2. Instructor: `GET /api/v1/economics/competitive-market/scenario-authoring/templates`; select `HONEYVILLE_PAIRED_QUOTATION`. Copy its content, not an invented binding/hash. The existing `BASIC_MARKET` remains available.
3. Use existing `/scenario-authoring/drafts` create/edit/validate/publish commands. Content adds optional `world` and `pairedQuotationLaboratory` (default false). A lab requires the exact Honeyville template/projector/hash/schema, one period, BUYER/SELLER only, configured synthetic counts/units one, positive slopes, zero tax/subsidy/ceiling/floor, `policy:"None"`, and no shocks. Invalid combinations cannot publish.
4. Existing classroom/session creation and admission/join remain unchanged. Create teams with two learners; assign BUYER and SELLER, confirm initial readiness and start. Publication and session creation preserve/freeze the selected binding, objectives and disclosure grants. Later drafts/publications do not alter existing sessions.

Binding: `honeyville.market-foundation` / `1.0.0`, projector `Economics.CompetitiveMarket.World` / `1.0.0`, schema 1; obtain exact hash from the catalog. This is the existing board binding, not the separate presence geometry digest. No migration or historical JSON/hash rewrite is performed. New lab `gameplay` binding and role `objectives` are optional manifest additions omitted when absent. Legacy unbound scenarios continue to use their existing session/model APIs; the new workspace returns `market.lab_required` for non-opted-in scenarios.

## Observe and decide without the world

`GET /api/v1/economics/competitive-market/sessions/{sessionId}/workspace`, Student JWT, active session membership and own assigned team required. The response is private/no-store. It includes session and scenario version IDs, model/world/gameplay versions, own account/team context, current period/status/phase, assigned role/objectives, supported inputs/actions, own submissions, entitled own-side schedule, execution/release status and released aggregate results.

Objectives come from the frozen authored role, not inferred from role names or outcomes. Missing objectives are null; explicitly empty objectives remain empty. The selected template supplies explicit editable learning objectives; do not substitute those for legacy missing evidence.

`seePrivateInformation` now determines whether **new publications** grant the role's existing buyer/seller view capability. False omits the own-side schedule; true exposes the configured entire own-side synthetic schedule, not a student-specific endowment. Neither role receives the counterpart schedule. Existing frozen capability grants remain unchanged. This is not a general configurable disclosure engine.

The workspace exposes only the caller's submissions. Released results expose aggregate matching/price, not transaction rows, quote-derived welfare, counterpart valuations/costs or peer decisions. New lab student `/state` and history receive policy-filtered data as well. Owned-instructor inspection/console/replay retain their existing privileged diagnostic access to raw snapshots; their legacy welfare fields are not validated academic outputs. Never use those instructor routes as student UI data sources.

`actions[].canSubmit` reflects Running status, assigned capability and allowed phase. Validation remains authoritative; additional scenario rules can still reject a request. No world transport, avatar, facility, proximity, lease, asset availability or projector is required. React can open the same workspace from ordinary session navigation or an optional Honey Market panel.

## Submit through the existing action API

`POST /api/v1/sessions/{sessionId}/actions`, Student JWT and `Idempotency-Key` header:

```json
{
  "teamId":"11111111-1111-1111-1111-111111111111",
  "roleAssignmentId":"22222222-2222-2222-2222-222222222222",
  "actionCode":"SUBMIT_BUYER_BID",
  "payload":{"price":100,"quantity":1},
  "expectedRound":1,
  "expectedPhase":"Decision"
}
```

A seller uses their own assignment with `SUBMIT_SELLER_ASK` and, for example, `{ "price":20, "quantity":1 }`. Identity comes from JWT. Inputs are JSON numbers; price is a .NET decimal on the backend and quantity an integer. Do not send price as a quoted string, a fractional quantity, negative price, quantity zero or array/null payload. UI calculations never determine authoritative matching or prices. Result price is invariant decimal **text** for exact display; avoid calculating economic outcomes with JavaScript floats.

Invalid examples:

```json
{"price":"100","quantity":1}
{"price":-1,"quantity":1}
{"price":100,"quantity":1.5}
{"price":100,"quantity":1001}
```

`expectedRound` and `expectedPhase` are required for this opted-in experience and checked inside the existing serializable transaction. Missing context produces 422 `decision.context_required`; a stale new request 409 `decision.stale`. They remain optional for legacy commands. Matching retries preserve original period/phase identity; changed context/payload under the same key conflicts. A receipt is not permission to read a foreign session: current access is rechecked before replay.

HTTP 202 returns the existing accepted `ActionSubmission` receipt, including its ID, originating round, actor/assignment, payload and timestamp. It means recorded input, not an executed trade or approved collective decision. Preserve the key for uncertain-response retries; do not generate a new key merely because the network timed out. Recover own submission status from workspace/state/attribution. The existing HTTP boundary still requires Running status, including retry requests; while paused/completed use read-only workspace/history to confirm prior acceptance. The existing receipt Location is not a newly implemented per-receipt GET route.

## Lifecycle and release

Use existing phases and controls: Briefing → Decision → Locked → instructor per-team execute enters Simulation → Results after every team executes → Reflection → Completed. The scenario has one period; it cannot silently start a second. Initial session readiness and current-period readiness are different existing commands.

`PUT /api/v1/sessions/{id}/rounds/current/readiness` uses `{ "ready":true }`. Instructor `/commands/advance-phase` uses the existing target-phase contract. Both quotation sides must exist before laboratory closure/execution; no silent synthetic fallback. Role/account withdrawal invalidating accepted work blocks execution for review. No default timed race or late-work penalty is introduced.

Instructor: `POST /api/v1/sessions/{id}/rounds/current/execute` with `{teamId,executionId}`. Ownership, session/team scope, Running status and phase are checked through the existing command transaction. Paused execution is rejected. Duplicate execution remains protected by the existing execution store. Numeric response/event metrics for the opted-in laboratory contain price/quantity only; durable model snapshots are unchanged.

| Field | Interpretation |
|---|---|
| `decisionStatus:not-started/observing` | Draft/Briefing; no accepted result implied |
| `decisionStatus:decision-period-open` | Decision and no own accepted work |
| `decisionStatus:decision-submitted` | Own work recorded, no trade implied |
| `decisionStatus:awaiting-instructor-execution` | Locked/Simulation; this team's execution not complete |
| `executionStatus:executed`, `releaseStatus:awaiting-release` | This team executed but session outcomes not released; no numeric result returned |
| `releaseStatus:current-period-released` | Released result explicitly belongs to `decisionPeriod` |
| `releaseStatus:previous-period-results` | Result origin differs from current period; never relabel it as current. The one-period lab does not advance to this case |
| `releaseStatus:no-result` | No permitted result selected; not a zero-price outcome |
| `decisionStatus:reflection/completed/paused` | Actual lifecycle condition, separate from the originating result period |

Release selection uses existing durable `RoundPhaseChanged` Results/Discussion events. Lab workflows prevent early manual Results release. Current results remain visible in Reflection and Completed; new snapshots are not disclosed merely because a team executed. Student history withholds execution metrics until release. The workspace, generic student recovery and world bootstrap use shared released-source selection. Legacy selection remains compatible while recorded release evidence additionally retains Reflection results.

`releasedResult.period` is the originating model/snapshot period, checked for consistency. `matchStatus:"no-trade"` has `quantityExchanged:0` and `price:null`: the model's numeric zero sentinel is not free nectar. A valid matched zero-price pair, if both quotes are zero, is distinct: `matchStatus:"matched"`, price `"0"`. The price statistic is the implemented unweighted mean of pair prices; the single-pair case is the midpoint. Unmatched quantities mean unfilled orders, not proven economy-wide shortages or inventories.

## Refresh and failure handling

Continue using `/hubs/sessions` `SessionStateChanged` as harmless invalidation, followed by authorized workspace/state/bootstrap HTTP reads. Refresh after submission, phase/readiness changes, execution, reconnect, role/access changes and relevant invalidation. Coalesce requests and discard stale responses when changing sessions. Do not invent economic delta sequencing from world content hashes; presence epochs/revisions are unrelated.

`GET /api/v1/sessions/{id}/world/bootstrap` retains the existing shape. For lab bindings the deterministic market board adds `decisionPeriod`, optional `resultPeriod` and `periodStatus` indicators, alongside existing source `round` and released price/quantity/unmatched-order indicators. Before any result, source `round` may be zero while `decisionPeriod` is one. No historical cues are replayed. When quantity is zero, treat board price zero as the model's no-trade sentinel; use workspace match status for accessible interpretation. Projector failures must not disable the ordinary decision workspace.

| HTTP | Representative `ProblemDetails.title` |
|---|---|
| 401 / 403 | Authentication / wrong platform role |
| 404 | `session.not_found` for foreign membership/team/session or ownership; `assignment.not_found` for missing active assignment |
| 409 | `decision.stale`, `idempotency.conflict`, `round.already_executed`, `concurrency.conflict`, `persistence.duplicate` |
| 422 | `capability.denied`, `action.phase_denied`, `session.not_running`, `decision.context_required`, `market.order_invalid`, `market.quotes_required`, `market.lab_ambiguous_quotations`, `market.participant_changed`, `round.not_ready`, `round.not_executed`, `market.lab_required`, `market.lab_incompatible`, `scenario.validation_failed`, `scenario.gameplay_unavailable`, `market.result_inconsistent` |
| 503 bootstrap only | `projection-unavailable` status in existing bootstrap envelope |

Do not display unsupported welfare or personal-performance numbers, infer authorship from submission ownership, expose another team's state, or reconstruct hidden transaction rows. D3, individual recommendations/assessment, mathematical welfare/policy repairs, multi-order allocation rules, live browser acceptance and classroom load remain separate review/validation work.
