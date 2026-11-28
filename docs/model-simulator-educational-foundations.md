# Model Simulator educational foundations

Established by the backend foundational directive, 2026-11-20. These principles govern future backend design, scenario authoring, world interactions, academic evaluation, and frontend integration. They supersede conflicting assumptions in earlier proposals. Existing working implementations remain intact unless a separately authorized change addresses a demonstrated conflict. See [Batch 4A](bee-world-batch-4a.md) and the subsequently approved [Batch 4C](bee-world-batch-4c.md): D3 is implemented for explicitly selected gameplay v2 with audited instructor corrections, preserving earlier policies and these principles.

## Product thesis

Model Simulator is a university-level interactive educational laboratory presented through an immersive virtual environment. Students experience, analyze, and understand the consequences of decisions within explicit mathematical models. Subject-matter understanding, analytical ability, reasoning, and sound decision-making should determine academic performance. Gaming skill should not.

Economics is the initial discipline, not the universal domain model. Preserve optional model registration, exact version selection, generic scenario/lifecycle infrastructure, independent projections, and model-specific capabilities so other academic disciplines can be supported without one monolithic simulation.

## Knowledge and equitable participation

Movement supports immersion, exploration, and social presence. Faster movement, gaming experience, hand-eye coordination, reaching a building first, clicking more frequently, exploring longer, or having a more powerful computer must not grant economic or academic advantage.

Every essential academic action and essential authorized information view must have a usable non-spatial path. Students must be able to observe, decide, submit, and interpret results without entering Phaser, holding a presence lease, maintaining an avatar position, or approaching a facility. A world panel and the conventional session workspace are alternative presentations of the same scenario-authorized opportunity.

Do not require proximity, world presence, a movement epoch, a successful projector, or an asset load to authorize essential Nectar Market decisions. Server-side navigation validation remains useful for multiplayer integrity. A future explicitly spatial academic model needs a documented rationale, instructor-enabled timing/spatial assumptions, and an equitable participation alternative before spatial behavior can affect outcomes. This exception is not authorization to implement such a model.

Default to structured decision periods with deliberate instructor progression. Allocation and assessment must not reward submission speed, packet arrival order, click frequency, presence duration, or hardware throughput. Timing is academically meaningful only when the selected model explicitly requires it and the instructor deliberately enables an equitable mechanism. Equal economic bids must not receive priority merely because a request arrived first.

Information access must follow declared scenario rules. Academically relevant asymmetric information is allowed; accidental frontend hiding, network delays, inaccessible controls, and inconsistent API release policies are not legitimate information asymmetry. The backend must enforce confidentiality consistently across recovery, history, analytics, exports, world projections, and realtime messages.

Provide keyboard-operable, screen-reader-compatible conventional forms and textual outcomes. Losing the world transport must not imply losing the economic HTTP channel. When authorization or the decision API is unavailable, clearly distinguish an unsent draft from an accepted receipt; do not fabricate acceptance or replay a stale decision into another period. Accommodations, reconnect allowances, and late-participation rules must be declared without treating technical failures as poor reasoning.

## Mathematical and theoretical integrity

Economically meaningful outcomes must come from the selected model's equations/functions, parameters, participant decisions, initial conditions, feasible sets, constraints, documented allocation rules, and reproducible external events. Model assumptions and limitations must be visible to instructors and understandable to students.

The simulation engine is the authoritative calculator. Neither a renderer nor an AI language model may invent or calculate authoritative economic outcomes. AI-assisted authoring may propose content subject to model compatibility, validation and human review; it must not bypass deterministic execution or introduce executable scenario code.

Before adding a mechanic, specify its agents/objectives, variables/units, equations, initial conditions, feasible decisions, available information, execution timing, allocation/clearing, rationing/tie-breaking, accounting, assumptions and reproducibility. Review analytical examples and invariants before attractive visuals make disputed outputs appear authoritative. Passing software tests alone does not establish academic validity.

Preserve existing model versions for frozen sessions. Corrected equations, allocation rules, accounting or economically material tie-breaking require explicit model/version compatibility review and retention of the old executable behavior. Restricting an already-supported feasible set through an approved, versioned scenario policy is different from silently changing the model's mathematics.

## Model-based inquiry without predetermined conclusions

Do not encode a preferred political or economic answer. More government expenditure, lower interest rates, market liberalization, intervention, or higher savings are not universally beneficial or harmful. Results depend on the selected model, assumptions, objectives, constraints and conditions.

Students should investigate alternatives and explain conditional consequences. A price increase in one market is not evidence of economy-wide inflation. Higher savings do not automatically imply greater consumption or welfare. Unsupported concepts should be marked unavailable rather than approximated through invented statistics or rewards.

## Common educational process

The common conceptual cycle is **Observe → Analyze → Decide → Execute → Experience → Reflect and adapt**. It is a teaching framework, not a requirement to replace existing technical phases or force all models into identical mechanics.

| Educational stage | Required experience | Existing lifecycle mapping for the market |
|---|---|---|
| Observe | Conditions, model assumptions, role, objectives, constraints, entitled information | Briefing and previously released state |
| Analyze | Examine evidence and formulate predictions | Briefing/Decision; instructor may pause for discussion |
| Decide | Deliberate submission of authorized decisions; reasoning where supported | Decision, with distinct initial and round readiness |
| Execute | Close the decision window and run the authoritative model | Locked; instructor execution enters Simulation |
| Experience | Release permitted results and meaningful projections | Results after all teams execute |
| Reflect and adapt | Compare predictions/outcomes and explain discrepancies | Reflection; next Briefing increments the round, or Completed ends the session |

This table describes the intended educational mapping. The current Results/Discussion release checks do not fully implement Reflection visibility; see the [scenario specification](honeyville-nectar-market-scenario-design.md). Closing a period, calculation and publication remain distinct concepts even when an existing command automatically advances the phase.

## Responsibility boundaries

| Component | Owns | Must not own |
|---|---|---|
| Simulation model | Equations, state transitions, mathematical constraints, objectives where modeled, calculations, assumptions | Phaser objects, avatar movement, universal grading |
| Scenario | Model/version, initial conditions, roles, decision periods, information policy, learning objectives, compatible shocks/interventions and optional world binding | Arbitrary runtime code or unsupported model powers |
| World projection | Deterministic authorized visual representations of committed model evidence | New economic truth, fabricated balances or confidential disclosure |
| Multiplayer presence | Transient positions, movement plausibility, connection membership and social presence | Academic action permission, economic settlement or contribution scoring |
| Evaluation | Model-appropriate evidence of understanding, reasoning, decisions and contribution; auditable review | Changing authoritative outcomes or attributing team results to every student |
| React/session UI and Phaser | Accessible academic workflows in React; rendering/exploration in Phaser | Authoritative calculations or client-only authorization |

Maintain mathematical model → scenario logic → authoritative state → authorized world projection → visual presentation. Evaluation independently consumes evidence. Presence is an adjacent transient service, not a link every academic action must traverse.

## Honeyville institutions and visual honesty

Honeyville is a reusable civilization. Honey Market may represent exchange; Production Factory production/costs/employment where modeled; Residential Hive consumption/saving/labor; Government fiscal policy/tax/regulation; Central Bank monetary policy; Investment Center capital formation; Research Institute technology; Nectar Fields resources; Trading Port international exchange; other civilizations foreign economies; Public Square public information.

These institutions are conceptual possibilities, not promises of current model support or new buildings in this directive. A scenario selects economically active institutions and available information/actions. Inactive institutions remain informational or clearly disabled; they must not expose fabricated indicators, controls, inventories or transactions.

Every economically meaningful visual must trace to released model evidence. Production animation may respond to modeled production; scarcity labels require a valid modeled measure. Do not display persistent inventory, unemployment, individual profit, general inflation or welfare unless the model actually supports the claimed concept and its accounting has been validated. Decorative bees, lighting, foliage and ambient activity must remain distinguishable from calculated outcomes. Provide equivalent textual explanations outside the canvas.

## Evidence and individual academic performance

Keep distinct individual reasoning, individual decision quality, contribution, collective outcomes, adaptation and demonstrated learning. A poor team outcome does not establish poor individual judgment; a good team outcome does not establish sound judgment or contribution by every participant. Assess decisions against assigned objectives, available information, feasible choices, model assumptions and uncertainty at decision time, with observed consequences as context rather than hindsight alone.

Current attribution establishes the authenticated submitting account. It does not establish intellectual authorship, approvals, collaboration credit, individual fills, personal wealth or causal contribution. Preserve explicit missing-evidence indicators. Never infer those facts from similar payloads, team membership, avatar proximity, activity counts or a favorable outcome.

The future recommendation workflow should preserve individual proposals and reasoning before discussion, distinguish a collective submission and any supported approvals, then separately consider model outcomes and individual evidence. Draft, recommendation, approval, accepted submission, executed input and released outcome must not be collapsed into a single status. Only advertise a stage when the system captures it.

Model-specific evaluators may later operate through an optional extension point such as `IModelPerformanceEvaluator`, orchestrated separately from execution. Use transparent role-aware rubrics, evidence completeness, explanatory findings, pinned model/evaluator/rubric versions and instructor calibration. Do not introduce arbitrary numerical precision or rank students exclusively by wealth, profit or team outcomes. Preserve original decisions/evaluations when instructors annotate or override them through auditable review records. Individual feedback is private by default. Public rankings require separate instructor opt-in, pedagogical justification, defensible comparison and privacy review.

Counterfactual work is allowed only when the model supports a defensible comparison. Pin assumptions, inputs, information sets, execution mechanism and uncertainty; use isolated model state, never mutate the real outcome. Conditional model comparisons do not prove causal contribution or that a student should have anticipated an unknown shock.

## Instructor experiment design and academic levels

Instructor controls should eventually select learning objectives and compatible models, configure initial conditions and roles, control decision periods/disclosure, schedule compatible shocks or interventions, pause discussion, compare predictions with outcomes, inspect reasoning, review historical results and conduct defensible counterfactuals. Expose only controls the selected model interprets.

Guided learning can explain equations and structure decisions. Applied economics can reduce guidance and use role-specific information. Advanced experimentation can introduce compatible uncertainty, constraints and deliberate asymmetry. These are educational modes to design, not claims that three backend disclosure presets already exist. Explanations may differ by level while mathematical rules and declared opportunity remain consistent.

## Development and acceptance standard

Before implementation, validate the academic mechanism, then review scenario compatibility and equitable access. Reuse the existing .NET runtime, registry, versioning, authentication, classroom/session workflows, idempotency, transactional persistence, outbox and recovery. Prefer additive, reviewable changes appropriate for one developer; introduce no new economic model or feature merely because an institution appears on the map.

Require tests appropriate to model invariants, authorization, confidential information, idempotency, lifecycle/release, non-spatial equivalence, concurrency and backward compatibility when future code is authorized. Academic evidence, source inspection, analytical examples, automated test results and live classroom measurements are different forms of validation; label each accurately.

The [revised Batch 4A proposal](bee-world-batch-4a-proposal.md) and [Nectar Market specification](honeyville-nectar-market-scenario-design.md) are dated design baselines. The constrained implementation authorization is mapped to D1–D8 in the [Batch 4A report](bee-world-batch-4a.md). The later [Batch 4C approval](bee-world-batch-4c.md) resolves introductory D3 confirmation/correction semantics for new policy-v2 scenarios; it does not approve changes to mathematical equations, unreviewed policy experiments, scoring, rankings or future models.
