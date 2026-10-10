# Hosted AI browser acceptance — 2026-10-10

Initial verification result: **FAIL**. The historical results below describe the verification before source fixes. The subsequent scoped fixes and live regression now **PASS**; see [current integration contracts and results](hosted-ai-integration-contracts.md). No scenario was published.

## Environment

- Existing backend: http://127.0.0.1:5070. Health and Swagger returned 200; Groq capabilities reported configured.
- Groq: `openai/gpt-oss-20b`, existing User Secrets configuration. No credentials copied into frontend configuration or this report.
- Existing Instructor: `nana@instruct.com`. Browser login 200, Instructor navigation and AI authoring accessible; sessionStorage access/refresh tokens and refresh rotation work.
- `/api/v1/auth/me` returns 404. The current frontend uses JWT claims and refresh rotation rather than that route.
- Vite: http://127.0.0.1:5173, existing same-origin proxy targeting the backend. Production build skipped as requested.
- Playwright/Chromium acceptance tooling installed only in ignored `.artifacts`; no application dependency changes.

## Live results

- Demand prompt: recommendation `Economics.CompetitiveMarket` / `1.0.0`; generation 200, structured output and backend validation successful. All nine review sections populated. Final sample provider latency 0.9804793 seconds. Three semantic warnings returned, zero structural blockers/warnings. UI omits semantic warnings.
- Stagflation prompt: recommendation `Economics.ShortRunMacro` / `1.0.0`; generation 200 and all nine sections populated. Provider latency 1.0027438 seconds; zero structural blockers/warnings and three semantic warnings, also omitted by the UI.
- One repeat demand generation returned a real 422; subsequent explicit generation succeeded. This was not silently repaired or switched to a local provider.
- Live Rules revision returned 200, `MaterialRevision`, one attempt, and dependencies `shocks`/`assessment`. Original and proposed content were displayed; rejecting left the persisted proposal unchanged. Acceptance/stale-state restoration was not completed.
- Both live proposals persisted, validated, approved and converted to normal drafts. Macro section approvals, persisted validation and final approval were performed in the browser. Demand persisted validation/final approval were completed by authenticated API calls after recovery failed.
- Demand proposal: `bc696cb2-b16e-4cad-b1c5-37d797d84ffb`; normal market draft: `3992eea6-ec5b-4876-877d-4200f78feb30`.
- Macro proposal: `1bb83e00-4f55-42bd-8153-f1fd1d679248`; normal macro draft: `84b402f2-00de-41c9-add5-fbe870bf157c`.
- Opening the two correct draft URLs manually rendered the existing editors and their DRAFT status. Automatic approval handoff failed.
- No direct browser requests to Groq/Gemini/OpenRouter/Hugging Face were observed. No provider secret was observed in frontend configuration or responses.

## Explicitly simulated UX checks

These are browser response interceptions, not live provider failures:

- 422, 429 and 503 generation responses preserved the prompt and displayed inline messages; no crash or local fallback observed.
- `RevisionNotMaterial` displayed the normal revision preview, with Accept enabled and no friendly ineffective-revision message: FAIL.
- A recorded real generated blueprint was replayed solely to exercise that mocked revision UX; that replay is not counted as a live provider generation.

## Concrete integration defects

1. Approval response uses `scenarioDraftId`; the frontend reads `linkedDraftId`, navigating to `/instructor/scenarios/macro/undefined` in the live browser.
2. Persisted proposal blueprint properties are PascalCase, while live generation/UI expects camelCase. Reloading saved demand or macro proposals showed “Workspace could not be displayed.” Refresh/review/validation/stale-state recovery therefore fails.
3. The workspace uses structural validation only and omits returned semantic warnings. Demand generated three warnings invisible in the UI.
4. Revision UI ignores `RevisionNotMaterial` and still enables Accept.
5. Recovery reads approved sections but does not restore the server's full section review states or persisted validation snapshot. Dependency-stale and validation freshness recovery remain unverified/broken.

These require focused contract/adapter and review-state fixes before claiming full acceptance. No new AI architecture is needed. No source fixes were made during this verification-only run, and automated suites were not rerun. Backend tests reported before this turn are not represented as newly executed results.

Raw sanitized execution evidence is local and ignored under `.artifacts/integration-acceptance/`. It includes response metadata, section content, simulated-error checks and draft verification. No passwords or auth tokens were written to those report files.
