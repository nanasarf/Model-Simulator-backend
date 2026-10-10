# Hosted AI authoring verification — 2026-10-09

Subsequent semantic-quality/revision slice: [current regression results](hosted-ai-semantic-quality.md) — 107 unit, 63 focused integration and 5 architecture tests passed; final live warning counts A/B/C are 7/7/0, with a material isolated Rules revision. The implementation and smoke history below describe the earlier milestone.

No frontend changes, runtime AI, grading or automatic commits. No schema/model migration is required; review states reuse revision history.

| Check | Actual result |
|---|---|
| Unit suite | 77 passed / 0 failed / 0 skipped |
| Combined focused integration suite | 61 passed / 0 failed / 0 skipped |
| Architecture checks | 5 passed / 0 failed / 0 skipped |
| Full solution build | PASS; existing warnings in EfClassroomWorkflow and ClassroomEndpoints |
| Live Groq generation | PASS: three real HTTP generations plus two real section revision calls; see live smoke evidence below |
| Live Gemini benchmark | NOT RUN: credentials absent |
| Benchmark selection | Pending credentialed measurements; development candidate is not a measured winner |

Integration coverage includes Instructor/Student/anonymous guards, rate and request-size limits, Swagger, provider errors/trace IDs, unsupported exact versions and invented plan codes, isolated revision previews, ownership/version checks, PostgreSQL proposal snapshots, review dependency invalidation, generated market/macro blueprint conversion retaining shocks, normal draft validation, and existing idempotency/rollback/concurrency/publish acceptance tests.

Unit coverage includes strict closed-schema parsing, malformed/missing/extra/duplicate fields, unsupported catalog codes, bounded output, deterministic byte-equivalent construction, exact version preservation, all eight section merges, dependency lists, concurrency limits, provider cancellation/timeouts and section-context privacy. Existing deterministic model execution verifies demand increases price/quantity, higher production costs raise price and reduce quantity, and negative supply disruption raises inflation while reducing output.

Commands used (isolated output avoids DLL locks from the running API):

```powershell
dotnet build SimulationPlatform.slnx --artifacts-path .artifacts/hosted-ai -p:NuGetAudit=false
dotnet test tests/Tests.Unit/Tests.Unit.csproj --artifacts-path .artifacts/hosted-ai --no-restore -p:NuGetAudit=false --logger "trx;LogFileName=hosted-ai-unit.trx"
dotnet test tests/Tests.Integration/Tests.Integration.csproj --artifacts-path .artifacts/hosted-ai --no-restore --filter "FullyQualifiedName~AiScenarioEndpointTests|FullyQualifiedName~AiMvp1|FullyQualifiedName~HostedAiProposalWorkflowTests|FullyQualifiedName~AuthorizationEndpointTests|FullyQualifiedName~MacroScenarioAuthoringTests|FullyQualifiedName~CompetitiveMarket" -p:NuGetAudit=false --logger "trx;LogFileName=hosted-ai-integration.trx"
dotnet test tests/Tests.Architecture/Tests.Architecture.csproj --artifacts-path .artifacts/hosted-ai --no-build --no-restore --logger "trx;LogFileName=hosted-ai-architecture.trx"
```

The integration run uses mocked provider transports and real temporary local PostgreSQL databases for persistence/approval tests. Test authentication is injected by the existing secure test factory; no real provider success is implied. Database fixtures clean their temporary databases afterward. The running development API was not stopped or redeployed. NuGet audit was disabled for these verification commands; no dependency-security audit is claimed.

Reports: [Groq](ai-benchmark-groq.json), [Gemini](ai-benchmark-gemini.json). Each has 15 unmeasured CredentialsMissing samples and null performance/cost metrics. Current finite-order price-control/tax-incidence limitations and process-local quota limits are documented in [hosted-ai-authoring.md](hosted-ai-authoring.md).

## Subsequent live Groq smoke verification

Separate measurements: [live HTTP smoke report](ai-benchmark-groq-live-smoke.json). The historical CredentialsMissing reports above remain unchanged. One generation per prompt A/B/C was executed, not a repeated or comparative provider benchmark. Groq is live verified; optimality has not been established.

The API was started from its project content root in Development on localhost:5088. The isolated existing build was used. Process environment explicitly selected `AiGeneration__Provider=groq`, `AiGeneration__Model=openai/gpt-oss-20b`, `AiGeneration__TimeoutSeconds=60`, and `AiGeneration__MaxOutputTokens=4096`. `Groq:ApiKey` was detected in API .NET User Secrets; no credential was committed or printed. Instructor authentication used the actual login endpoint. Capabilities returned HTTP 200 with Groq configured, strict structured output and section revision supported. Provider logs reported five ValidStructuredOutput calls without a provider key. The smoke API instance was stopped afterward.

| Prompt | HTTP | Recommendation (exact version 1.0.0) | Provider latency | Prompt/completion tokens | Full blueprint validation |
|---|---|---|---|---|---|
| A: income increases demand | 200 | Economics.CompetitiveMarket | 1.380 s | 750 / 762 | PASS, zero blockers/warnings |
| B: higher production costs | 200 | Economics.CompetitiveMarket | 1.248 s | 748 / 806 | PASS, zero blockers/warnings |
| C: negative supply shock / stagflation | 200 | Economics.ShortRunMacro | 1.322 s | 782 / 882 | PASS, zero blockers/warnings |

All three compact plans parsed and passed catalog constraints. Unsupported roles, actions, shock types, variables and assessment dimensions were zero. All builders succeeded; the full existing schema/catalog/compiler/exact-adapter pipeline reported valid blueprints. No structured-output failures occurred. Costs remain unknown because price rates were not configured.

A explicitly assumes a normal good and shifts demand right, rather than moving along demand; the converted draft retains the round-2 demand_increase shock, original briefing/objectives, buyer/seller roles, bids/asks, starting configuration and assessment. B selects SupplyDecrease with a supply_shock. C selects a strong NegativeSupplyShock/supply_disruption with inflation, unemployment/output gap and fiscal/monetary decisions supporting the policy tradeoff. These are authoring inspections, not additional runtime experiments or claims of economic authority.

Economic review found prose problems that automated validation did not warn about: B describes deadweight loss from a competitive production-cost shift, which does not by itself establish an inefficient equilibrium; a professor should correct that framing. C includes irrelevant normal-good terminology. These observations are preserved in the live report rather than silently rewriting generated content.

Both persisted-proposal revision previews returned HTTP 200. Structural JSON comparison (ignoring object property ordering) confirmed all other sections were preserved. Rules returned equivalent rules: valid and isolated, but it did not realize the requested introductory improvement. LearningObjectives changed only the objectives, retained OBJ_1 through OBJ_5, and returned five assessment-alignment warnings. Rules identified shocks/assessment as dependents; LearningObjectives identified rules/shocks/assessment. The proposal's blueprint, version, revision number and timestamps remained unchanged after both previews. Dependency information was verified; no actual edited-section acceptance/stale-state persistence was performed in this smoke.

Proposal create returned 201, persisted validation 200 with no blockers, approval 200 ConvertedToScenario, normal draft GET 200, and normal draft validation 200 with canPublish=true and no blockers/warnings. Proposal `054d7774-a065-4fac-83a2-1d5d9c75bce0` converted to normal draft `5748d523-3b3f-4941-9854-724e5f93ba8a`. This smoke-created unpublished draft is retained for review; nothing was published.

No application source fixes or migrations were made during the live smoke. Only evidence documentation was added/updated; automated suites were not rerun. The prior results above remain prior results, not a new test execution.
