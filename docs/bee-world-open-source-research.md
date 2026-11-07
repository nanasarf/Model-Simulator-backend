# Bee World: source-backed open-source research and decisions

Research date: 2026-11-07. Twelve primary GitHub repositories plus one supplemental procedural-generation candidate inspected through the GitHub connector, including the seven requested starting references. Source paths and blob hashes are recorded in [the evidence manifest](bee-world-research-evidence.json). A hash identifies the fetched file blob, not a tested release or whole-repository commit. Default branches are moving references. This is a targeted source review, not a security audit or performance benchmark. Findings below distinguish observed structures from recommendations.

## Decision matrix

| Category | Candidate | Verified license basis | Integration difficulty | Recommendation and concrete problem |
|---|---|---|---|---|
| Game engine | [Phaser](https://github.com/phaserjs/phaser) | MIT, `LICENSE.md` | Medium | Adopt directly in frontend after version spike; scenes, camera, animation, tilemap, input and rendering |
| React bridge | [template-react-ts](https://github.com/phaserjs/template-react-ts) | MIT declared in `package.json` | Low–medium | Adapt lifecycle/event bridge; retain existing frontend build and API stack |
| Working examples | [Phaser examples](https://github.com/phaserjs/examples) | README: MIT code; assets explicitly excluded | Low | Adapt selected code patterns; reject unverified example artwork |
| Map editor | [Tiled](https://github.com/mapeditor/tiled) | `COPYING`: GPL editor/plugins; BSD-2 libtiled; `LICENSE.GPL` is GPLv2 text | Low–medium | Adopt editor and exported data, no native runtime linkage |
| Resource/building systems | [Mindustry](https://github.com/Anuken/Mindustry) | GPLv3 `LICENSE` | High if ported | Design inspiration only; separate block definitions/runtime instances and calculated production feedback |
| Multiplayer | [Colyseus](https://github.com/colyseus/colyseus) | MIT `LICENSE` | High as replacement | Adapt room lifetime, full-state/patch/reconnect patterns to SignalR; reject Node backend dependency |
| Entity structure | [Flecs](https://github.com/SanderMertens/flecs) | MIT `LICENSE`, despite metadata NOASSERTION | High native integration | Adapt composition/prefabs; reject native ECS dependency for this slice |
| Pathfinding | [PathFinding.js](https://github.com/qiao/PathFinding.js) | MIT declaration in `package.json`; no fetched standalone license | Medium | Reject dependency for initial slice: old toolchain/low activity; direct movement and authored NPC routes suffice |
| Procedural maps / navigation | [rot.js](https://github.com/ondras/rot.js) | BSD-3 `license.txt` | Medium | Supplemental comparison; defer/reject initial dependency: dungeon generation is unnecessary and recent activity is low |
| Asset creation | [LibreSprite](https://github.com/LibreSprite/LibreSprite) | GPLv2 `LICENSE.txt`; exporter header says version 2 or later | Low as tool | Adopt optional desktop art tool; do not embed its code |
| Animation | Phaser AnimationManager + LibreSprite sheets | MIT runtime / GPL editor / separately owned artwork | Low–medium | Adopt existing animation runtime and sheet workflow, no animation package |
| State management / NPCs | [XState](https://github.com/statelyai/xstate) | MIT `LICENSE` | Medium | Adapt explicit transition pattern; defer runtime library until behavior complexity warrants it |
| Testing: properties | [FsCheck](https://github.com/fscheck/FsCheck) | BSD-3 `License.txt` | Low–medium | Adopt in tests when foundation code arrives; generated action/recovery sequences and shrinking |
| Testing: browser | [Playwright](https://github.com/microsoft/playwright) | Apache-2.0 `LICENSE` | Medium | Adopt for actual canvas/browser/connection lifetime tests; retain existing unit framework |
| Assets | [Kenney Tiny Town](https://kenney.nl/assets/tiny-town) | Creator page CC0; creator FAQ permits commercial use and no mandatory attribution | Low technically, medium art adaptation | Prototype base only; original bee/Honeyville identity still required |

No new dependency is installed by this proposal. Difficulty includes lifecycle, validation and tests, not just package installation.

## Maintenance evidence

The following are GitHub API `pushed_at` values retrieved on the research date. They show repository activity, not stable release quality, support commitments, or that the inspected file changed that day. All twelve reported `archived=false`. Links point to the primary metadata evidence.

| Repository | Last push observed (UTC) | Assessment |
|---|---|---|
| [Phaser](https://api.github.com/repos/phaserjs/phaser) | 2026-08-21 | Maintained; inspect release/migration fit |
| [React template](https://api.github.com/repos/phaserjs/template-react-ts) | 2026-04-21 | Maintained template; version text has drift |
| [Examples](https://api.github.com/repos/phaserjs/examples) | 2026-10-26 | Active examples; default targets development engine |
| [Tiled](https://api.github.com/repos/mapeditor/tiled) | 2026-11-02 | Active |
| [Mindustry](https://api.github.com/repos/Anuken/Mindustry) | 2026-11-04 | Active |
| [Colyseus](https://api.github.com/repos/colyseus/colyseus) | 2026-11-07 | Active; inspect stable version separately |
| [LibreSprite](https://api.github.com/repos/LibreSprite/LibreSprite) | 2026-10-30 | Active |
| [Flecs](https://api.github.com/repos/SanderMertens/flecs) | 2026-11-05 | Active |
| [PathFinding.js](https://api.github.com/repos/qiao/PathFinding.js) | 2024-06-20 | Low recent activity; not recommended as new dependency |
| [XState](https://api.github.com/repos/statelyai/xstate) | 2026-11-06 | Active; default branch is `next`, not a release recommendation |
| [FsCheck](https://api.github.com/repos/fscheck/FsCheck) | 2026-10-21 | Active |
| [Playwright](https://api.github.com/repos/microsoft/playwright) | 2026-11-07 | Active |

## 1. Phaser: adopt browser engine, keep authority in .NET

Observed JavaScript source: [SceneManager](https://github.com/phaserjs/phaser/blob/master/src/scene/SceneManager.js) queues and manages scene lifecycle; [Group](https://github.com/phaserjs/phaser/blob/master/src/gameobjects/group/Group.js) supports retrieving inactive objects for reuse. Use these for scene transitions and bounded cue pools.

[Tilemap](https://github.com/phaserjs/phaser/blob/master/src/tilemaps/Tilemap.js) exposes layers, object creation and collision APIs. [Camera](https://github.com/phaserjs/phaser/blob/master/src/cameras/2d/Camera.js) implements following, offsets and smoothing. [Arcade World](https://github.com/phaserjs/phaser/blob/master/src/physics/arcade/World.js), [KeyboardPlugin](https://github.com/phaserjs/phaser/blob/master/src/input/keyboard/KeyboardPlugin.js), [AnimationManager](https://github.com/phaserjs/phaser/blob/master/src/animations/AnimationManager.js), and [LoaderPlugin](https://github.com/phaserjs/phaser/blob/master/src/loader/LoaderPlugin.js) cover physics/input/frames/loading. Loader data is game-cached and hooks scene shutdown/destruction.

Recommendation: all presentation collision, local prediction, input, camera, sprites, animation and asset lifecycle stay in Phaser. A small server navigation representation validates movement when proximity affects permissions; it is not a renderer or a second economic engine. Cap particles and active objects; profile actual GPU/frame time. Allowlist asset IDs/URLs, bound map dimensions and file sizes. No custom .NET scene graph or physics engine. Engine [MIT license](https://github.com/phaserjs/phaser/blob/master/LICENSE.md) permits commercial redistribution with notices.

## 2. React template: adapt, do not replace application

Inspected [PhaserGame.tsx](https://github.com/phaserjs/template-react-ts/blob/main/src/PhaserGame.tsx) creates one game through a ref/layout effect, destroys it during cleanup, and exchanges scene-ready notifications through [EventBus.ts](https://github.com/phaserjs/template-react-ts/blob/main/src/game/EventBus.ts). The bus is a Phaser EventEmitter, not a network or authority layer.

[package.json](https://github.com/phaserjs/template-react-ts/blob/main/package.json) pins Phaser 4.0.0, declares React 19, Vite 6.3.1, TypeScript 5.7.2 and MIT. Description still mentions Phaser 3. The local frontend declares React 19.1/Vite 6.3.6/TS5.9.2, so a bridge is plausible; installation, build and browser compatibility remain untested.

Adapt named callback cleanup and a bus scoped per mounted world: template removal by event name can remove other consumers. Test StrictMode mount/unmount and scene shutdown. Existing React Query owns requests; React owns accessible forms/HUD; Phaser owns frame updates. Use existing Vite configuration; omit template `log.js` scripts, which run template telemetry. Bound incoming bridge payloads and avoid rendering arbitrary HTML. Performance risk is per-frame React updates and leaked listeners.

## 3. Phaser examples: specific slice references

Actually read:

- [Tilemap collision/simple map](https://github.com/phaserjs/examples/blob/master/public/src/tilemap/collision/simple%20map.js): Tiled load, tile layer collider, input and tile overlap. It is a gravity/jump example; adapt collision setup, not platformer movement.
- [Follow user-controlled sprite](https://github.com/phaserjs/examples/blob/master/public/src/camera/follow%20user%20controlled%20sprite.js): camera/world bounds, cursor velocity, follow. Normalize diagonal direction in Honeyville.
- [Create from objects](https://github.com/phaserjs/examples/blob/master/public/src/tilemap/create%20from%20objects.js): Tiled object conversion and spritesheet frame animation. Resolve prefab keys from a bounded registry rather than passing arbitrary object properties through.
- [Multiple tilesets](https://github.com/phaserjs/examples/blob/master/public/src/tilemap/tiled%20%20multi%20tileset.js): named tilesets combined in one layer, camera bounds.

Use code as small browser reference tests against the chosen engine pin, not copied app architecture. The [README](https://github.com/phaserjs/examples/blob/master/README.md) says default examples target development Phaser 4 and code is MIT while assets are excluded. No pathfinding example was verified; do not claim Phaser includes a general NPC navigation solution. Avoid loading demo/CDN assets in production. Pool temporary sprites and keep static layers static.

## 4. Tiled: adopt authoring and validate exported subset

Observed [mapobject.h](https://github.com/mapeditor/tiled/blob/master/src/libtiled/mapobject.h): objects are free-positioned annotations/geometry, not limited to grid cells. [JSON format reference](https://github.com/mapeditor/tiled/blob/master/docs/reference/json-map-format.rst) defines map dimensions, tile IDs, layers/groups/object layers, tilesets, custom properties, offsets and optional chunks/compression. C++/Qt editor is independent of the TypeScript/.NET runtime.

Recommendation: author a finite orthogonal Honeyville map and export JSON at build time. Compile static entity IDs, zones, spawn points and collision into one hash-bound artifact shared by client and server. Keep original editor files; map importer must account for tile flips, object origins, layer offsets and tileset identity. Initially reject unsupported rotations/compression/infinite maps. Avoid scripts/external paths and oversized decompressed data.

Performance: finite map and indexed static collisions suffice initially; chunking is deferred. [COPYING](https://github.com/mapeditor/tiled/blob/master/COPYING) distinguishes GPL editor/plugins from BSD libtiled. Run the editor as an external tool; ordinary original map output does not require embedding GPL code. Tileset artwork remains separately licensed. No Qt/native dependency is justified.

## 5. Mindustry: inspiration for production feedback

Java/Arc source inspected: [Block.java](https://github.com/Anuken/Mindustry/blob/master/core/src/mindustry/world/Block.java) holds reusable block definitions, consumers and a building factory; [GenericCrafter.java](https://github.com/Anuken/Mindustry/blob/master/core/src/mindustry/world/blocks/production/GenericCrafter.java) separates update/crafting/resource consumption from visible production activity. [Net.java](https://github.com/Anuken/Mindustry/blob/master/core/src/mindustry/net/Net.java) has typed client/server packet dispatch; [NetServer.java](https://github.com/Anuken/Mindustry/blob/master/core/src/mindustry/core/NetServer.java) provides server networking context.

Adapt the conceptual split between content definitions, live instances, resource outcomes and visible activity. Honeyville's animation rate may encode a model-produced activity level; running an animation must never manufacture output. Do not port Java building inheritance, real-time factory ticks or packet machinery into this round-based platform. Native game-scale synchronization and browser/SignalR requirements differ substantially.

Integration as inspiration is low cost; actual code port is high cost. Bound content/packets and isolate updates. [GPLv3](https://github.com/Anuken/Mindustry/blob/master/LICENSE) is incompatible with assuming unrestricted closed-source copying: no source/art copied, no direct dependency; separately verify assets if ever proposed.

## 6. Colyseus: adapt rooms and recoverable synchronization

TypeScript/Node [Room.ts](https://github.com/colyseus/colyseus/blob/master/packages/core/src/Room.ts) has authentication/join/leave/disposal/reconnection hooks, patch cadence and simulation timing. [SchemaSerializer.ts](https://github.com/colyseus/colyseus/blob/master/packages/core/src/serializer/SchemaSerializer.ts) distinguishes full encoding and changed-state encoding with client-related state handling.

Adapt bounded instance lifetime, full bootstrap, incremental changes, reconnect handshake and cleanup. Implement a .NET session/team presence service behind SignalR; retain PostgreSQL model truth. Colyseus schema bytes are not SignalR DTOs and importing a Node server would duplicate deployment/auth/session ownership.

Performance: separate low-rate committed updates from transient pose batches. Reliable SignalR is not UDP/unreliable delivery; use bounded latest-state coalescing rather than promising network semantics it does not supply. Security: authenticate every join, scope rooms server-side, expire reconnect authority, recheck revoked membership and validate message size/rate. Its [MIT license](https://github.com/colyseus/colyseus/blob/master/LICENSE) allows reuse with notices, but adopting architecture needs no runtime dependency.

## 7. Flecs: composition without native ECS

Inspected C/C++ [public header](https://github.com/SanderMertens/flecs/blob/master/include/flecs.h): entity identifiers, component/query APIs, prefab features and cached query structures. [README](https://github.com/SanderMertens/flecs/blob/master/README.md) documents hierarchy/relationships and archetype/SoA design. [MIT license](https://github.com/SanderMertens/flecs/blob/master/LICENSE) verified despite ambiguous API metadata.

Adapt stable IDs plus explicit optional components (transform, visual, indicators, interaction) and prefab references. Initially serialize a sparse entity dictionary, not an unrestricted component type system. Reject native P/Invoke/WASM ECS integration: classroom static buildings and tens of actors do not demonstrate that cost is useful. Archetype storage is relevant only if profiling shows large hot component loops. Bound entity count, component schemas and registry keys; never resolve client-supplied type names into CLR types. Use simple region IDs and a uniform collision grid, not complex hierarchy replication.

## 8. PathFinding.js: evaluate and defer

JavaScript [AStarFinder.js](https://github.com/qiao/PathFinding.js/blob/master/src/finders/AStarFinder.js) uses a heap, heuristics and mutable node search state. [README](https://github.com/qiao/PathFinding.js/blob/master/README.md) covers 2D grids and several algorithms. [package.json](https://github.com/qiao/PathFinding.js/blob/master/package.json) declares MIT and old heap/build dependencies. Standalone LICENSE paths attempted returned 404, so the license basis here is the package declaration, not a verified standalone notice file.

Recommendation: do not install. Author routes for cosmetic NPCs, manual player movement, no pathfinding on the economic server path. If click-to-move later becomes necessary, compare maintained candidates against map sizes, dynamic obstacles and required typings, obtain full notices and benchmark first. Avoid sharing mutated search grids between searches; cap work and handle unreachable targets. Browser routes are never proof of authoritative proximity. This is a consciously rejected low-activity candidate, not an actively maintained recommendation.

## 9. LibreSprite: external animation tool

[README](https://github.com/LibreSprite/LibreSprite/blob/master/README.md) documents layers/frames, palettes, animation preview and onion skinning. C++ [cmd_export_sprite_sheet.cpp](https://github.com/LibreSprite/LibreSprite/blob/master/src/app/commands/cmd_export_sprite_sheet.cpp) calculates sheet dimensions and packing/padding. Use for consistent bee idle/walk/interaction sheets, atlas padding and stable export metadata; Phaser plays them.

Low integration cost as an artist tool; high cost and no benefit as embedded application code. Validate exported frame names/dimensions, avoid huge textures, retain source documents and licensed fonts/art separately. Imported files should be trusted during the prototype. [GPLv2 text](https://github.com/LibreSprite/LibreSprite/blob/master/LICENSE.txt) governs the program; the exporter header permits version 2 or later. Original artwork output does not automatically inherit the editor's GPL. Redistribution of the editor or modifications would require its applicable source/notice obligations. No GPL source is proposed for application incorporation.

## 10. XState: explicit client states, defer dependency

TypeScript [StateMachine.ts](https://github.com/statelyai/xstate/blob/next/packages/core/src/StateMachine.ts) implements transitions and persisted/initial snapshots. [README](https://github.com/statelyai/xstate/blob/next/README.md) describes statecharts and actor-oriented orchestration. Default `next` branch is development; do not copy its API into a release contract. [MIT license](https://github.com/statelyai/xstate/blob/next/LICENSE) verified.

Adapt explicit UI states Loading/Ready/Reconnecting/ReadOnly/Unavailable and transitions with cancellation. Keep authoritative scenario phases in existing .NET workflow. Initial NPCs can use small typed transition tables plus Phaser animation; install XState only if nesting/concurrency makes those tables difficult to maintain. Cost is extra lifecycle concepts and duplicated state if misused; performance depends on event volume, so no per-frame actor messages for every prop. Accept only known events and use no scenario-authored executable guards. Existing React Query remains request/cache infrastructure.

## 11. FsCheck: add tests when properties exist

F#/.NET [Runner.fs](https://github.com/fscheck/FsCheck/blob/master/src/FsCheck/Runner.fs) contains generated-test and shrink execution structures; [README](https://github.com/fscheck/FsCheck/blob/master/README.md) describes C# integration and counterexample shrinking. [BSD-3 license](https://github.com/fscheck/FsCheck/blob/master/License.txt) requires notices and prohibits unauthorized endorsement, permits commercial use.

Adopt test-only FsCheck with xUnit-2-compatible package pin. Properties: same source produces identical projection; snapshot plus deltas equals full projection; duplicates do not repeat outcomes; unauthorized principal never receives foreign entities; random invalid actions leave persisted state unchanged. Use bounded generators and reproducible seeds; avoid pretending finite random tests prove equations. CI runtime should be bounded and known failures minimized. No production runtime library, no generated execution against arbitrary external databases; use existing disposable PostgreSQL fixture where transactional guarantees matter.

## 12. Playwright: browser validation

TypeScript [test entry/fixtures](https://github.com/microsoft/playwright/blob/main/packages/playwright/src/index.ts) provide browser/context lifecycle and trace/screenshot integration. Adopt for canvas initialization, viewport/focus/input, missing assets, route transitions and reconnect behavior with actual browsers. Tests should inspect a bounded read-only world test adapter plus visible UI, not only screenshots or React mock DOM. Use two browser contexts to verify instance isolation.

Medium integration cost: browser binaries and CI setup. Run ordinary render tests separately from a 30-client .NET SignalR load driver; 30 headless canvases on one host are not a representative laptop benchmark. Fix viewport, seed and assets for snapshots. Avoid credential-bearing traces, use test accounts and disposable databases. [Apache-2.0](https://github.com/microsoft/playwright/blob/main/LICENSE) permits commercial use with notices and applicable modification/NOTICE obligations. Pin test package/browser versions together.

## Asset, licensing and reuse policy

Supplemental procedural-generation/navigation research: [rot.js](https://github.com/ondras/rot.js) is a TypeScript roguelike toolkit. Inspected [digger.ts](https://github.com/ondras/rot.js/blob/master/src/map/digger.ts) composes rooms/corridors with RNG and generation limits; [astar.ts](https://github.com/ondras/rot.js/blob/master/src/path/astar.ts) uses passability callbacks and unit-cost search state. These offer useful comparisons for future reproducible map experiments, but neither supplies Honeyville's authored learning layout or multiplayer authority. Integration is medium effort: define seeded input, validate reachability, bound search/generation work, and export results before publication rather than generate authoritative maps independently in each browser. Its [BSD-3 license](https://github.com/ondras/rot.js/blob/master/license.txt) permits commercial reuse with notices/non-endorsement. [Metadata](https://api.github.com/repos/ondras/rot.js) reported unarchived and last push 2024-11-13: do not present it as an active new-dependency recommendation. Defer implementation and independently reassess maintenance if procedural experiments become a concrete requirement.

Kenney's [Tiny Town listing](https://kenney.nl/assets/tiny-town) identifies a 16×16, 130-file CC0 pack. Its [FAQ](https://kenney.nl/support) confirms commercial use and no mandatory attribution, and reserves the studio logo. Suitable for a free prototype; it does not supply a complete mature bee civilization art direction. Download from the creator when implementing, preserve included license, hash the pack and verify every imported file. No asset archive was downloaded or inspected in this proposal.

MIT/BSD code permits closed-source use with required notices; Apache additionally has patent/NOTICE conditions. GPL tools may be used externally to create original data/art without making the whole platform GPL; incorporating/distributing tool code is a different decision. Mindustry is conceptual inspiration only. Example assets, sounds, fonts, logos and sprites require their own terms, independent of a repository's code license. Do not assume an editor's license covers its sample assets.

For each shipped asset/dependency record version/hash, creator/source URL, license evidence, modifications and attribution obligations in an asset manifest/THIRD_PARTY_NOTICES. Reject unknown-license files. Original art should use one palette, scale, silhouettes and frame timing. No paid pack or service is required.

## Research boundaries and deliberate exclusions

Individual-evaluation addendum: the [ADL xAPI data specification](https://github.com/adlnet/xAPI-Spec/blob/master/xAPI-Data.md) was additionally inspected for actor/action/object/context/time attribution, immutable statements and referenced corrections. Its [LICENSE](https://github.com/adlnet/xAPI-Spec/blob/master/LICENSE) is Apache-2.0. Use the provenance concepts as architectural inspiration only; no LRS dependency, copied implementation, xAPI conformance claim or scoring formula is proposed. A provenance specification cannot establish that an evaluation rubric is valid. See architecture sections 15–16 for our smaller evidence/run/review model and explicit abstention rules. The attempted `openedx/submissions/submissions/models.py` lookup returned 404; no architectural claims rely on that uninspected implementation. Additional source hashes are recorded in the evidence manifest. No maintenance/release recommendation is made for these specification resources.

Initial Honeyville is hand-authored; procedural generation would weaken reproducible layouts without a present need. Cosmetic NPCs use authored routes and simple states. No generic building-construction system, distributed ECS, physics server, second multiplayer stack, or full simulation replay engine is justified by this slice. Replay uses existing authoritative snapshots plus pinned projection versions; exact past movement is intentionally absent. Research identified applicable patterns, not measured capacity or verified absence of vulnerabilities. Retest the exact released dependencies selected during implementation rather than track these default branches.
