# Hosted AI authoring audit — 2026-10-09

Audited before implementation. The workspace already contained uncommitted hosted-AI scaffolding; it is preserved and extended.

| Component | Existing behavior / gap |
|---|---|
| ScenarioPlan | Application compact record; provider silently defaults missing fields, no strict schema, intensity or economic mechanism |
| ScenarioBlueprint | Existing Core contract is the authority; do not duplicate |
| ScenarioProposal | EF rows, owner-scoped Instructor routes, Draft/Validated/Rejected/ConvertedToScenario |
| Revisions | Immutable blueprint snapshots; existing section approvals encoded as revisions |
| Validation snapshots | Persist structural/compiler/adapter diagnostics against revision/version |
| Catalog | Exact registry model/version; two economics catalogs; prediction-only/required-role differences need handling |
| Rule compiler | Bounded condition parser; produces permission rules, not economic formulas; existing effects are not executable |
| Adapters | Previously discarded StartingWorld/ShockPool/rubric and used generic defaults |
| Approval | Transactional owner/version/idempotency checks, compiler and adapter, normal draft, audit/outbox; preserve bridge |
| Idempotency | Actor/key/request hash, stored response, transaction rollback/fault tests; do not replace |
| Authorization | Instructor policy accepts Instructor/Administrator; ownership checks on proposals; Student denied |
| AI scaffolding | Groq JSON-object mode, structural-only endpoint validation, hardcoded minute limit, no concurrency limit |
| Builder | Dropped invented codes, fabricated defaults, random rule IDs, placeholder effects, no starting world |
| Section revision | Unpersisted merge exists; StartingWorld unsupported; no dependency information or provider revision capability |
| Frontend | generator.ts retains ScenarioBlueprintGenerator, compact local parser/builder and BackendScenarioBlueprintGenerator; backend-facing generate response and existing proposal PUT are preserved |

No AGENTS.md was found in repository or parent directories. No frontend changes are in scope. No API-key values are read into audit output. Environment Groq/Gemini keys were absent; live benchmarks must report missing credentials rather than synthetic measurements.

Provider research: Groq documents strict json_schema mode for openai/gpt-oss-20b and openai/gpt-oss-120b (https://console.groq.com/docs/structured-outputs). Gemini documents schema-constrained generation (https://ai.google.dev/gemini-api/docs/structured-output). A configuration candidate is not a benchmark winner.
