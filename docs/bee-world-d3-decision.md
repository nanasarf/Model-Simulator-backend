# D3 submission policy decision record

**Status: historical decision baseline, followed by explicit Batch 4C approval.** Reviewed 2026-11-26. The subsequent product direction approves gameplay v2, commit-order-dependent confirmations and an audited instructor reopen workflow before execution. That supersedes this record's proposed no-correction/new-session-only recovery. See [Batch 4C delivery](bee-world-batch-4c.md) and the [v2 protocol](bee-world-paired-quotation-v2.md) for implemented semantics. The sections below preserve the assessment and questions as they stood before approval; their proposed/pending wording is historical.

## 1. Findings from the current implementation

The current laboratory uses `Economics.CompetitiveMarket` version `1.0.0` and frozen gameplay binding `Honeyville.PairedQuotation` version `1`. Source takes precedence over earlier proposals.

| Situation | Verified current behavior |
|---|---|
| Buyer or seller sends different keys | Each valid request can become another accepted quotation. The lab validator receives `existingCount` but does not enforce a count limit. Submitted quantity remains integer 1–1000, despite configured synthetic units being one |
| Identical request, same account/key | `SubmitActionHandler` returns the original submission when session/team/assignment/action/payload and supplied expected period/phase match. It does not add another order |
| Changed request under the same key | `idempotency.conflict`; price changes are not amendments |
| Identical payload with a fresh key | A distinct input, not a recognized retry; it can currently create ambiguity |
| Concurrent requests | Commands run in a PostgreSQL Serializable transaction. The database uniquely constrains `(UserId, IdempotencyKey)`, not team/period/side. Same-key conflicts have recovery/retry handling; different keys are not currently quota-protected |
| New request after Decision closes | Phase/context checks reject it. A matching earlier receipt can still be returned while the session is Running because replay is a read of prior acceptance, not a new decision. The HTTP route rejects POSTs while Paused/Completed; read-only recovery remains available |
| Unauthorized account or wrong side/team | Student platform policy, active membership, team scope, active assignment, capability and phase checks apply. Identity is derived from JWT. No avatar or facility supplies authorization |
| Role revoked | New decisions cannot use a revoked assignment. A historical receipt may still be recovered when current read access permits it. Lab execution checks that accepted inputs' participants and assignments are still active |
| Missing or conflicting quotes | Readiness/closure can block first. Lab input validation then rejects missing sides with `market.quotes_required` and multiple quotes on a side with `market.lab_ambiguous_quotations`. No first/last winner or synthetic fallback is selected |
| Instructor execution | Owned session/team, Running status, Locked/Simulation phase and input validity are checked. Execution is unique per session/team/round; results are released after all teams execute and retained through Reflection/Completed |

The workspace currently reports native bounds and computes `canSubmit` from role capability, Running status and phase, without a confirmed-slot quota. The instructor can inspect submissions/counts and receives backend blockers, but there is not yet a dedicated D3 readiness contract.

The inspected adjacent [Batch 4B report](../../ModelSimulator-frontend/Model-Simulator-frontend/docs/bee-world-batch-4b.md) records 200 frontend tests, passing evidence for 20 non-live browser cases across runs, and a successful build. Its UI suppresses extra submissions after recovered acceptance and preserves body/key for uncertain retries. This is useful client behavior, not server enforcement. Live economic classroom acceptance remains unperformed in that report; those are historical frontend results, not validation run here.

Primary implementation evidence:

- [PairedQuotationLabPolicy.cs](../src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/PairedQuotationLabPolicy.cs), [CompetitiveMarketModel.cs](../src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/CompetitiveMarketModel.cs), [MarketWorkspace.cs](../src/SimulationPlatform.Simulations.Economics/CompetitiveMarket/MarketWorkspace.cs).
- [SubmitAction.cs](../src/SimulationPlatform.Application/Actions/SubmitAction.cs), [ExecuteRound.cs](../src/SimulationPlatform.Application/Runtime/ExecuteRound.cs), [EfRuntimeCommandGuard.cs](../src/SimulationPlatform.Infrastructure/Persistence/EfRuntimeCommandGuard.cs), [EfTransactionRunner.cs](../src/SimulationPlatform.Infrastructure/Persistence/EfTransactionRunner.cs).
- [EfClassroomWorkflow.cs](../src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.cs), [lobby workflow](../src/SimulationPlatform.Infrastructure/Persistence/EfClassroomWorkflow.Lobby.cs), [PlatformDbContext.cs](../src/SimulationPlatform.Infrastructure/Persistence/PlatformDbContext.cs), [Program.cs](../src/SimulationPlatform.Api/Program.cs).

## 2. Exact recommended policy for approval

Introduce a separately selectable **`Honeyville.PairedQuotation` gameplay policy version 2**, retaining mathematical model version 1.0.0. It applies only to newly published, explicitly selected introductory scenarios.

1. Each team market has one designated BUYER and one designated SELLER, on different participant accounts, established before the session starts. The authoritative designation is the existing active role assignment, not the first account to send a quote. Current instructor assignment and authorized Draft-lobby selection enforce role capacity; the instructor verifies the intended allocation/readiness before launch. D3 does not rewrite classroom admission or introduce quote-based role allocation.
2. Each side has one confirmation slot identified by **session + team + decision period + side/action code**. Do not key the quota only by account or assignment: reassignment must not create a second opportunity.
3. Price retains the model's numeric decimal range 0–10000. Submitted quantity must explicitly equal integer one. Reject other quantities; do not truncate, clamp, replace or reinterpret them. Configured synthetic units are not used as proof that this restriction already exists.
4. The designated account deliberately confirms one quotation during a Running Decision period. The first successfully committed confirmation **by that designated account** seals its own slot. A new key after confirmation returns an explicit conflict even if the new payload is identical. The accepted record is preserved.
5. An identical account/key/request is an idempotent retry and returns the original receipt after applicable access checks; it consumes no new slot. Changed payload/context under the key conflicts. Retry equivalence is not relaxed because a second request happens to use the same price.
6. Confirmed quotations cannot be amended, withdrawn, replaced, deleted or transferred under this introductory policy. Draft editing before confirmation is allowed as presentation, but is not represented as captured reasoning or a persisted recommendation. An error discovered after confirmation requires instructor discussion and, if necessary, a new session; no hidden reset or mathematical penalty is introduced.
7. The instructor closes only after both valid unit confirmations and the existing readiness requirements. Execution revalidates side designation, participant/assignment activity, period, exact input counts and quantity. Incomplete, revoked or conflicting input sets fail closed. There is no automatic abstention/fallback or arrival-time allocation.
8. Economic results still come solely from instructor-triggered execution. Early confirmation earns no earlier result, price priority, extra units, academic credit or access privilege. All academic work remains accessible through ordinary authenticated HTTP without movement or presence.

### The concurrency choice must be approved explicitly

With one designated account per side, different students never race to win the same quotation slot. Buyer and seller confirmations occupy different slots and can both commit, regardless of arrival order.

For **two different simultaneous confirmations from the same designated account**, the minimal recommendation seals whichever valid confirmation commits first; the other conflicts. This is an explicit confirmation rule, not an economic tie-break between students. It is deterministic against committed database state, but **it is not order-independent selection between contradictory intentions**. Database/network scheduling can determine which of that account's prices is retained. For example, buyer prices 100 and 40 against seller ask 60 can lead to different matching outcomes depending on the retained confirmation. Do not describe this case as economically neutral or claim the frontend can eliminate it.

If the requirement instead means that contradictory concurrent intentions must never be resolved by commit order, this minimal policy is insufficient. A separately approved preparation/conflict-resolution workflow must preserve alternatives and require explicit resolution before execution. Choosing an alternative by timestamp, price, hash, connection ID or “latest wins” would introduce an arbitrary rule. Invalidating or replacing an already acknowledged confirmation also changes the promised no-amendment behavior. Those alternatives require product decisions and additional workflow design; none is authorized here.

**Recommendation:** approve the minimal designated-account confirmation rule only if this same-account concurrency tradeoff and lack of amendments are acceptable. Otherwise stop at design and specify explicit conflict resolution. No runtime change should precede that answer.

## 3. Mathematical compatibility

Quantity one is already in the model's feasible input range. Restricting a new scenario to that subset changes its opportunity set, not the equations. With one bid `b`, one ask `a`, quantities one and the lab's existing zero taxes/subsidies/no-control configuration:

```text
if b >= a: exchanged quantity = 1; pair price = (b + a) / 2
if b <  a: exchanged quantity = 0; no transaction price
```

The model retains numeric zero as its no-trade price sentinel; the existing workspace distinguishes no-trade/null price from a matched zero-price transaction. One pair means the aggregate unweighted mean equals that pair's midpoint. There is no same-side allocation tie to settle. Buyer/seller submission ordering cannot change this calculation once the two confirmed inputs are fixed.

No new model version is recommended **provided** this is a versioned scenario restriction and the implementation does not change calculation, matching, preferences, endowments or valuation semantics. Do not retrospectively restrict existing sessions or relabel synthetic valuations/costs as independently attributed student values. Changing clearing, aggregation, policy accounting, rationing, tie-breaking among multiple traders or true-agent objectives would require separate mathematical review and model/version work. Quantity one does not validate the existing welfare fields; no welfare, tax, subsidy, efficiency, personal-profit or equilibrium claims become permissible.

## 4. Atomic enforcement and error behavior after approval

The existing guard already counts submissions by session/team/round/action inside the handler's Serializable transaction. The smallest patch can make the **new policy only** reject a nonzero count and reject quantity other than one. Keep the predicate read, eligibility checks, insertion, event/outbox writes and commit in that same transaction. A controller-level count followed by a later insert is insufficient.

The current unique idempotency index protects retries; it is not a side-slot uniqueness constraint. For competing new keys, PostgreSQL Serializable conflict handling must prevent both count-zero transactions from committing. Prove this with synchronized PostgreSQL concurrency tests; do not claim protection from UI disabling, a local dictionary or an out-of-transaction count. Surface serialization conflicts as recovery/retry conflicts, never accept a second quote on an error path. Do not add an ad hoc retry loop over dirty tracked EF state.

Authorize active participant/team/assignment, required side capability and allowed period before revealing quota/conflict details for a **new** request. The current guard invokes scenario constraints before the handler's assignment/capability checks, so ordering must be reviewed when adding count-based errors. Preserve the separate historical receipt-read semantics for valid retries: a receipt does not authorize another decision. Paused/completed POST and read-only recovery behavior should remain as documented unless separately approved.

Proposed stable errors, not currently implemented contracts:

| Condition | Proposed response |
|---|---|
| Same key and equivalent accepted request | Existing 202/original receipt; no insertion |
| Same key, changed payload/context | Existing 409 `idempotency.conflict` |
| Different key, designated side already confirmed | 409 `market.quotation_already_confirmed`; own workspace/receipt recovery guidance |
| Quantity not exactly one | 422 `market.quantity_fixed`; expected quantity in safe diagnostic metadata |
| New request outside expected Decision period | Existing phase/context rejection; no new acceptance |
| Concurrent transaction loses serialization | Existing 409 `concurrency.conflict`; recover, then retry the **same** operation/key if necessary |
| Unauthorized/wrong team/wrong side/revoked assignment | Existing authorization/not-found/capability policy; no private counterpart payload |
| Missing confirmations or invalidated designation at execution | Explicit team/side readiness blocker; no model call, result or synthetic substitution |

## 5. Versioning, storage and frontend contract implications

- Keep gameplay version 1 registered with its current native quantity bounds and ambiguity behavior. Published versions, hashes, frozen manifests, old ambiguous submissions and unbound scenarios are not rewritten or grandfathered into v2. Upgrade by a new publication and new session; do not mutate a Running/Paused session.
- Add an explicit v2 template/authoring selection using existing manifest storage. Do not reinterpret the current Boolean `pairedQuotationLaboratory:true` in old drafts/publications to silently select new semantics. Existing world template, projector, presence and mathematical model versions need not change.
- **No migration is proposed for the smallest patch:** reuse current submissions, idempotency, executions and serialized scenario policy binding. No global unique index on team/round/action: it would invalidate legitimate legacy multi-order sessions. A dedicated database confirmation-slot constraint/table is a possible later alternative if guard-only Serializable enforcement cannot be demonstrated or an additional writer requires stronger storage enforcement; that would need a separate migration design before implementation.
- Publish a versioned D3 consumer contract/guide while retaining the existing [v1 contract](contracts/paired-quotation-v1.ts). Represent the new gameplay version explicitly, quantity bounds as 1/1, quota-aware `canSubmit`, confirmation state/reason and the relevant own receipt. Do not silently change old literal `submissionPolicy` values or claim the existing v1 frontend accepts v2.
- Provide an owned-instructor readiness projection with each team's buyer/seller designation, confirmation count/status, readiness, execution state and structured blocker codes. Counts alone are not execution authority. Reuse existing inspection/readiness data; expose no private student quotation values to peers and no invented economic outcomes.
- Batch 4B's copied contract and schema checks currently target gameplay version 1 and native bounds. A coordinated frontend follow-up is necessary after backend contract approval; it must consume server quantity/confirmation metadata and retain exact-body/key retries. This phase changes no frontend code and declares no live classroom readiness.

## 6. Smallest implementation plan after approval

1. Add/register a compiled gameplay v2 policy and explicit authoring/template choice. Reuse validation and projection behavior; keep equations, v1 policy and legacy defaults intact.
2. Enforce quantity one and the stable team/period/side quota atomically through the existing handler/transaction path, with correct authorization-before-quota ordering and unchanged idempotency equivalence. Any additional command path must use the same guard.
3. Retain exactly-one-input-per-side checks at closure and execution; revalidate designation and quantity. Publish clear student confirmation/conflict metadata and instructor execution blockers, without adding a new lifecycle or settlement service.
4. Publish the versioned API types/examples and explicit compatibility rules. A new confirmation is not a trade, recommendation, approval, contribution score or personal outcome.
5. Run focused tests and the full build/unit/architecture/PostgreSQL suite once code is authorized; coordinate the frontend contract update and live instructor/buyer/seller exercise separately. Do not carry out these steps during this approval phase.

## 7. Test plan to execute after approval

| Area | Required proof |
|---|---|
| Designated buyer/seller | Each correct account confirms only its own side; roles come from active persisted assignments |
| Fixed quantity | v2 accepts one; rejects zero, negatives, fractions, strings, greater quantities and missing quantity; v1 retains native bounds |
| Genuine retry | Identical key/body returns the same ID with one stored input/event opportunity; changed key context/payload conflicts as defined |
| Distinct second quotation | Same and different payloads under new keys return the approved quota conflict without replacing history |
| Concurrent same-key retry | Coordinate transactions and verify one durable record/receipt identity with safe conflict recovery |
| Concurrent different keys, same designated account | Under the proposed minimal rule, at most one confirmation commits; recover the actual retained receipt. Do not assert a deterministic winning price independent of scheduling |
| Concurrent buyer and seller | Both separate slots commit; fixed inputs yield the same matching/price regardless of their order |
| Authorization and revocation | Anonymous, wrong-role, foreign session/team, missing/revoked assignment and withdrawn participant cannot gain opportunities; existing read permissions govern historical receipts |
| Period closure race | Confirmation versus instructor lock is serializable; no accepted input enters a closed or different period |
| Instructor errors | Missing side, absent readiness, invalidated designation, wrong team, paused session, unsupported ambiguity and duplicate execution return clear blockers without snapshots or premature release |
| Successful execution/release | Exactly two unit inputs, one team execution, correct match/no-trade/matched-zero cases, all-team release and Reflection/Completed retention |
| Compatibility | Frozen v1 lab, ambiguous v1 inputs, legacy/unbound scenarios, serialization/hash fixtures, model regression, attribution, world projection and multiplayer remain unchanged |

Existing [Batch 4A acceptance tests](../tests/Tests.Integration/PairedQuotationLabAcceptanceTests.cs) include a v1 distinct-key ambiguity case. Retain that as a v1 compatibility test; add v2 expectations instead of rewriting history to imply the old policy always rejected second submissions.

## 8. Approval questions and remaining risks

**Approval is required by the Batch 4C prompt's section 6, not by a technical permission requirement.** This prompt explicitly does not grant final product-owner approval.

1. Approve gameplay v2 with quantity one, one confirmation per designated side, no amendments/withdrawals, and new-publication/new-session opt-in only?
2. Approve the minimal same-account concurrency rule—first successfully committed confirmation seals that account's slot—or require a separately designed explicit conflict-resolution workflow? The latter cannot be replaced by an arbitrary automatic tie-break.
3. Approve instructor-led new-session recovery for a mistaken confirmed decision or invalidated designation in this introductory release, rather than introducing reset/amendment powers now?

Until those choices are explicit, D3 remains unresolved and classroom readiness is blocked. Strict no-amendment operation has a usability cost; multi-tab contradictory intentions, lost acknowledgments, role withdrawal and operational recovery must be explained. Existing runtime guard composition and all production writers require verification during implementation. Database isolation must not be weakened without revisiting quota safety. Frontend integration, live acceptance, accessibility review and classroom capacity are separate remaining evidence; historical passing tests do not establish them.

## 9. Validation of this decision record

Source and documentation were inspected, including the educational foundations, scenario design, revised 4A proposal, 4A report, v1 guide/types and available 4B report. Local file links and whitespace are checked for this documentation change. **No runtime code or tests were changed or executed, and no new build, model calculation, concurrency experiment or live classroom validation is claimed.** The three pre-existing lobby-related working changes remain untouched. No commit/push or implementation is performed by this record.
