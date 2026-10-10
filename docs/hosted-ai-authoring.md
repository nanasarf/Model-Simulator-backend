# Hosted AI scenario authoring

## Status and boundary

AI proposes a compact ScenarioPlan; backend validates and deterministically constructs ScenarioBlueprint; professor reviews and approves; the existing deterministic runtime executes. No AI runtime, grading, executable code, formulas or AI publishing path was added. Existing local ScenarioBlueprintGenerator remains untouched. No frontend files changed.

One production provider transport is implemented: Groq strict JSON-schema chat completions. Development candidate: `openai/gpt-oss-20b`, based on [documented strict-output support](https://console.groq.com/docs/structured-outputs), **not** a benchmark win. Provider/model remain configuration. Gemini exists only in the explicit benchmark tool; no production fallback is registered or enabled.

Groq live authoring has been verified with securely configured API User Secrets. Historical Groq/Gemini benchmark files retain their CredentialsMissing samples; subsequent measurements are separate in [live smoke evidence](ai-benchmark-groq-live-smoke.json) and [semantic-quality regression](hosted-ai-semantic-quality.md). A comparative provider benchmark and measured provider selection remain pending.

## Routes and authorization

All routes require the existing Instructor policy (Instructor or PlatformAdministrator). Identity derives from JWT subject; proposal operations additionally require ownership. No instructor ID is accepted from the client.

| Endpoint | Behavior |
|---|---|
| `POST /api/v1/ai/scenarios/recommendation` | Advisory keyword recommendation; no cloud call |
| `GET /api/v1/ai/scenarios/capabilities` | Configured provider capabilities, no secrets |
| `POST /api/v1/ai/scenarios/generate` | Hosted plan → deterministic blueprint → full validation; does not save |
| `POST /api/v1/ai/scenarios/revise-section` | Isolated, unpersisted section preview |
| `POST /api/v1/scenario-proposals/{id}/ai-revisions` | Existing frontend-compatible preview alias |
| `GET /api/v1/scenario-proposals/{id}/section-reviews` | Version, approvedSections, per-section states |
| `POST /api/v1/scenario-proposals/{id}/sections/{section}/approve` | Existing section approval: `{expectedVersion}` |
| `PUT /api/v1/scenario-proposals/{id}/sections/{section}/review` | `{expectedVersion,state}`; Approved / NotReviewed / NeedsChanges |

Generation request:

```json
{
  "professorPrompt": "Teach students how an increase in consumer income shifts demand and changes equilibrium price and quantity.",
  "modelIdentifier": "Economics.CompetitiveMarket",
  "modelVersion": "1.0.0",
  "recommendedRounds": 4,
  "learningLevel": "introductory",
  "classSize": 30,
  "complexity": "moderate",
  "instructionalConstraints": "Assume a normal good."
}
```

Omit model fields for recommendation. A selected identifier is never overridden; omitted version uses supported 1.0.0. Only Economics.CompetitiveMarket 1.0.0 and Economics.ShortRunMacro 1.0.0 have exact builders. `desiredRounds` remains a compatibility alias; contradictory recommended/desired rounds are rejected. Prompt: 1–4000 characters; rounds: 1–20; class size: 1–500; constraints: at most 2000 characters; learning level/complexity: at most 100.

Response retains frontend-compatible fields:

```text
generationId
status: ReadyForReview | NeedsCorrection
recommendation: { modelIdentifier, modelVersion, confidence, rationale }
plan: ScenarioPlan 1.0
blueprint: existing ScenarioBlueprint
structuralValidation: { isValid, blockers, warnings }
semanticValidation: { blockers, warnings }
structuralBlockers, structuralWarnings, semanticWarnings: compatible explicit diagnostic aliases
metadata: { provider, model, usedStructuredOutput, promptTokens,
            completionTokens, estimatedCostUsd, elapsed }
```

`structuralValidation` now includes structural/catalog validation, rule compilation, exact adapter validation and normal model-authoring content validation. Its old name is retained for compatibility. Recommendation confidence retains the application's default enum serialization. Cost/usage may be null.

Semantic review is independent: a pure Domain EconomicSemanticReview evaluates model facts and narrative claims, with an Application adapter extracting the existing blueprint. Bounded warnings cover curve shift/movement confusion, income/good classification and direction, supply-cost claims, ungrounded deadweight-loss claims (including unmodeled macro welfare), price-control binding against the configured baseline, macro shock/pressure/policy support, and claims of shock intensities absent from the blueprint. These heuristics can miss subtle claims or flag language needing context. They do not certify economics or change execution validity. Professors must review warnings; a ReadyForReview response can contain semantic warnings.

Section previews now return `status: MaterialRevision | RevisionNotMaterial | NeedsCorrection`, `attempts` (1 or 2), and `revisionIssues`, on both canonical and compatibility routes. Context contains exact objective IDs/text, the current section, relevant neighboring sections and catalog capabilities within a 48,000-character total section-context limit. The provider must propose concrete guidance/observations rather than unchanged paraphrase and cannot claim an unpersisted neighboring shock change.

Rules retain compact-plan instructorExplanation/pedagogicalEmphasis as descriptive rule guidance; this does not alter model physics, compiler semantics or executable effects. Behavior-change instructions require a compiled trigger/condition difference; guidance-only edits cannot satisfy them. Objectives retain existing IDs by position when simplifying. Shocks require a technical type/intensity/round/effect difference; recognized requested rounds/intensities must actually match. Assessment requires changed dimensions or guidance. The current compact plan still lacks free scheduling/AST fields: requests beyond its bounded builder may legitimately return RevisionNotMaterial.

An unchanged/unresponsive preview gets exactly one semantic-effectiveness retry with stronger instructions. Fabricated rule claims about unchanged shock intensity/direction also fail effectiveness. If still ineffective, the result returns the original blueprint/section, `RevisionNotMaterial`, `ai.revision_not_material`, and no affected dependencies. Material previews identify dependent sections for review/staleness; acceptance through the existing proposal update flow remains explicit. No preview saves or approves anything. Metadata sums both attempts' tokens, cost (when configured), and provider elapsed time. This may use two provider calls per rate-limited HTTP revision request; transport retries retain their separately configured bounds.

Plan fields: title, overview, teachingObjectives, pedagogicalEmphasis, suggestedRounds, roleCodes, actionCodes, shockCodes, focusVariables, rubricEmphasisCodes, instructorExplanation, shockIntensity and economicMechanism. Backend sets schemaVersion=1.0; the provider cannot supply schemaVersion/modelVersion. Mechanisms are bounded: General, DemandIncrease, DemandDecrease, SupplyIncrease, SupplyDecrease, NegativeSupplyShock, DemandBoom, DemandSlump, ProductivityBoost, ConfidenceCrisis, PriceCeiling, PriceFloor, TaxIncidence. Intensity is Mild/Moderate/Strong.

The same closed schema is enforced locally: reject malformed JSON, missing/extra/duplicate fields, wrong types, invented or duplicate catalog codes and out-of-range values. No silent code repair, role fallback or numerical clamping occurs. Application validates all provider implementations, including mocks, against the exact catalog.

Canonical revision request:

```json
{
  "proposalId": "00000000-0000-0000-0000-000000000001",
  "expectedVersion": 3,
  "section": "Rules",
  "professorInstruction": "Clarify the demand-shift observations.",
  "modelIdentifier": "Economics.CompetitiveMarket",
  "modelVersion": "1.0.0"
}
```

Provide exactly one proposalId or blueprint. Persisted proposals require expectedVersion and ownership. The alias takes `{expectedVersion,section,instruction}` and derives model/version from the owned proposal. Response: section, expectedVersion, originalSection, proposedSection, proposedBlueprint, validation, semanticValidation, dependentSectionsAffected, metadata. The alias also returns revisionNumber.

Supported sections: Overview, LearningObjectives, Roles, Decisions, StartingWorld, Rules, Shocks, AssessmentRubric, plus wire aliases overview, learning-objectives, roles, decisions, starting-world, rules, shocks, assessment. Every other section and model/version stays unchanged. No preview writes proposals, audits or drafts. Dependency lists flag follow-up review; they never authorize rewriting another section. A Rules-only revision may require a separate Shocks/StartingWorld revision to change economic behavior.

Review states are recovered from existing immutable revision snapshots: changed sections become NotReviewed; Approved direct dependents become Stale; unchanged approvals survive. NeedsChanges can be recorded explicitly. Stale is server-derived. Section approval is not technical validity. New rule/shock references bind to unchanged professor objective IDs; generated objective IDs never replace an approved objective section. A concurrent edit during generation can make a preview stale; normal proposal PUT checks its expectedVersion.

## Existing proposal workflow

Generate → professor review → existing POST scenario-proposals with blueprint → preview revisions → professor accepts through existing PUT → persisted `/validate` → existing `/approve` with expectedVersion and Idempotency-Key → normal scenario draft/editor/preview/publish.

Initial save provenance is ProfessorSubmittedBlueprint because the server cannot infer local/cloud origin from a blueprint body. Reserved SectionApproval/SectionReview provenance is controlled by review endpoints. Changing confirmed model/version/schema requires a new proposal. Persisted validation snapshots use the same complete pipeline and retain warnings. Approval's existing transaction, fresh validation, compiler/adapters, draft, audit/outbox, idempotency replay and rollback behavior are preserved.

## Configuration, privacy and limits

Server-only settings: AiGeneration:Provider, Model, Enabled, TimeoutSeconds (1–120), MaxOutputTokens (128–8192), MaxRequestsPerUserPerHour (1–1000), MaxConcurrentRequests (1–32), MaxRetries (0–2). Development values: 20 seconds, 4096 tokens, 30 requests/hour, four concurrent requests, zero retries. Optional InputCostPerMillionTokensUsd / OutputCostPerMillionTokensUsd enable cost estimates. MonthlyRequestBudget is a reserved planning field, **not enforced**.

Set `Groq__ApiKey` via environment or `Groq:ApiKey` in API User Secrets/secure deployment storage. Never commit keys or expose them in Vite/frontend settings. BaseUrl must be HTTPS; redirects are disabled. No fallback or hidden paid-model switch is implemented.

Only teaching context, catalog code subset, selected section, exact learning objectives and relevant authoring neighbors leave the server. JWTs, user IDs, passwords, rosters, student responses and hidden runtime state are never added. Logs record provider/model/outcome/latency/usage/cost/validation counts, not prompts, provider bodies or keys.

AI requests: 64 KiB maximum body. Selected section: 16000 characters; combined section/objective/neighbor context: 48000 characters. Provider envelope: 128 KiB. Authenticated-user hourly sliding-window quotas apply to both generation and revision; deployment concurrency rejects excess work immediately. Timeout covers each provider attempt's HTTP headers/body and bounded transport retries; a revision can make two effectiveness attempts, each subject to that timeout. Cancellation propagates. Limits are process-local; multiple replicas require a shared gateway/distributed limiter.

| HTTP | Meaning |
|---|---|
| 400 | Invalid teaching request |
| 401 / 403 | Missing authentication / wrong platform role |
| 404 | Missing or unowned proposal |
| 409 | Stale version / concurrency conflict |
| 413 | Oversized AI body |
| 422 | Invalid structured output, unsupported exact model, section/model mismatch |
| 429 | Hourly quota, concurrent limit or provider quota |
| 502 / 503 / 504 | Provider unavailable / unconfigured / timeout |

Problem Details retains traceId; rejected plans include safe code/path diagnostics in validationIssues. Built-blueprint blockers return NeedsCorrection for review. Semantic heuristics are primarily warnings, not economics-authority judgments.

## Economic mappings and limitations

Overlapping buyer/seller reservation schedules make demand increase raise actual model price and quantity; higher costs raise price and reduce quantity. Macro supply disruption/intensity and policy choices survive adaptation; tests verify inflation rises while output falls. Stable rule IDs and sorted construction make identical plan/catalog inputs reproducible. Rules permit catalog decisions and annotate observations; built-in model mechanics supply economic effects.

CompetitiveMarket 1.0.0 uses finite orders: price controls clamp trade prices without full shortage rationing; unequal configuration slopes do not establish textbook elasticity-based tax incidence; market shocks affect their scheduled round. Policy plans return semantic.market_policy_limitations warnings. Runtime mechanics were not changed in this slice.

The current macro normal-authoring content rejects SUBMIT_DIRECTIONAL_PREDICTION as an enabled authored decision even though the broader catalog describes prediction support. The prompt explains this and full adapter validation rejects it; it is not dropped. Assessment aliases are explicitly mapped: macro PredictionAccuracy → DirectionalPrediction, ConceptualUnderstanding → CausalMechanism; market SurplusReasoning → ConsumerProducerSurplus.

## Repeatable live benchmark

```powershell
dotnet run --project tools/AiScenarioBenchmark -- --provider groq --model openai/gpt-oss-20b --repeats 3 --output docs/ai-benchmark-groq.json
dotnet run --project tools/AiScenarioBenchmark -- --provider gemini --model gemini-2.5-flash --repeats 3 --output docs/ai-benchmark-gemini.json
```

Benchmark-only Gemini keys: Gemini:ApiKey or GEMINI_API_KEY. API User Secrets are also loaded. Use `--artifacts-path .artifacts/hosted-ai` if a running API locks normal outputs. Optional `--input-usd-per-million` and `--output-usd-per-million` accept current operator-verified rates for cost estimates. Both providers use the same compact schema/system prompt and A–E prompts. Reports include plan validity, unsupported-code count, builder/validation success, warnings, latency, usage/cost and a labeled correction heuristic. Null means unmeasured. CredentialsMissing is not a provider failure. Gemini is not registered in production. Current reports provide no measured winner.

Provider references: [Groq structured output](https://console.groq.com/docs/structured-outputs), [Gemini structured output](https://ai.google.dev/gemini-api/docs/structured-output). Verify model availability, quotas and rates before live comparison.
