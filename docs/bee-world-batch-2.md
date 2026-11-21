# Bee World Batch 2 — Honeyville frontend

Batch 2 is implemented in the existing adjacent React frontend. The [full implementation report](../../ModelSimulator-frontend/Model-Simulator-frontend/docs/bee-world-batch-2.md) records exact files, architecture, map/asset structure, licensing, controls, endpoints, tests, screenshots and limitations.

Entry: an authorized launched Student session → **Enter Honeyville** → local exploration and contextual panels → **Return to session**. The world uses Phaser 4.2.1, an original 64×48 Tiled-compatible map, nine original SVG assets, six data-driven facilities and the existing Batch 1 bootstrap. No economic decisions are submitted by visiting facilities.

Educational alignment, 2026-11-20: exploration and facility panels remain optional immersion. Under the [foundations](model-simulator-educational-foundations.md), essential decisions and information must also be accessible through the conventional session UI without approaching buildings or loading Phaser. The [Nectar Market design](honeyville-nectar-market-scenario-design.md) and [revised Batch 4A proposal](bee-world-batch-4a-proposal.md) describe pending academic work; this note changes no runtime or historical acceptance result.

The backend has no new runtime source, API, database or migration changes in this batch. Existing classroom admission, session lifecycle, instructor controls, model equations and individual attribution behavior remain intact. Only this report and the architecture status reference change in the backend repository.

Verified results: frontend build; **139** frontend unit/React tests; **12** actual-browser cases; backend Release build; **112** backend unit tests; **6** architecture tests; **129** PostgreSQL integration tests. Existing dependency/build warnings are documented in the full report. PostgreSQL collections were serialized, following Batch 1's successful fixture setting.

Browser tests use test-only HTTP/SignalR fixtures while running the real React/Phaser renderer; backend integration tests separately exercise PostgreSQL and authorization. Screenshots show actual playable rendering with fixture-session values, not real classroom results or a concept illustration:

- [Desktop world and market panel](../../ModelSimulator-frontend/Model-Simulator-frontend/docs/bee-world-batch-2/desktop.png)
- [Narrow-screen world](../../ModelSimulator-frontend/Model-Simulator-frontend/docs/bee-world-batch-2/mobile.png)

Compatibility remains explicit: existing unbound scenarios show informational exploration without market values. Authoritative board indicators require a newly published scenario with Batch 1's compatible world binding; frozen scenarios are not rewritten. Live-classroom smoke testing, other browsers and ordinary-laptop performance profiling are not claimed by these checks.

Multiplayer movement, NPC intelligence, transactions, inventories, grading and leaderboards remain outside this batch.
