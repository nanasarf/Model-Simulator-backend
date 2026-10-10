# Hosted authoring semantic quality and revision effectiveness

This backend-only slice adds a pure domain economic review service and improves the existing isolated section-preview flow. Groq remains the configured provider; no frontend, provider architecture, runtime, grading, database schema or approval workflow was replaced.

## Implemented checks

`Domain/Authoring/EconomicSemanticReview` receives model facts and authoring narrative, without depending on HTTP, providers, persistence or simulation runtime. The Application semantic validator extracts those facts from the existing blueprint. Structural/catalog/compiler/adapter validation remains authoritative for execution and separate from the semantic review.

Warnings cover demand shifts versus movement along an unchanged curve; context and direction for income/normal/inferior-good claims; supply-cost direction and text/shock coherence; ungrounded competitive-market deadweight-loss claims and unmodeled macro welfare claims; configured baseline price-control binding; stagflation supply/pressure/policy support; unrealistic elimination of policy tradeoffs; and shock intensity claims inconsistent with preserved neighboring sections. Welfare negation/qualification is evaluated by sentence, so unrelated statements such as “not executable code” cannot hide a welfare claim. Existing objective/rubric alignment warnings remain.

Warnings are bounded concept heuristics, not proof of economic correctness. They can miss subtle paraphrases or flag wording that needs context. Existing hard semantic blockers remain limited to concrete model/shock incompatibility. The initial competitive-market reference price calculation assumes the model's baseline paired reservation-price schedules; it is not a dynamic forecast after shocks or a substitute for professor review of custom order quantities/price controls.

Generation and revision responses now expose `structuralBlockers`, `structuralWarnings`, and `semanticWarnings` while preserving existing nested validation contracts. Warnings do not make a structurally valid blueprint unexecutable or automatically rewrite it.

## Revision behavior

The provider receives the current section, exact objective IDs/text, model/version, catalog capabilities and relevant neighboring sections, bounded to 48,000 characters of section context. Instructions require substantive response to professor intent. Rules gain compact-plan instructor explanation and teaching emphasis as non-executable guidance, enabling concrete prediction/observation/debrief changes rather than dropping the provider's pedagogical choices.

Effectiveness comparison ignores JSON property ordering, rule IDs, text case and whitespace. Near-identical Rules prose is conservatively screened. Behavior-change requests require changed compiler-relevant triggers/conditions; changing descriptive effect metadata cannot change model physics. Shocks require a type/intensity/round/effect difference and must satisfy recognized requested round/intensity values. Objective wording simplification is allowed and existing IDs are preserved by position. Assessment must change actual dimensions or guidance.

Exactly one retry is allowed after an ineffective proposal. A Rules revision that claims an unconfigured neighboring shock change is ineffective. After two ineffective attempts the response is `RevisionNotMaterial`, contains `ai.revision_not_material` (and relevant rejected-claim diagnostics), returns the original section/blueprint, and reports no affected dependencies. Material previews return `MaterialRevision`; technically invalid material previews return `NeedsCorrection`. `attempts` and accumulated token/latency metadata are returned on canonical and compatibility routes. Provider timeout/quota failures are surfaced, without a retry loop or fallback provider.

Other sections are preserved. Material changes identify dependent sections for stale/review-needed handling; actual acceptance and persisted staleness still use existing proposal update/review endpoints. Previews do not save, approve or publish anything. Requests outside the compact builder's supported technical choices can legitimately return RevisionNotMaterial.

## Verification

| Check | Actual result |
|---|---|
| Unit suite | 107 passed / 0 failed |
| Focused integration suite | 63 passed / 0 failed |
| Architecture suite | 5 passed / 0 failed |
| Solution build | PASS; three existing warnings |
| Final live A | HTTP 200, CompetitiveMarket 1.0.0, structural PASS, 7 semantic warnings |
| Final live B | HTTP 200, CompetitiveMarket 1.0.0, structural PASS, 7 semantic warnings |
| Final live C | HTTP 200, ShortRunMacro 1.0.0, structural PASS, 0 semantic warnings |
| Final live Rules revision | HTTP 200, MaterialRevision, one attempt, structural PASS |
| Final section isolation | PASS: only `rules` changed |
| Final dependency information | `shocks`, `assessment` |
| Unsupported catalog codes in valid live outputs | 0 |
| Migrations | None |

Final provider latencies: A 1.378 s, B 1.566 s, C 1.262 s, Rules 1.542 s. Rules now asks students to predict, record baseline price/quantity, observe the shock round and compare outcomes; it retains the original objectives, shock, configuration and rubric. The seven semantic warnings remain visible for professor review. A's seven warnings cover curve/shift wording and ungrounded welfare claims across narrative/objective/rule/rubric paths; B's seven warnings locate the supply-cost/DWL problem. C avoids unrelated normal-good classification and describes the policy tradeoff.

Across development and final smoke stages, 15 real HTTP requests were executed: 12 successful structured responses, two rejected objective-list bounds failures (422), and one provider quota failure (429). These failures are retained in [complete live evidence](ai-semantic-quality-groq-live.json); rejected-call raw provider text and token usage were not returned by the endpoint. One manual final smoke retry occurred after the quota window; no automatic provider-quota retry was added. The one-effectiveness-retry limit was tested with mock providers; final successful live revisions used one attempt.

The initial live Rules result changed prose but claimed a Strong shock while the preserved shock was Moderate. That concrete defect motivated the intensity grounding/effectiveness fix and its unit test. Economic claims still require professor corrections: A/B contain questionable deadweight-loss wording, now surfaced instead of silently passing. The provider occasionally violates objective-list bounds despite strict JSON shape; the existing plan validator safely rejects it. No schema relaxation or invented-code correction was added.

Focused integration covers diagnostic separation, explicit ineffective status, one retry, material revision isolation, authorization, persisted-preview non-mutation, existing section staleness and normal proposal approval compatibility. Integration uses mocked provider transports and temporary PostgreSQL databases; live smoke uses real Instructor login and Groq. The smoke API instance was stopped. No new proposal or published scenario was created during this regression.

Test commands used:

```powershell
dotnet build SimulationPlatform.slnx --artifacts-path .artifacts/hosted-ai --no-restore -p:NuGetAudit=false
dotnet test tests/Tests.Unit/Tests.Unit.csproj --artifacts-path .artifacts/hosted-ai --no-build --no-restore --logger "trx;LogFileName=semantic-quality-unit.trx"
dotnet test tests/Tests.Integration/Tests.Integration.csproj --artifacts-path .artifacts/hosted-ai --no-build --no-restore --filter "FullyQualifiedName~AiScenarioEndpointTests|FullyQualifiedName~AiMvp1|FullyQualifiedName~HostedAiProposalWorkflowTests|FullyQualifiedName~AuthorizationEndpointTests|FullyQualifiedName~MacroScenarioAuthoringTests|FullyQualifiedName~CompetitiveMarket" --logger "trx;LogFileName=semantic-quality-integration.trx"
dotnet test tests/Tests.Architecture/Tests.Architecture.csproj --artifacts-path .artifacts/hosted-ai --no-build --no-restore --logger "trx;LogFileName=semantic-quality-architecture.trx"
```

The initial build encountered a DLL lock from the earlier smoke process; that verified process was stopped and the solution rebuilt successfully. The first integration run exposed an old fixture expecting stale dependencies for an unchanged preview; that fixture now supplies a real material proposal, with separate explicit no-op coverage. Final results above are passing reruns.
