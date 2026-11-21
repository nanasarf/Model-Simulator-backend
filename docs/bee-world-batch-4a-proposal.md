# Bee World Batch 4A revised implementation proposal

Status: **proposed, not implemented, awaiting product-owner and academic review**, 2026-11-20. Governing requirements: [educational foundations](model-simulator-educational-foundations.md). Academic scope and approval decisions: [Nectar Market scenario design](honeyville-nectar-market-scenario-design.md), especially D1–D8. This document does not authorize a coding batch.

Implementation update, 2026-11-21: the subsequent bounded directive authorized backend integration only. See the [Batch 4A delivery](bee-world-batch-4a.md) and [HTTP handoff](bee-world-paired-quotation-v1.md) for actual implementation, validation and D1–D8 disposition. The fixed-one-unit/first-confirmed policy proposed here is not silently adopted: D3 remains unresolved. This document preserves the earlier proposal, not an assertion that every proposed feature was approved or implemented.

## 1. Readiness conclusion

The backend already provides versioned models, scenario publication/frozen manifests, classroom/session joining, roles, accepted submissions, instructor execution, team snapshots, released world bootstrap, submitting-account attribution and multiplayer presence. Preserve these components. They do not yet establish a complete academically validated competitive-market classroom experience.

The smallest practical end-to-end candidate is a **single-round, two-role quotation exercise in each independent team market**. Students predict matching and the implemented pair midpoint, submit one controlled quote each through accessible forms, and interpret released price/quantity/unmatched-order results. It does not promise personal transactions, equilibrium convergence, valid welfare measurement or evaluated reasoning. If the product owner requires those broader objectives in the first experience, a separately versioned model-design/validation effort must precede it; do not compensate with fabricated gameplay.

## 2. Alignment review and conflicts

| Material reviewed | Finding | Disposition |
|---|---|---|
| Architecture proposal §5 interaction shape, §7 authorization, §8 trusted proximity, §9 world-context requirement, §13 walkthrough | Proposed facility proximity/epoch/context could make academic opportunity depend on movement | Superseded. Essential action authorization is independent of avatar position/presence/assets. Conventional forms and world panels use the same academic command boundary |
| Architecture proposal market projection examples and future stock/inventory language | Broad examples can suggest stock ownership unsupported by current model | Only source-backed released fields may be shown; no persistent inventory or individual profit interpretation |
| Architecture proposal assessment §§15–16 | Already separates team outcomes and individual evidence, with optional validated later ranking | Retain; strengthen prerequisite of educational fairness and reviewed, model-specific evidence. No scores or ranking in 4A |
| Backend audit §5 and §10 | Documents academic accounting risks, unlinked individual outcomes and macro analytics attribution risks | Confirmed by source review for the market and retained as blockers/limitations; do not relabel existing analytics as personal academic grades |
| Batch 1 | Honest read-only attribution; optional binding; acknowledges Reflection release limit and no authoring integration | Preserve runtime. Carry binding authoring, visibility and evidence limitations into the proposed scope |
| Batch 2 | Visiting buildings does not execute economic actions; unbound world is informational | Aligned. Essential academic access must also work without the world; do not convert the interaction prompt into a permission requirement |
| Batch 3A and presence v1 | Movement is transient, bounded and separate from outcomes; later proximity notes anticipated action gates | Preserve implemented integrity/recovery. Supersede economic-gating interpretation in documentation only; no movement protocol change |
| Adjacent frontend Batch 3B report | Presence/geometry integration delivered; live two-student acceptance explicitly pending | Preserve implementation. Movement observer/lease state must never gate future academic forms; live compatibility and load are still rollout evidence gaps |
| Open-source research | Engine, map, lifecycle and synchronization patterns are engineering references, not an academic allocation policy | Retain findings and licensing evidence. Adoption does not authorize reflex-based trading or model changes |

No current market endpoint reads avatar position. The main proximity conflict is a **proposal conflict**, not a demonstrated reason to remove existing movement validation. No personal-wallet implementation or new leaderboard was found in the inspected market/world paths. Existing macro analytics concerns remain a separate remediation review, not permission to modify unrelated working APIs here.

## 3. Preserved contracts and proposed changes

Reuse `ISimulationModel`, existing model registry/versioning, `ScenarioManifest.World`, `IWorldProjectorRegistry`, `SessionReadAccess`, `SubmitActionHandler`, `ExecuteRoundHandler`, workflow readiness/phases, snapshot persistence and transactional outbox. Do not introduce a second execution engine, multiplayer server, economy or scenario/session table.

### 3.1 Scenario authoring and binding

Proposed: extend the existing market draft/publish path with an optional, allowlisted world binding and an explicit versioned educational scenario policy. The current market authoring `Manifest` does not supply `World`; generic manual publication can, and sessions already freeze it. Validate binding against the selected model/projector/template at publication without making projector availability a prerequisite for ordinary economic decisions.

Do not enable bindings or policies by rewriting published scenario JSON, hashes or frozen session manifests. Existing unbound and legacy scenarios remain valid. Additive absent/null fields must preserve legacy serialization/semantics. Role learning objectives and declared information policy must survive publication if the revised scenario relies on them; current `SeePrivateInformation` and role objectives do not provide that guarantee.

### 3.2 Academic commands independent of the world

Keep `POST /api/v1/sessions/{id}/actions` as the canonical submission route. A market panel invokes the same contract as the session workspace. No new `/world/interactions` submission endpoint is needed for this slice. No presence lease, player ID, world epoch, transform, facility proximity or asset version is required to submit an essential decision.

Proposed opt-in scenario validation fixes quantity to one and limits each role to one accepted bid/ask per round. Reuse the existing count-rule mechanism where suitable; it counts by assignment/action/round and defaults to unrestricted when the manifest has no rules. Payload constraints require an actual bounded, allowlisted backend validator; `ActionManifest.Constraints` is currently metadata rather than generic payload enforcement. Define/version its supported shape during approval, not arbitrary executable expressions. A UI fixed quantity is insufficient.

The proposed single-confirmed-submission rule requires D3 approval. Drafts and revisions are not currently captured. Do not quietly implement “latest wins,” first-arrival rationing, or claim a team approval. The two-role slice has no contested same-side allocation. A multi-order model requires a separate academically defensible, reproducible tie/rationing policy before rollout; merely ordering requests by timestamp would violate the default fairness standard.

Extract/reuse membership, team/assignment, Running status, frozen action, capability, phase and scenario-policy validation at a common authorized application boundary, so alternative transports cannot bypass it. Current HTTP membership/status prechecks occur before the handler transaction; the restored runtime session lacks a status field. Plan a small transactional guard using existing persistence rather than replacing the domain/session infrastructure. The execute endpoint also needs an explicit owned-session/team/Running check at the execution boundary; phase alone is not a full pause policy. Preserve existing ownership conventions.

Proposed additive expected-round/phase context should reject stale new-scenario submissions rather than silently accepting them into a later period. Current `SubmitActionRequest`/command lack that context. Carry it through command validation and idempotency equivalence consistently; define retry behavior before coding. A matching retry of a prior committed submission returns that receipt only after current read access, while changed request/key use conflicts. A valid retry must not create a second order, and opening the same academic form from a building must not change its economic identity. Do not require unrelated world revision equality.

### 3.3 Lifecycle and release policy

Reuse Briefing → Decision → Locked → Simulation → Results → Reflection → Completed for the first round. Decision readiness is separate from initial session readiness. Require the two declared role decisions and appropriate readiness before closure/execution, preventing unnoticed synthetic fallback. Account for participant withdrawal/technical failure explicitly; do not let a removed role silently turn the exercise into a fallback-agent experiment.

The existing executor runs one team at a time and transitions the session to Results only after all teams complete. It must remain safe against duplicate execution, paused sessions, wrong-session teams and closure/submission races. No automatic deadline or instructor bypass that penalizes slow technical participation is proposed.

Proposed shared release selection keeps a round available after legitimate Results release into Reflection/Completed and the next round, without exposing newly calculated inputs/results early. Current student recovery/bootstrap use Results/Discussion as the current-round gate, and can show initialization or older data in Reflection. Review and test the permitted phase graph and source selection before implementation. If a future scenario allows unusual phase transitions, use explicit release evidence rather than assuming a phase name proves publication.

Decide post-round transaction/quote disclosure under D4. Current `GenerateVisibleStateAsync` returns full `lastResult` for all entitled model viewers, even without buyer/seller info capabilities. World projection already allowlists only four result indicators plus round. An initial explicit open-after-results discussion can reuse that behavior if approved; role-specific confidentiality needs a separately tested redacted backend view across all APIs. Do not leak raw transaction data through session-wide SignalR.

### 3.4 Interpretation and evidence

Label aggregate price according to the implemented rule, use “unmatched order quantity,” and show “no trade” when transaction quantity is zero. Do not advertise validated welfare, personal profits, true shortages, employment, inflation, inventory ownership or policy effects. Suppress unvalidated welfare claims from the initial educational presentation; raw legacy inspector values remain version-labeled diagnostics, not endorsed teaching metrics.

Keep accepted-submission attribution and its explicit evidence limits. No `IModelPerformanceEvaluator` implementation, recommendation persistence, scores, leaderboard, grading endpoint or counterfactual service belongs in 4A. Reasoning/predictions for BUYER/SELLER can initially use declared instructor worksheets/discussion; do not pretend those are captured platform evidence. A later recommendation batch needs immutable decision-time information/objectives and separate reviewable rubrics.

## 4. Existing APIs and proposed API surface

| Existing route under `/api/v1` | Reuse / proposed change |
|---|---|
| `/economics/competitive-market/scenario-authoring/templates`, `/drafts/...` | Extend existing draft validation/publication for optional compatible binding and approved educational policy; no new authoring subsystem |
| `/sessions/{id}/state` | Accessible observe/decision state; align released-source policy and accurate availability, never require presence |
| `POST /sessions/{id}/actions` | Existing envelope and idempotency; proposed optional expected round/phase for new opt-in scenarios and enforced feasible set |
| `PUT /sessions/{id}/rounds/current/readiness` | Reuse, documenting any-work current behavior and validating the slice's required decisions |
| `/sessions/{id}/commands/start`, `/pause`, `/resume`, `/advance-phase` | Existing instructor controls; no new world economy commands |
| `POST /sessions/{id}/rounds/current/execute` | Existing per-team command; strengthen status/team/closure boundary under explicit tests |
| `/sessions/{id}/world/bootstrap` | Existing read-only board; match release selection, fail independently of academic actions |
| `/sessions/{id}/decisions/me`, `/decisions` | Existing private own / owned-instructor attribution; no unsupported execution/fill inference |
| `/economics/competitive-market/sessions/{id}/console`, `/replay` | Existing instructor diagnostic/history views; no promise of event-sourced re-execution |

These are proposed extensions, not new available fields/endpoints. Freeze exact request/response changes and generated TypeScript/OpenAPI handoff during approval. Existing `202` is submission acceptance; neither the receipt nor a matching team result proves an individual's trade fill. No new SignalR economic command/event is required: use existing harmless invalidation and authorized HTTP recovery. Preserve `/hubs/world` presence v1 unchanged.

## 5. Database and versioning plan

The candidate first slice should use existing manifest JSON, submissions, snapshots, events, executions, readiness and outbox tables. **No database migration is currently justified for this proposal's minimal slice.** Proposed optional policy/disclosure/objective metadata lives in the existing draft and frozen manifest/presentation contracts with explicit versioning and backward-compatible serialization. Confirm exact representation in review; this is not permission to insert arbitrary fields that existing handlers ignore.

No world movement frame, personal wallet, evaluation run or recommendation table is proposed. An immutable execution-input set remains useful future evidence, but is not silently inferred from existing snapshots or needed to claim individual settlement. If approval expands scope to recommendations, reviewed releases or cross-round decision revisions, return with a separate schema proposal instead of hiding migrations inside 4A.

Mathematically corrected surplus, policy, shock or allocation behavior requires a separately validated model version. Retain the old model/version for existing frozen sessions. Material tie-order changes must be compatibility reviewed and scoped, not a blanket sorting change presented as a harmless refactor. The two-order slice avoids same-side ties; general determinism and replay remain prerequisites for expanding beyond it.

## 6. Proposed implementation sequence and acceptance gates

| Step | Dependency / deliverable | Acceptance gate |
|---|---|---|
| 4A.0 academic/product review | Approve D1–D8, reference calculations, role opportunities, disclosure, non-spatial path and single-confirmed-submission tradeoff | Written approval; if full equilibrium/welfare required, defer coding and commission versioned model work |
| 4A.1 scenario binding and feasible set | Existing authoring → validate → publish → freeze; opt-in two-role/one-round policy; enforce count/quantity and complete role inputs | Legacy unbound manifests unchanged; compatible binding round-trips; unknown policies fail closed; no duplicate/multiple-key advantage; no hidden fallback |
| 4A.2 command/lifecycle correctness | Shared transactional authorization and stale-round handling; instructor execution scope; reviewed continuing release policy | Pause/remove/revoke/close races safe; execution exactly once per team/round; all teams finish before Results; Reflection/Completed keep only legitimately released outcomes |
| 4A.3 accessible end-to-end handoff | Approve frontend fields/labels; session and optional world forms share the canonical HTTP command; text interpretation | Entire observe→submit→execute→reflect path works with no Phaser/presence and with a world panel; no game-speed advantage or private-data leak |
| 4A.4 classroom acceptance | Full regression suite, real authorized two-student/browser smoke and realistic 20–30-user operations | Published results distinguish backend, browser fixtures and live network evidence; no unvalidated academic claims or capacity promises |

These are reviewable substeps of the proposed slice, not authorization to start them. The smallest initial coding change **after approval** is 4A.1's optional authoring binding/policy serialization and validation, with focused tests. It is not by itself a complete educational experience; the practical vertical slice requires 4A.1–4A.3 plus acceptance. Do not declare a bound market board alone to be model-driven gameplay.

Future authorized tests should cover: model reference equations and policy exclusions; controlled q=1 and finite count; retry with identical/changed keys; concurrent submissions and closure; stale round; role and team isolation; paused instructor execution; missed input handling; ordered input behavior when expanded; Results→Reflection→Completed disclosure; private valuations across state/bootstrap/history/export; optional/unavailable world not blocking academic access; prediction evidence limits; no movement-derived academic permission; and legacy frozen scenario behavior. Reuse the full build/unit/architecture/PostgreSQL suite and frontend integration coverage when code is eventually authorized.

## 7. Frontend team handoff and open risks

The agreed foundation is knowledge over gaming ability, mathematically calculated outcomes, explicit scenario assumptions, structured equitable decisions, backend-enforced information policy, separate evaluation and no compulsory movement for essential work. Source-verified roles/actions and exact current visibility are in the [scenario specification](honeyville-nectar-market-scenario-design.md). Proposed constraints and additive request fields are pending approval, not ready-to-consume implemented contracts.

Implement academic forms in React/session UI with an optional Honey Market entry point. Preserve the existing world exit and movement behavior. Role capability and lifecycle authorize actions; presence status/control/geometry never do. Provide textual outcomes and non-spatial access to the same information. No market visit auto-submits; no inactive institution gains invented controls. Do not label accepted work as an individual fill or quality judgment. Public player presence remains separate from private decisions and role details.

Remaining academic risks are invalid welfare interpretation, submitted-quote/true-preference confusion, uncontrolled fallback, weak order opportunity policy, undefined ties and shock semantics. Technical risks are inconsistent release selection, pretransaction status/membership checks, lack of expected-round context, binding/objective/disclosure propagation, live integration gaps and unmeasured classroom database/network load. Broader recommendation/evaluator/counterfactual work is deferred until sufficient evidence and reviewed mathematics exist.

## 8. Documentation-only verification

This assessment reads source and existing reports; it does not execute new economic cases or claim a newly passed runtime suite. Existing model tests establish limited implementation properties, not academic correctness. Previous batch test counts remain historical evidence. No runtime, frontend, test, dependency, database or unrelated lobby file is modified. New Markdown files and narrowly targeted documentation supersession notes are the complete authorized change scope. Batch 4A must wait for review and approval.

Documentation checks completed: relative file links in all three new documents resolve in the current workspace, `git diff --check` reports no whitespace errors, and the change inventory matches the documentation-only scope. Existing Git LF/CRLF notices remain. The three pre-existing lobby-related files are unchanged by this task. Runtime suites were not rerun for prose-only changes.
