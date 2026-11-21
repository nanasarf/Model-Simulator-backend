# Bee World Batch 3A — backend delivery

Implemented 2026-11-14. This batch adds authenticated, session-scoped transient multiplayer presence to the existing ASP.NET Core application. The frontend, simulation equations, classroom joining, decision attribution and authoritative economic persistence remain unchanged. No dependencies or migrations were added.

Educational alignment, 2026-11-20: retain all implemented presence, movement validation and recovery. The [foundations](model-simulator-educational-foundations.md) supersede future economic proximity gating: essential academic actions must work without presence, a controlling lease or a facility visit. The [revised Batch 4A proposal](bee-world-batch-4a-proposal.md) is documentation only and pending approval. The adjacent frontend Batch 3B report records delivered integration with live acceptance still pending; the original frontend handoff and test counts below remain historical.

## Integration and responsibilities

```mermaid
flowchart LR
  Client[Future React / Phaser client] -->|JWT + versioned messages| Hub[WorldPresenceHub]
  Hub --> Access[WorldPresenceAccess]
  Access --> Existing[Identity / SessionReadAccess / frozen manifest]
  Hub --> Store[WorldPresenceStore: lock + bounded rooms]
  Store --> Geometry[Honeyville swept navigation validation]
  Store --> Delivery[WorldPresenceDelivery]
  Delivery -->|revision-bearing events| Peers[Authorized connection roster]
  Cleanup[WorldPresenceCleanup] --> Access
  Cleanup --> Store
  Client -->|Existing HTTP bootstrap| Model[Team-scoped released model projection]
```

`WorldPresenceStore` is a singleton transient state owner using a single lock for membership, lease changes, sequence validation, mutation revisions and snapshot fences. `WorldPresenceAccess` is scoped and reuses Identity and `SessionReadAccess`, reading frozen binding and lifecycle without writing. `WorldNavigationRegistration` declares the one installed navigation binding in the composition root. `WorldPresenceHub` handles connection lifecycle and typed commands. `WorldPresenceLimiter` bounds request admission before database work. `WorldPresenceDelivery` isolates broadcast failures from state mutation. `WorldPresenceCleanup` expires idle membership and checks passive authorization changes. `HoneyvilleGeometry` supplies the reviewed server-owned static collision geometry.

No new abstraction interface was necessary: public protocol records live in Application, state/geometry in Infrastructure, and transport/access composition in API. Existing `SessionReadAccess` is reused; existing simulation/model/projector interfaces are unchanged. Only the Honeyville navigation adapter is implemented; adding another map needs an explicit navigation provider extension rather than assuming its bounds match this map.

The new endpoint is SignalR `/hubs/world`; methods are `EnterWorld`, `MoveWorld`, `RecoverWorld`, `LeaveWorld`. One event, `WorldPresenceChanged`, discriminates joined/moved/updated/left. Read [the complete protocol and frontend integration instructions](bee-world-presence-v1.md) and the [consumer TypeScript contracts](contracts/world-presence-v1.ts).

## Exact change inventory

| File | Change |
|---|---|
| `src/SimulationPlatform.Application/World/PresenceContracts.cs` | New versioned wire records and internal admission record |
| `src/SimulationPlatform.Infrastructure/World/WorldPresenceStore.cs` | New bounded in-memory membership, leases, accepted poses, revisions and recovery |
| `src/SimulationPlatform.Infrastructure/World/HoneyvilleGeometry.cs` | New map bounds and swept collision checks; canonical geometry digest |
| `src/SimulationPlatform.Infrastructure/World/honeyville-navigation-v1.json` | New reviewed 24-collider original Honeyville navigation resource |
| `src/SimulationPlatform.Infrastructure/SimulationPlatform.Infrastructure.csproj` | Embed navigation resource |
| `src/SimulationPlatform.Api/WorldPresenceHub.cs` | New hub, access checks, delivery, request limiter, cleanup and registration type |
| `src/SimulationPlatform.Api/Program.cs` | Register presence components, hub options/path and world-hub query JWT support |
| `tests/Tests.Unit/WorldPresenceTests.cs` | New deterministic clock-based concurrency, movement, membership and recovery tests |
| `tests/Tests.Integration/WorldPresenceAcceptanceTests.cs` | New real SignalR WebSocket/PostgreSQL acceptance tests using existing JWT factory |
| `tests/Tests.Integration/WorldFoundationAcceptanceTests.cs` | Make test class partial to reuse its established private fixtures |
| `docs/bee-world-presence-v1.md` | Versioned protocol, security/trust, recovery and frontend handoff |
| `docs/contracts/world-presence-v1.ts` | Consumer wire types; no frontend application edits |
| `docs/bee-world-batch-3a.md` | This implementation report |
| `docs/bee-world-architecture-proposal.md` | Link the implemented Batch 3A protocol and its deliberate deviations |
| `docs/bee-world-backend-audit.md` | Link current implementation, preserving the historical audit |

Pre-existing changes in `docs/classroom-session-workflow.md`, `EfClassroomWorkflow.Lobby.cs`, and `ClassroomSessionLobbyTests.cs` were present before this batch and preserved. They are not attributed to this implementation.

## Design choices and deviations

The original proposal anticipated team rooms and fixed-step direction-intent integration. The Batch 3A assignment explicitly requests shared session presence and position messages. This implementation shares only public poses/team IDs across authorized session participants and accepts bounded position proposals using server time plus swept static geometry. Economic projections remain team scoped. It does not implement a second physics loop or claim that position plausibility proves user intent. No economic actions are proximity gated.

A dedicated world hub reuses the existing authentication pipeline and session authorization while keeping movement payload/concurrency limits and disconnect state independent of the existing session invalidation hub. Server-owned connection lists replace SignalR groups for public presence delivery, avoiding group membership as an authorization boundary. New navigation registration references the installed binding only in Program; generic wire contracts and the store contain no economic equations or model state.

Full snapshots supply recovery; no retained delta history, movement outbox, database writes or persistent presence tables are needed. Transient revisions are ordered state mutations, unlike the existing economic hashes. Single-process ownership is explicit. Reconnection retains a position only while another valid transport keeps the actor present; otherwise it respawns at the server spawn.

## Validation

Final Release validation: build passed, **123 unit tests**, **6 architecture tests**, and **132 integration tests** passed (261 total, zero failures/skips). The final PostgreSQL/container integration run took 1m42s. Coverage includes deterministic serialization, unique per-account IDs, multiple tabs, controlling leases, stale/duplicate sequence rejection, finite coordinates, movement rate and speed, boundary/swept collision, valid spawn, isolation, expiry and capacity, concurrent 30-player revisions, authenticated real WebSocket entry/recovery/movement, pause/resume, participant removal, Identity role revocation, completion cleanup, unsupported binding, disconnect/re-entry and explicit exit preserving classroom participation.

Commands used:

```powershell
dotnet build SimulationPlatform.slnx --configuration Release --no-restore
dotnet test tests/Tests.Unit/Tests.Unit.csproj --configuration Release --no-build --no-restore
dotnet test tests/Tests.Architecture/Tests.Architecture.csproj --configuration Release --no-build --no-restore
dotnet test tests/Tests.Integration/Tests.Integration.csproj --configuration Release --no-build --no-restore -- xUnit.ParallelizeTestCollections=false
```

Build reported the pre-existing two NU1903 high-severity advisories for SSH.NET 2024.2.0 and one existing xUnit2002 analyzer warning in `AiMvp1PublishAcceptanceTests.cs`. No dependency was changed. `git diff --check` found no whitespace errors; Git reported existing LF/CRLF conversion notices. The initial role-revocation test exposed a fixture-only omission of email; setting the existing test user's email before `UserManager` validation resolved it, without changing production identity behavior.

The full backend suite also exercises the existing model execution, role authorization, transaction, idempotency, outbox, bootstrap, attribution and architecture contracts. Collections are serialized for the PostgreSQL suite using its established `xUnit.ParallelizeTestCollections=false` setting. No claim of measured classroom network capacity is made by the deterministic 30-player store test.

## Remaining work and risks

The frontend agent must adopt the versioned hub types, install handlers before entry, reconcile accepted positions, enforce lease ownership, align local navigation with the server geometry, implement bounded gap recovery/heartbeat, and leave/dispose on route changes. Batch 3A itself changes no frontend file.

Before production rollout, measure realistic 20–30-user network traffic and database-read cost, test slow transports/proxy timeouts, and review operational rate limits. Every accepted operation currently rechecks database-backed authorization; there is no permission cache. No horizontal scaling is supported. Passive revocation is sweep based; database failure may evict visual presence. Dynamic geometry, facility zones, proximity authorization, persistent positions, movement replay and multi-instance room ownership remain future work. Existing package advisory warnings are reported with test results; no new package was introduced.
