# Honeyville Nectar Market scenario design

Status: initial academic specification for review, 2026-11-20. **Not an implemented scenario or approval to implement Batch 4A.** The [educational foundations](model-simulator-educational-foundations.md) govern this design. The [revised implementation proposal](bee-world-batch-4a-proposal.md) separates the smallest useful slice from the broader competitive-market learning goals.

Central question: **How do decentralized decisions by economic agents determine prices, quantities, resource allocation and economic welfare?** The current implementation supports an introductory investigation of submitted order schedules and a particular bilateral matching rule. It does not yet justify every part of that broader question, especially welfare, individual incentives and market equilibrium claims.

Implementation update, 2026-11-21: the [constrained Batch 4A backend report](bee-world-batch-4a.md) records the subsequently authorized integration and D1–D8 mapping. D3's fixed-one-unit/single-confirmed/no-amendment proposal remains unresolved; native inputs are retained and ambiguous multi-quote lab execution is blocked. The historical capabilities and proposed mechanics below remain dated design evidence; the report describes current code and excludes unapproved semantics.

## 1. Source evidence and scope

Verified against the backend working tree on 2026-11-20, including the existing unrelated lobby edits; no runtime file was changed by this assessment. Paths below are authoritative evidence, not claims of newly executed model tests.

| Source | Verified responsibility |
|---|---|
| [CompetitiveMarketModel.cs](../src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/CompetitiveMarketModel.cs) | Initialization, action validation, pair matching, result formulas, visible-state projection |
| [CompetitiveMarketTypes.cs](../src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/CompetitiveMarketTypes.cs) | Configuration defaults, action/capability constants, state, prediction and result records |
| [CompetitiveMarketAuthoring.cs](../src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/CompetitiveMarketAuthoring.cs) | Roles, template, validation, no-action preview and published manifest |
| [CompetitiveMarketGameplay.cs](../src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/CompetitiveMarketGameplay.cs) | Owned-instructor console/replay views of latest team snapshots and history |
| [SubmitAction.cs](../src/SimulationPlatform.Application/Actions/SubmitAction.cs) | Account-scoped idempotency, role/capability/phase/rule checks, accepted submissions |
| [ExecuteRound.cs](../src/SimulationPlatform.Application/Runtime/ExecuteRound.cs) | Per-team execution, reduction to code/payload, snapshots and all-team Results transition |
| [EfRuntimeStore.cs](../src/SimulationPlatform.Infrastructure/Persistence/EfRuntimeStore.cs) | Per-team inputs, snapshot storage, submission counts; currently unordered action retrieval |
| [EfClassroomWorkflow.cs](../src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.cs) | Frozen manifests, team roles, start/readiness, phase progression and student recovery |
| [EfWorldBootstrapReader.cs](../src/SimulationPlatform.Infrastructure/Persistence/EfWorldBootstrapReader.cs) and [world projector](../src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/World/CompetitiveMarketWorldProjector.cs) | Released-source selection and allowlisted market board |
| [CompetitiveMarketTests.cs](../tests/Tests.Unit/CompetitiveMarketTests.cs) | Existing determinism/basic positive-surplus and capability-filtered initial-information tests; not a complete academic validation suite |

The adjacent frontend [Batch 3B report](../../ModelSimulator-frontend/Model-Simulator-frontend/docs/bee-world-batch-3b.md) records implemented multiplayer UI integration. Its real two-student backend/browser acceptance remains explicitly pending; simulated browser peers and backend WebSocket tests are separate evidence. No frontend source is changed here.

## 2. Verified existing capabilities

Identifier/version: `Economics.CompetitiveMarket` / `1.0.0`. Execution is **per session, team and round**. Each team has its own initialized market state; buyers on one team do not trade with sellers on another. Session-wide social presence does not combine these independent markets.

| Capability | Actual behavior and limit |
|---|---|
| Orders | Accepted buyer bids and seller asks with price and quantity; no individual settlement IDs |
| Prediction | An accepted `MarketPrediction` action can retain text, including an explanation; it does not affect clearing or produce an assessment |
| Role information | Buyer/seller view capabilities expose the entire configured buyer/seller array respectively, not a student-specific endowment |
| Roles | Market authoring maps BUYER, SELLER and optional GOVERNMENT; each enabled role has minimum/maximum one per team |
| Scenario/lifecycle | Versioned publication, frozen session manifest, instructor start/pause/resume/phase commands, per-student readiness |
| Shocks | Four scheduled demand/supply shift names with intensity; applied only to synthetic fallback orders on an unsubmitting side in that round |
| Policies | Configuration has ceiling, floor, tax and subsidy fields; these are not participant policy commands and need academic validation |
| Results | Aggregate price/quantity/unmatched quantities and several computed welfare fields; field existence does not establish validity |
| World board | Released round, price, quantity exchanged, unmatched demand and unmatched supply only; no raw transaction projection or welfare indicator |
| Attribution | Submitting account, assignment/role where verifiable, round/phase/time and explicit evidence gaps; not authorship or fill ownership |

`CompetitiveMarketRole.SeePrivateInformation` is currently not consulted when the authoring service creates role capabilities: it grants each enabled role its mapped view capability. Role-specific `Objectives` are not preserved in the published manifest's presentation, although global learning objectives/prompts/assessment dimensions are. `MARKET_VIEW_GOVERNMENT_INFO` has no distinct view branch in the model. These are important authoring/disclosure gaps, not implemented privacy controls or individualized assessment policies.

The default template enables all three roles, including GOVERNMENT as a predictor/observer, not a policymaker. Two-role teams require explicitly disabling that role in authoring. Current assignment replacement revokes an individual's previous active roles; do not assume students hold simultaneous independent roles.

Authoring preview executes with no participant actions, so it demonstrates synthetic fallback rounds rather than the proposed human quotation workflow. Its output is not validation of submitted-order incentives, confidentiality or multi-participant classroom behavior.

## 3. Existing mathematical mechanism

The following describes the code, not an endorsement of its academic interpretation. Prices use decimal model-price units per abstract traded unit; quantities are positive integers. Calling a unit “nectar” is a scenario label. There is no modeled currency balance or physical stock account. Intercepts/slopes have no separately documented dimensional contract.

For configuration demand intercept `A`, demand slope `B`, supply intercept `C`, supply slope `D`, initialization creates synthetic schedules:

```text
buyer i:  v_i = max(1, A/B - 2i), quantity = max(1, UnitsPerBuyer)
seller j: c_j = max(0, C/D + 2j), quantity = max(1, UnitsPerSeller)
```

There are `max(1,BuyerCount)` and `max(1,SellerCount)` synthetic entries. Defaults are A=120, C=20, B=D=1; ten entries per side; one unit per buyer and two per seller; four configured rounds. Slopes must be positive in market authoring validation. These formulas generate discrete schedules; the engine does **not** directly solve `Qd=A-BP` and `Qs=C+DP`. Do not present those named linear equations as the executed algorithm. The seed is supplied by the runtime but not used by this model's current calculation. Runtime round limits come from the manifest; the configuration's `MaximumRounds` is not enforced by the model execution method.

Submitted orders accept `0 ≤ price ≤ 10000` and integer `1 ≤ quantity ≤ 1000`. They are not checked against a particular synthetic valuation, cost, quantity endowment, wallet or participant budget. Prediction validation only attempts deserialization into its record; meaningful text, non-null fields and reasoned economic content are not comprehensively validated.

If **any** buyer orders exist, they replace the entire configured synthetic buyer schedule for that execution; otherwise all synthetic buyers are used. The seller side behaves analogously. Fallback is implicit, not a declared abstention mechanic. It must be disclosed or prevented in a controlled classroom scenario.

For round r, demand shifts sum signed `5 × intensity` for matching scheduled shocks; supply shifts use the same magnitude. Fallback buyer prices become `v_i + demandShift`; fallback seller prices become `c_j - supplyShift`. Student quotes are not shifted. These are per-round fallback adjustments, not persistent modifications to stored schedules. Shock names therefore do not prove that a round with two submitted sides experiences a changed demand/supply curve.

Buyer orders sort descending by quote b; seller orders sort ascending by quote a. For each current pair:

```text
effectiveAsk = a + UnitTax - UnitSubsidy
if b < effectiveAsk: stop matching
q = min(remainingBuyerQuantity, remainingSellerQuantity)
p = (b + effectiveAsk)/2
if Policy=PriceCeiling and ceiling>0: p = min(p,ceiling)
if Policy=PriceFloor   and floor>0:   p = max(p,floor)
record transaction (b,a,p,q); consume q on both sides
```

Tax/subsidy amounts enter `effectiveAsk` regardless of the selected policy enum. There is no common uniform clearing price: each pair has its own adjusted midpoint. Aggregate price is the **unweighted arithmetic mean of transaction prices**, not a marginal equilibrium price or quantity-weighted mean. No transactions produces price zero as a sentinel, not evidence of free nectar. Unmatched demand/supply are residual submitted/fallback order quantities, not automatically economic shortage or excess supply at a common controlled price.

Equal-price ordering relies on stable sorting of input lists, but `EfRuntimeStore.GetRoundActionsAsync` has no `OrderBy`. End-to-end ordering is not guaranteed. The runtime strips submission/user/role IDs before passing `RoundAction(code,payload)` to the model. The resulting transactions have no participant/order IDs.

The recorded quantities called welfare are:

```text
CS = Σ(b-p)q                 PS = Σ(p-a)q
TotalSurplus = CS+PS         GovernmentRevenue = UnitTax × totalQuantity
potential = Σ residual max(0,b)q - Σ residual max(0,a)q
DeadweightLoss = UnrealizedGainsFromTrade = max(0,potential-TotalSurplus)
TaxWedge = UnitTax+UnitSubsidy
```

Submitted quotes stand in for the recorded `BuyerValuation`/`SellerCost`; independent true reservation values are not linked to those orders. The causal explanation's marginal-price description does not match the aggregate unweighted mean calculation. These fields cannot be presented as validated welfare, personal profit or a general competitive equilibrium merely because the DTO names suggest those interpretations.

## 4. Mathematical questions and academic readiness gates

The examples below are direct source-arithmetic checks, not new executed automated tests. They should become reviewed reference cases in a separately approved model-validation change.

| Question | Concrete issue | Required disposition |
|---|---|---|
| Quotes versus economic preferences | A buyer can quote any allowed price independent of initialized valuation; calculated CS uses that quote | Define whether the teaching model is a reported-order exercise or a strategic-agent model with independent preferences |
| Price interpretation | Transactions `(p=60,q=1)` and `(p=50,q=3)` yield reported price 55, not weighted 52.5 | Label the actual statistic; decide and version any different pricing mechanism |
| Control feasibility | b=100,a=20,q=1, ceiling=10 records a sale below ask; floor=150 records a sale above bid | Validate rationing/participation rules before teaching price-control effects |
| Tax/subsidy accounting | With tax=10, b=100,a=20: p=65; reported CS=35, PS=45, revenue=10 | Specify gross/net buyer and seller payments and a consistent resource/transfer accounting identity; subsidy spending is not modeled separately |
| Feasible welfare benchmark | b=100,q=2 and a=20,q=1 trade one unit at 60; CS+PS=80; residual potential=100; reported DWL=20 | No remaining seller unit exists, so the code's residual expression does not establish 20 of feasible unrealized gains. Defer welfare claims pending a valid benchmark |
| Shocks and policy type | Shifts affect fallback only; tax/subsidy amounts act even under Policy=None | Define compatibility validation and accurate classroom descriptions |
| Ties and rationing | Input enumeration is unspecified; no academically declared tie policy or participant-linked fills | Adopt an equitable, reproducible rule before a multi-order shared-market scenario; do not simply sort by arrival time |
| Repeated orders | Default published market manifest has no rules; distinct keys can add multiple orders per role | Approve a finite opportunity policy; test concurrent enforcement and explicit revision semantics |
| Confidentiality and reflection | All authorized model views include full `lastResult`; current-round snapshots are selected only in Results/Discussion | Review post-round disclosure and fix consistent Reflection availability before claiming an observe-reflect cycle |

No change to equations, model version or tests is made here. Recommended classification: **reuse** v1.0.0 only for a narrowly labeled quotation/matching exercise; **extend under a separately reviewed model version** for validated welfare/control/shock/agent accounting; **introduce a separate model** for continuous exchange, personal settlement or spatial production if academically needed; otherwise **defer** those objectives. Do not retrofit a universal wallet onto this model.

## 5. Proposed smallest academic vertical slice — pending approval

Working title: **Nectar Market paired quotation laboratory**. This is an introductory step toward the broader competitive-market scenario, not a complete equilibrium or welfare course. Use two students per independent team market: one BUYER order analyst and one SELLER order analyst. For 20–30 students this yields 10–15 parallel markets, not one market containing 20–30 independent traders. Optional three-person teams need a separately approved GOVERNMENT predictor opportunity; the initial slice omits it rather than assigning an unsupported policy power.

Proposed configuration: one round, one synthetic entry per side, quantities one, positive slopes, no policies, taxes/subsidies zero, no scheduled shocks. Both human sides must submit; the synthetic fallback must not silently determine the exercise. Proposed feasible set: one confirmed bid or ask per assigned role in the period, quantity fixed to one, price in the existing 0–10000 range. This tighter quantity/count policy is **not enforced by the current default market template** and needs approved backend validation before rollout. An existing count rule can restrict repeat submissions but payload quantity is not currently a rule fact; form disabling or `ActionManifest.Constraints` metadata alone is not enforcement.

Learning objectives for this slice: distinguish a submitted quote from an underlying preference; predict whether b≥a; calculate the pair midpoint when a match exists; interpret no-trade and unmatched-order quantities; explain what this simplified mechanism omits. Compare differing independent team experiments with stated inputs, without rankings. Welfare maximization, elasticity, personal profit maximization and competitive-equilibrium efficiency are excluded from the initial assessed claims.

Students observe their assigned information and the published mechanism, analyze independently, formulate a prediction and discuss their role decision, explicitly confirm submission, then mark period readiness. The instructor closes only after equitable opportunity, executes each team and discusses results. BUYER/SELLER do not currently receive prediction capabilities from market authoring; use an instructor worksheet/discussion for initial reasoning evidence, clearly outside platform attribution, unless a separately approved recommendation feature is added later. Do not imply that the platform captures that external evidence.

The first-commit policy is an initial scope tradeoff, not a speed competition: counterpart current-round quotes are not exposed, no economic allocation occurs on submission, there is one entitlement per role and no timed race. Product approval must explicitly accept the lack of revisions or select a separately designed, auditable draft/finalization mechanism. If technical difficulties prevent an equitable confirmed submission, the instructor pauses/holds the period rather than substituting a synthetic agent or grading the failure. No deadline-based ranking is proposed.

## 6. Roles and existing action contracts

All are existing **Student** HTTP actions under `POST /api/v1/sessions/{sessionId}/actions`, with an `Idempotency-Key` header and envelope `{teamId,roleAssignmentId,actionCode,payload}`. Identity comes from JWT, never the body. No facility ID, position, player ID, presence lease or movement epoch is required.

| Role | Code / capability | Existing payload | Initial slice |
|---|---|---|---|
| BUYER | `SUBMIT_BUYER_BID` / `MARKET_SUBMIT_BID` | `{ "price": 100, "quantity": 1 }` | One controlled quote, no asserted personal purchase |
| SELLER | `SUBMIT_SELLER_ASK` / `MARKET_SUBMIT_ASK` | `{ "price": 20, "quantity": 1 }` | One controlled quote, no asserted personal stock sale |
| GOVERNMENT | `SUBMIT_MARKET_PREDICTION` / `MARKET_SUBMIT_PREDICTION` | `{ "price":"...", "quantity":"...", "shortageSurplus":"...", "welfare":"...", "explanation":"..." }` | Deferred optional predictor; these are strings, not numerical forecasts or policy instructions |

Accepted HTTP 202 means a submission was recorded, not that a trade executed. Current recovery labels accepted rows `Submitted`; it has no draft/approval/final-team-vote lifecycle. A team market's role orders are model inputs, not proof of an approved collective decision. Existing submitting-account history is the truthful attribution boundary. Execution-input membership and per-student fills must not be inferred from a matching team/round or price.

## 7. Information visibility and lifecycle

| Audience/path | Verified current visibility | Required scenario policy |
|---|---|---|
| Student `/state` | Own active assignments/capabilities, own current-round submissions, entitled team model view | Keep current quotes private to their submitter until the declared release; require server enforcement |
| Buyer/seller info | Entire own-side synthetic array when capability present | Explain schedule scope; do not label entries personal allocations; validate configuration and publication toggles |
| Results in model view | Full `lastResult`, including transaction quote/cost fields, for any allowed model view | Decide deliberate post-round transparency or add a reviewed redacted view; frontend hiding does not solve this |
| World bootstrap | Allowlisted released team board; instructor team selection ownership checked | Public-in-session presence must not leak another team's economic view; label unmatched orders accurately |
| Instructor | Owned-session inspection/console includes raw team snapshots and submissions | Privileged review, not a public student result API |
| Individual attribution | Student own accepted submissions; owned instructor historical access | Private by default; account attribution only; no quality/contribution inference |

Existing technical path: Draft setup → instructor start → Briefing → Decision → Locked → instructor per-team execution enters Simulation → Results after all teams execute → Reflection → Completed, or next Briefing with incremented round. Market authoring requires Decision readiness; each active student's readiness currently requires **any** accepted work in the current phase, not completion of every possible required action. Separate session readiness is required before start. With one role/action per student, this can support the minimal two-role slice after a validated order/close policy.

`/state` currently lists capability-filtered action definitions together with their allowed phases; it does not filter that list to only currently executable actions. Frontend consumers must consider session status and allowed phases, and backend submission validation remains authoritative. Neither a listed action nor a visible building proves current permission.

Results and Reflection cannot currently be assumed equivalent: student recovery and bootstrap select snapshots with `snapshot.RoundNumber < currentRound` or phase Results/Discussion. Reflection and Completed are not included, despite Reflection existing in the market manifest. First-round Reflection may fall back to initialization; later Reflection may show an older round. Current-round results must remain available after release under an explicit policy before the educational loop is complete. Previously released state should not disappear because an avatar leaves, an asset fails or a social connection expires.

No automatic individual drafting, recommendations, approvals, final votes, instructor-reviewed evaluations or feedback releases are implemented. `ReplayAsync` returns current team-console projections based on latest snapshots/history; it is not proof of deterministic event-stream re-execution or historical avatar replay.

## 8. Required product-owner and academic decisions

| ID | Decision requiring approval | Recommended starting point |
|---|---|---|
| D1 | Accept paired quotation exercise versus require full strategic competitive market now | Approve narrow exercise with explicit limitations; separate versioned academic model work |
| D2 | Class topology and role opportunities | Two learners per independent team market; optional predictor later |
| D3 | Submission count, quantity, revisions, abstention and missing work | One confirmed unit quote per role; no silent fallback; no speed-based allocation; explicitly approve lack of revision |
| D4 | Post-round quote/cost disclosure and continuing result access | Transparent aggregate mechanism discussion with intentionally declared released quote data; consistent Results/Reflection/Completed retention after release |
| D5 | Valid learning claims and indicator language | Price statistic, match quantity and unmatched orders only; no validated welfare/personal profit claims |
| D6 | Model repair/versioning and tie policy | Separate reviewed reference cases and new compatible version before broader agents/policy/welfare mechanics |
| D7 | Reasoning evidence and assessment expectations | Instructor worksheet/discussion initially; no automated evaluation or scores; recommendation workflow later |
| D8 | Late/failed participation and accessibility | Instructor-controlled closure and pause, equivalent conventional forms, no presence requirement or automatic penalty |

## 9. Frontend handoff

Build one accessible academic decision/outcome workflow usable from the session workspace. A Honey Market panel may open the same form or link to it; walking and proximity are optional navigation conveniences. Canvas failure, observer-tab movement leases, absence of presence, world `not-bound`, and projector failure must not remove otherwise authorized decisions.

Consume existing state/action/phase/readiness/bootstrap contracts and treat availability as backend-authorized by role and phase. Show accepted receipts distinctly from executed/released outcomes. Do not implement submission-speed rewards, personal wallets, stock ownership, profit labels, policy controls, scores or leaderboards. Explain no-trade instead of drawing a zero-price free-goods market. Other facilities remain informational; neither visiting nor clicking them creates output.

Preserve role confidentiality outside the declared release policy, render textual indicators alongside visual ones, and support keyboard/screen-reader forms, deliberate confirmation, retry-safe submission and stale-round conflict recovery. Keep drafts after a world transport failure where safe, but require renewed phase/round authorization before submission. Later recommendation UI must wait for genuine persisted evidence contracts.

Academic blockers for a full Nectar Market course remain: independent-agent objectives/preferences, explicit opportunity and tie policies, validated welfare/accounting, meaningful shock semantics with human orders, defensible information release and historical reasoning evidence. Technical blockers for the narrow slice are listed as acceptance gates in the [Batch 4A proposal](bee-world-batch-4a-proposal.md). Neither document authorizes implementation.
