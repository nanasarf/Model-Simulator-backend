# Hosted AI integration contracts and regression verification

## Contract audit before fixes

| Response | Actual backend | Frontend mismatch / gap |
|---|---|---|
| Generation | `blueprint`, `structuralValidation`, `semanticValidation`, `structuralBlockers`, `structuralWarnings`, `semanticWarnings`, metadata | Structural report consumed; semantic rendering partially implemented and lost during persisted validation/recovery. |
| Revision | `status`, `proposedBlueprint`, `validation`, semantic diagnostics, `dependentSectionsAffected`, expected version | Partial non-material UX existed; dependency metadata was not authoritative during acceptance/save. |
| Proposal GET | camelCase envelope, raw PascalCase persisted blueprint, `version`, `currentRevisionNumber`, `linkedDraftId` | Typed camelCase blueprint; no usable validation snapshot or coherent persisted review-state recovery. |
| Validation | `isValid`, `blockers`, `warnings`, `normalizedBlueprint` | No semantic diagnostics or snapshot version in this response. |
| Approval | `proposalId`, `status`, `scenarioDraftId`, `modelIdentifier`, `modelVersion` | `scenarioDraftId` consumption partially fixed; frontend type still claimed nonexistent `id`/`version`, and malformed IDs lacked a usable guard. |

Create and update responses remain `{ id, status, version, currentRevisionNumber }`. Update accepts `{ expectedVersion, blueprint, revisionSource, instruction }`. Recovery reads the authoritative GET after saving rather than treating the minimal mutation response as a complete review snapshot.

## Canonical contracts after fixes

HTTP blueprint properties are **camelCase**, including nested typed role/decision/rule/objective/shock/rubric objects and arrays. GET and revision-history GET deserialize legacy JSON into the existing `ScenarioBlueprint` before HTTP serialization. Legacy PascalCase JSONB remains intact; no migration or bulk data rewrite is needed. Model-owned JSON values such as conditions, effects and starting-world variable keys retain their exact supported catalog names.

Proposal GET additionally returns:

```json
{
  "sections": { "rules": "NotReviewed", "shocks": "Stale", "assessment": "Stale" },
  "approvedSections": [],
  "semanticWarnings": [],
  "validationSnapshot": {
    "proposalVersion": 5,
    "revisionNumber": 5,
    "validatedAt": "...",
    "isCurrent": false,
    "report": { "isValid": true, "blockers": [], "warnings": [] }
  }
}
```

`validationSnapshot` is null if no persisted validation exists. Structural findings come from the persisted snapshot. Semantic findings are deterministic checks recomputed from the current saved blueprint, without inventing a historical teaching prompt. Freshness requires both snapshot proposal version and revision number to match the saved proposal. Section approvals increment the proposal version, so final validation follows section review. Conversion also increments the version; a converted proposal is terminal and opens its existing draft regardless of the pre-conversion snapshot becoming stale.

Validation retains its existing structural response fields and adds `structuralBlockers`, `structuralWarnings`, `semanticWarnings`, `proposalVersion`, and `revisionNumber`. The frontend displays structural blockers, structural warnings, and pedagogical/semantic warnings separately. Warning metadata is retained; semantic warnings do not gate final approval.

Approval's canonical response remains unchanged:

```json
{
  "proposalId": "...",
  "status": "ConvertedToScenario",
  "scenarioDraftId": "...",
  "modelIdentifier": "Economics.CompetitiveMarket",
  "modelVersion": "1.0.0"
}
```

The frontend validates the nonempty GUID and supported model before navigating. No speculative draft-ID aliases are consumed. GET's existing `linkedDraftId` is retained for reopening an already converted proposal.

`RevisionNotMaterial` displays a friendly explanation with disabled Accept, explicit Try again/Edit instruction/Cancel actions, and no automatic frontend retry or save. Material acceptance uses returned dependency metadata; save/recovery replaces local review state with server-derived revision history. Changing Rules marks Shocks and Assessment stale while preserving unrelated approvals.

## Live regression results

Environment: authenticated Instructor browser at http://127.0.0.1:5173, backend http://127.0.0.1:5070, Groq `openai/gpt-oss-20b`, existing secure User Secrets. Both database migration histories remain current.

| Check | Result |
|---|---|
| Demand recommendation/generation | PASS — CompetitiveMarket 1.0.0, HTTP 200, provider latency 1.4038784 seconds |
| Demand save/reopen | PASS — nine populated sections, canonical typed blueprint |
| Rules revision | PASS — live MaterialRevision; only `rules` changed |
| Stale dependencies | PASS — Shocks and Assessment stale before and after save/refresh; Overview approval preserved |
| Validation freshness | PASS — validated proposal refresh restores final approval eligibility |
| Demand automatic approval handoff | PASS — `/instructor/scenarios/market/d5983f4b-4e09-487d-bd63-ac48d2b47ec7`, Draft |
| Stagflation recommendation/generation | PASS — ShortRunMacro 1.0.0, HTTP 200, provider latency 1.2079040 seconds |
| Macro save/reopen/validate/review/approve | PASS |
| Macro automatic approval handoff | PASS — `/instructor/scenarios/macro/255ff849-c574-4825-a2b2-7eefb3911ba7`, Draft |
| Converted proposal recovery | PASS — both open the existing draft |
| Visible semantic warnings | PASS — Demand initially zero, two after Rules revision/validation; Macro three |
| RevisionNotMaterial browser UX | PASS — explicitly simulated response; friendly message, Accept disabled |
| 422/429/503 browser handling | PASS — explicitly simulated responses; prompt preserved and inline error displayed |
| Browser page errors / direct provider requests | 0 / 0 observed |
| Provider keys exposed | None observed; no credentials copied into frontend or reports |
| Publication | None; both normal scenarios remain Draft |

Automated verification: **84 frontend tests passed / 0 failed**, TypeScript PASS, production build PASS; **58 relevant backend integration tests passed / 0 failed**, **5 architecture tests passed / 0 failed**, backend solution build PASS. Generated-blueprint round-trip coverage runs for both models using a mocked hosted provider. Live Groq generation/revision is separate from the explicitly simulated error and non-material UX cases. Existing unrelated build/package warnings remain outside this integration slice.

Overall acceptance: **PASS**. No remaining blockers for the six scoped defects. No provider architecture, scenario semantics, runtime AI, grading, or new provider was introduced. No commit or push was performed.
