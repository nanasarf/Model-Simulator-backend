# Honeyville: research-backed architecture proposal

Status: architecture baseline, 2026-11-07. Subsequently authorized [Batch 1 backend foundation](bee-world-batch-1.md), [Batch 2 local Honeyville frontend](bee-world-batch-2.md), and [Batch 3A backend presence](bee-world-batch-3a.md) are implemented. The [presence v1 protocol](bee-world-presence-v1.md) supersedes section 8's proposed team-room/direction-intent transport for this batch: public presence is session scoped and position proposals receive server-time speed and swept geometry validation. Multiplayer frontend wiring, durable economic world deltas and assessment phases remain future work. Read with the [repository audit](bee-world-backend-audit.md), [twelve-repository research report](bee-world-open-source-research.md), and [source evidence manifest](bee-world-research-evidence.json).

**Governing update, 2026-11-20:** [Educational foundations](model-simulator-educational-foundations.md) supersede conflicting earlier assumptions. Essential academic actions and information must be available without movement, presence, proximity, a world epoch, assets or a successful projector. Existing movement validation remains intact. [Nectar Market design](honeyville-nectar-market-scenario-design.md) and the [revised Batch 4A proposal](bee-world-batch-4a-proposal.md) are pending approval; Batch 4A is not implemented. The adjacent frontend Batch 3B report records delivered presence integration with live acceptance still pending. Earlier diagrams, API sketches and phase numbering below are design history, not current implementation contracts or approval to add features.

Implementation update, 2026-11-21: [Batch 4A backend delivery](bee-world-batch-4a.md) implements the subsequently authorized laboratory integration, including binding/objectives, ordinary HTTP quotations, safe workspace and released results. It changes no market equations or presence contract and does not implement the unresolved D3 amendment/fixed-unit policy or proceed to Batch 4B. Dated proposal/approval statements above and below describe their original stages; the delivery report is the current implementation reference.

Implementation update, 2026-11-26: the approved [Batch 4C delivery](bee-world-batch-4c.md) adds explicit gameplay-v2 unit confirmation slots and audited instructor correction before execution. This supersedes earlier unresolved D3/no-correction proposals for the new opt-in policy only; v1/frozen scenarios, model equations and presence remain unchanged. The [v2 HTTP guide](bee-world-paired-quotation-v2.md) is the current consumer handoff.

| Requested deliverable | Location |
|---|---|
| 1. Existing backend audit | [Audit: actual paths, interfaces, pipeline, permissions and gaps](bee-world-backend-audit.md) |
| 2. GitHub research report | [Twelve repository evaluations and licensing evidence](bee-world-open-source-research.md) |
| 3. Technology decision matrix | Research report, Decision matrix and Maintenance evidence |
| 4. Architecture diagrams | This proposal, sections 1, 4, 5 and 6 |
| 5. Proposed interfaces | This proposal, sections 2–4 |
| 6. Database and API plan | This proposal, sections 5–9 |
| 7. Game-world implementation plan | This proposal, section 10 |
| 8. Integration roadmap | This proposal, sections 11–13 |
| 9. First coding batch | This proposal, section 14; proposed only |
| Individual attribution and performance evaluation extension | Audit section 10; this proposal sections 15–16, including database/API contracts and an attribution-first batch |

## Recommended decision

Extend the existing modular monolith with a derived world read model and a bounded in-memory presence service. Keep `ISimulationModel`, `IClassroomWorkflow`, action submission, instructor execution, scenario publication, and outbox. Adopt Phaser in the existing React frontend and Tiled/LibreSprite as external authoring tools. Adapt Colyseus room/reconnect concepts, Flecs composition concepts and Mindustry definition/instance/feedback separation; install none of those three runtimes.

The smallest academically honest slice is a **round-based, team-isolated Nectar Market**: buyer and seller bees submit existing bids/asks at a market building; the instructor clears existing model rounds; the board and trade activity reflect released calculated outcomes. There are no instant purchases, personal balances or persistent stock claims in model 1.0.0. A shared 30-person market, construction, production accounting and unrestricted economic exploration require separately reviewed model/scenario work.

Individual performance evaluation is a separate, optional, read-only consumer of attributed decision evidence. Team/country outcomes are context, not an individual grade. Sections 15–16 extend this proposal with evidence requirements, model-specific evaluator registration, private feedback, auditable instructor review and an attribution-first implementation track. Numerical rankings and leaderboards remain disabled until scoring validity is established.

Phaser version is a conditional decision: current inspected template pins 4.0.0; existing frontend has no Phaser. First validate a pinned stable Phaser 4 build with the existing React19/Vite6/TS5.9 stack, browsers and target laptop. If a concrete regression blocks that spike, evaluate a pinned Phaser3 release and matching examples; do not silently upgrade the frontend or assume default-branch examples match a release.

## 1. Integration and boundaries

```mermaid
flowchart LR
  RE[React: forms, HUD, accessibility] <--> BR[Typed per-world bridge]
  BR <--> PH[Phaser: scene, map, input, camera, animation]
  RE --> API[ASP.NET APIs: identity and resource authorization]
  PH --> PN[SignalR movement intent]
  PN --> PR[In-memory instance presence and navigation validation]
  API --> WF[Existing IClassroomWorkflow and scenario rules]
  API --> SA[Existing SubmitActionHandler]
  WF --> ER[Existing ExecuteRoundHandler]
  SA --> DB[(Existing PostgreSQL authoritative state)]
  ER --> MR[ISimulationModel: pinned mathematical implementation]
  MR --> ER
  ER --> DB
  DB --> OB[Existing transactional outbox]
  OB --> HUB[SessionHub invalidation]
  HUB --> RE
  DB --> WS[Authorized released-source selection]
  WS --> WP[Optional registered IWorldProjector]
  WP --> WC[(Derived world snapshots and deltas)]
  API --> WC
  WC --> RE
  PR --> PH
```

The Model Runtime remains the existing model interface. Scenario Orchestrator means the existing manifest/workflow/rule services, extended with binding validation, not a competing orchestrator. World Projection is an optional adapter to presentation components. Renderer is exclusively browser-side. Multiplayer authority remains ASP.NET/SignalR. The extension registry is composition-root registrations plus immutable data catalogs, not runtime plugin upload.

Suggested additive placement:

- `SimulationPlatform.Simulations.Core/World/`: generic immutable DTOs and pure projector contract, no economic references or renderer types.
- `SimulationPlatform.Application/World/`: authorized world query and interaction orchestration, version compatibility selection, bounded projection policy.
- `SimulationPlatform.Simulations.Economics/CompetitiveMarket/World/`: market-specific projector, public-field allowlist and target/action binding validation.
- `SimulationPlatform.Infrastructure/World/`: template catalog, derived-cache persistence, bounded presence rooms and navigation checks.
- `SimulationPlatform.Api/WorldEndpoints.cs`: HTTP mapping; extend existing hub through thin methods. Move hub types out of Program only as a separate behavior-preserving refactor if necessary.
- Frontend `features/world/`: bridge, network adapter, entity registry, scenes, HUD integration. No backend write to that sibling repository in this research phase.

No new production project is necessary initially. Architecture tests must keep Domain/Application/Infrastructure free of economics references and keep universal contracts free of Phaser and discipline-specific concepts.

## 2. Generic world representation

Use a sparse entity dictionary with explicit optional components. This adopts ECS-style composition without an ECS scheduler or native storage. Stable entity IDs come from published content keys, e.g. `market.hall`, not regenerated GUIDs. A prefab is an allowlisted frontend visual recipe referenced by key; it is not an executable class name received from a scenario.

| Concept | Contents / authority |
|---|---|
| World template | Immutable map/prefab/region/interaction definitions, schema and content version, hash, supported projectors and asset packs |
| World binding | Exact template/projector/asset versions plus target→scenario-action links; published and frozen with scenario |
| World instance | Session + team for initial slice; later explicit shared/region partitions only where the model supports them |
| Entity | Stable ID, kind, region, transform, visual key, optional indicators; generic actor/building/resource/vehicle/zone/effect kinds |
| Region | Stable region ID, bounds and allowed connections; supports future multi-hive layouts independently of economics |
| World snapshot | Complete derived public instance state at a revision, binding identity, source stamp; excludes poses and private decisions |
| World delta | Base and next revision, source stamp, entity upserts/removals, bounded cues; ordered within one stream |
| Cue | Optional transient presentation hint derived from released outcomes; stable ID and bounded duration; never updates mathematics |
| Interaction | Optional facility entry point to an existing scenario action/UI schema; the same academic action is accessible outside the world; eligibility is identity/role/phase based |
| Presence | Ephemeral actor pose/heading/animation/presence sequence; server accepted, not simulation truth or PostgreSQL frame log |

Keep static tile layers in immutable assets, not in every snapshot. Initially use flat entities plus region IDs; allow optional visual parent references later with acyclic validation. Do not duplicate Phaser's scene graph on the server. A simple immutable collision grid and zone rectangles support navigation/proximity; introduce a spatial index only after measurements justify it. Author non-rectangular visuals freely, but initially compile only a documented collision subset into equivalent supported cells/rectangles.

Avoid a `Dictionary<string, object>` component sandbox: use known schemas and reject unknown component types, oversized text and unknown prefab/indicator keys. Registry metadata declares supported model/version, projection version, world schema, compatible template and asset pack ranges. Publishing resolves ranges to exact versions. No compatible projector means the existing console remains usable; no automatic economics-shaped fallback for other disciplines.

## 3. Proposed C# contracts

Illustrative contracts for review; namespaces/usings assume Core plus `System.Text.Json`. All JSON values are cloned or backed by explicitly owned documents. All identifiers/limits are validated at the application boundary. These do not duplicate `ISimulationModel`, assignment, scenario, or action contracts.

```csharp
public sealed record WorldBinding(
    string TemplateId, string TemplateVersion, string TemplateHash,
    string ProjectorId, string ProjectorVersion,
    string AssetPackId, string AssetPackVersion, int SchemaVersion,
    IReadOnlyList<WorldInteractionBinding> Interactions);

public sealed record WorldInteractionBinding(
    string Id, string TargetEntityId, string ActionCode,
    string PayloadSchemaId);

public sealed record WorldStream(Guid SessionId, Guid TeamId, string Epoch);
public sealed record WorldTransform(decimal X, decimal Y, decimal Rotation);
public sealed record WorldRegion(string Id, decimal X, decimal Y,
    decimal Width, decimal Height);
public sealed record WorldVisual(string PrefabKey, string VariantKey);
// Decimal text prevents precision loss when mapped to JavaScript.
public sealed record WorldIndicator(string Key, string Value, string UnitKey);
public sealed record WorldEntity(string Id, string Kind, string RegionId,
    WorldTransform Transform, WorldVisual Visual,
    IReadOnlyList<WorldIndicator> Indicators);
public sealed record WorldCue(string Id, string Kind, string EntityId,
    int DurationMs, string? Magnitude);

// Built only from authorized, released, allowlisted model data.
public sealed record WorldProjectionContext(
    WorldBinding Binding, int RoundNumber, string Phase,
    JsonElement PublicModelView, string SourceStamp);
public sealed record WorldProjectionResult(
    IReadOnlyList<WorldRegion> Regions,
    IReadOnlyList<WorldEntity> Entities,
    IReadOnlyList<WorldCue> Cues);
public interface IWorldProjector
{
    string Identifier { get; }
    string Version { get; }
    bool Supports(SimulationModelDescriptor model, WorldBinding binding);
    ValueTask<WorldProjectionResult> ProjectAsync(
        WorldProjectionContext context, CancellationToken ct);
}

public sealed record WorldSnapshot(WorldStream Stream, string Revision,
    string SourceStamp, WorldBinding Binding,
    IReadOnlyList<WorldRegion> Regions, IReadOnlyList<WorldEntity> Entities);
public sealed record WorldDelta(WorldStream Stream, string BaseRevision,
    string Revision, string SourceStamp,
    IReadOnlyList<WorldEntity> Upserts, IReadOnlyList<string> RemovedIds,
    IReadOnlyList<WorldCue> Cues);
public sealed record AvailableWorldInteraction(string Id, string TargetEntityId,
    string ActionCode, string PayloadSchemaId, bool Enabled, string? ReasonCode);
// Team/user/capabilities are resolved on the server, not supplied here.
public sealed record SubmitWorldInteractionRequest(
    string InteractionId, string TargetEntityId, Guid RoleAssignmentId,
    int ExpectedRound, string ExpectedPhase, string StreamEpoch,
    string ExpectedRevision, JsonElement Payload);
public sealed record MoveIntent(string StreamEpoch, long Sequence,
    decimal DirectionX, decimal DirectionY);
```

`IWorldProjector` maps views, not model transitions. `Supports` is a compatibility check over registered code, not permission. The application owns revisions, structural validation, diffs and persistence; projector output cannot allocate revisions or submit actions. Public view construction belongs to model-specific code and must exclude private fields even if `GenerateVisibleStateAsync` contains them. The existing model visibility method is reused where safe; it is not enough alone for a team-broadcast world because it can include role-dependent data.

One proposed `IWorldProjectionRegistry.Resolve(model, binding)` suffices for adapters. Use normal DI for services and catalog records for templates/assets/capability requirements; capabilities remain the scenario's existing codes. A new world-session aggregate or universal economy API is unnecessary.

## 4. Proposed TypeScript contracts and ownership

Generate HTTP DTOs from OpenAPI once C# contracts are approved; maintain a checked schema for hub events, generate types from the same DTO definitions, and add serialization fixtures to CI. These illustrative discriminated types show protocol shape, not a hand-maintained second authoritative schema.

```typescript
type Revision = string; // canonical unsigned decimal string, compare with BigInt
type DecimalText = string;
type Stream = { sessionId: string; teamId: string; epoch: string };
type Indicator = { key: string; value: DecimalText; unitKey: string };
type Entity = {
  id: string; kind: string; regionId: string;
  transform: { x: number; y: number; rotation: number };
  visual: { prefabKey: string; variantKey: string };
  indicators: Indicator[];
};
type WorldDelta = {
  stream: Stream; baseRevision: Revision; revision: Revision;
  sourceStamp: string; upserts: Entity[]; removedIds: string[];
  cues: { id: string; kind: string; entityId: string;
    durationMs: number; magnitude: DecimalText | null }[];
};
type WorldBootstrap = {
  protocolVersion: 1; snapshot: WorldSnapshot;
  assetManifestUrl: string; navigationHash: string;
  presenceEpoch: string; serverTimeMs: number;
};
type WorldSnapshot = {
  stream: Stream; revision: Revision; sourceStamp: string;
  binding: WorldBinding; regions: WorldRegion[]; entities: Entity[];
};
// WorldBinding and WorldRegion are generated from C# DTOs above.
type PresenceBatch = {
  stream: Stream; presenceEpoch: string; tick: number;
  actors: { actorId: string; x: number; y: number;
    direction: number; animationKey: string; ackInputSequence: number }[];
};
type WorldRecovery =
  | { kind: 'deltas'; deltas: WorldDelta[]; throughRevision: Revision }
  | { kind: 'snapshot'; snapshot: WorldSnapshot };
type WorldBridgeEvent =
  | { type: 'scene-ready' }
  | { type: 'target-focused'; entityId: string | null }
  | { type: 'snapshot'; snapshot: WorldSnapshot }
  | { type: 'delta'; delta: WorldDelta }
  | { type: 'availability'; online: boolean; readOnly: boolean };
```

World coordinates are bounded visual numbers; economic values use decimal strings. Postgres/C# revisions use bigint/long and serialize as strings, never unsafe JS numbers. All wire property names use camelCase. Immutable binding hashes and epoch are opaque strings. Validate payloads at runtime; TypeScript alone provides no network validation.

```mermaid
sequenceDiagram
  participant R as React world route
  participant N as Existing network adapter
  participant P as Phaser scenes
  R->>N: authorize, join instance, bootstrap and recover
  R->>P: create once; attach scoped typed bridge
  N->>P: validated snapshot/deltas
  P->>R: target-focused(entityId)
  R->>N: GET available interactions
  R->>N: submit authorized form with idempotency key
  N-->>R: accepted submission (no invented result)
  N-->>P: released model outcome after recovery
  R->>P: unmount: remove named listeners, destroy game
  R->>N: leave instance, dispose owned connection
```

React retains briefing, form validation, accessible tables/charts, instructor controls and query state. Phaser retains sprites/animation/prediction and can interpolate network state without React renders. Mount cleanup removes only owned callbacks, cancels inflight requests and destroys scene resources. Text input/modal focus stops movement input. Test StrictMode and rapid route switches. Existing connection lifecycle can be extended; avoid a second independent reconnect authority.

## 5. Scenario binding and database plan

Individual evaluation additionally needs optional frozen assessment policy/objectives and append-only evidence/evaluation/review records, described in section 15.6. Those records are independent of world caches and do not duplicate model outcomes.

```mermaid
flowchart LR
  D[Existing scenario draft] --> V[Existing validation plus world compatibility checks]
  T[Immutable template, nav, prefab and asset catalog] --> V
  V --> S[Existing published ScenarioManifest plus optional World binding]
  S --> F[Existing frozen session manifest and hash]
  F --> I[Session plus Team world instance]
  I --> M[Released authoritative source snapshot]
  M --> P[Pinned projector]
  P --> W[Derived world revision/cache]
```

Add an optional trailing `WorldBinding? World = null` to `ScenarioManifest`. Legacy deserialization defaults to null; no world behavior or required assets for old manifests. Preserve old stored JSON/hash bytes; calculate new hashes only for new publications, not by reserializing historical rows. Extend blueprint/adapters and manual publication validation to round-trip the binding. Do not overload unchecked `Presentation` JSON as security policy.

World-template and asset manifests initially live as versioned, reviewed repository content deployed with the app. This avoids a world-authoring CRUD subsystem. A future database catalog can reuse the same identifiers/hashes without changing session authority. Freeze exact content hashes in existing session manifest, not a duplicate session table.

Proposed later migration `AddWorldProjectionCache` creates only derived records under schema `world`:

| Table | Proposed columns / constraints |
|---|---|
| `instances` | session_id, team_id, epoch, binding_hash, current_revision bigint >=0, source_stamp, snapshot_json jsonb, updated_at; PK(session_id,team_id,epoch), one active epoch per instance; composite team/session FK or equivalent validated ownership constraint |
| `deltas` | same stream key, base_revision, revision, source_stamp, payload_json, created_at; unique(stream,revision), revision=base_revision+1; FK to instance |
| `checkpoints` (defer unless measured need) | stream, revision, source_stamp, snapshot_json; unique stream/revision, accelerates historical world replay |

No rows for every sprite/frame; no wallet, duplicated scenario or new action-submission table. Retain existing model snapshots as durable replay inputs. Delta log is a bounded recovery cache: initially 128 revisions per instance or 24h, whichever is smaller; older clients receive full snapshots. Cache deletion/rebuild must not change mathematical state. Template/assets/projector binaries must remain available for historical replay or report an explicit version-unavailable state.

Migration must be additive, create indexes/FKs/checks, be exercised on empty and existing PostgreSQL databases, and have an explicit cache-only rollback. Do not edit the current uncommitted lifecycle migrations. Defer cache migration until the contract/projection batch proves stable.

## 6. Revision, projection, failure and recovery protocol

**Initial authority rule:** world rendering is derived from the same released source that authorized HTTP recovery may reveal. The source selection includes snapshot ID/round, lifecycle/release phase, frozen binding hash and relevant presentation controls. Build a canonical `SourceStamp` from those identities; do not use session.Version, event.Sequence or outbox timestamp as a contiguous world revision.

Public world state is identical for all authorized members of one team instance. Private valuation/decision data and availability remain separately authorized HTTP responses. Future private world layers require separate audience stream/cache keys; never cache one principal's view under a team-wide key. Initial instructor spectating explicitly chooses a team and is read-only.

Initial delivery uses existing `SessionStateChanged` invalidation plus HTTP snapshot/delta recovery. This is safer and smaller than publishing raw model or private data through the existing session-wide group. Presence is the only initial high-rate push. Add `WorldRevisionAvailable` later as a public instance-scoped invalidation, or `WorldDeltaCommitted` only once ordering/privacy tests pass.

Lazy materialization is acceptable for the first slice: an authorized world read ensures the derived cache is current, but changes no scenario/model state. Select a released source in a consistent database read; calculate the bounded deterministic projection; serialize publication per instance with a row lock/compare-and-swap. Recheck the source identity in the publication transaction; discard/retry boundedly if it changed. Commit derived snapshot, consecutive delta and revision atomically. Duplicate requests with the same source do not allocate another revision. Different concurrent materializers cannot fork the chain. Establish a documented lock order to avoid deadlocks.

The economical command transaction commits independently. **No projector runs inside round execution's transaction.** A timeout, invalid prefab, projector exception or cache outage leaves that model result committed; existing console/recovery still works. Return a world-unavailable status with the last valid revision if available, structured diagnostics and correlation ID; do not mark stale results as current. Start with 100ms projection budget, 5,000 entities and a 256KB uncompressed snapshot soft target; tune from measurements and enforce hard payload limits. These are proposed limits, not measured capacity.

```mermaid
sequenceDiagram
  participant I as Instructor
  participant E as Existing execution handler
  participant DB as PostgreSQL
  participant O as Outbox
  participant C as Client
  participant W as World query/materializer
  I->>E: execute team round
  E->>DB: serializable model snapshot + execution + outbox
  DB-->>E: commit
  O->>C: SessionStateChanged (may duplicate/reorder)
  C->>W: recover since stream/revision
  W->>DB: select released source consistently
  W->>W: deterministic pinned projection
  W->>DB: recheck source; lock/CAS instance; publish next revision
  W-->>C: contiguous deltas or complete snapshot
```

Client algorithm:

1. Authorize and join instance notifications first; buffer/coalesce invalidations. Fetch bootstrap containing snapshot at revision R and binding/nav hashes.
2. Apply full snapshot atomically; fetch recovery again if an invalidation arrived during bootstrap. On reconnect, re-authorize, rejoin, and recover. A low-frequency check while online (e.g. 15s, foreground only) covers lost invalidations and process restarts.
3. Apply delta only when stream/epoch matches and `baseRevision == localRevision`. Ignore revisions <= current; a higher base is a gap. Recover from current revision; if retention/epoch mismatches, replace with full snapshot. Bound buffer and recovery retries.
4. Coalesce updates during loading; after recovery repeat only if a newer invalidation occurred. Abort responses for old routes/teams/authorization generations. Clear private menus/state on role/membership changes even if no public revision changed.
5. Cue IDs include stream/revision/entity/effect index. Deduplicate within a bounded LRU; snapshots never replay old transient cues. Intermediate revisions may be coalesced by lazy materialization, so recovery promises latest correctness, not every cosmetic animation.

On network failure disable new actions, retain labeled last-known world and permit safe local camera/menu use. On revocation remove group membership, presence and private state; HTTP remains authority even before eviction arrives. After backend restart, committed world cache survives, ephemeral presence gets a new presence epoch and starts at validated spawn points. Replays reproject historical released model snapshots with frozen content; they do not reconstruct original movement or unreleased private decisions.

```mermaid
flowchart LR
  H[Existing model snapshot history] --> A[Authorized historical source selection]
  B[Frozen manifest and exact projector/template versions] --> A
  A --> P[Deterministic projection]
  P --> V[Read-only historical world]
  D[Current derived snapshot plus retained deltas] --> R[Reconnect recovery]
  G[Gap or expired cache] --> F[Fresh full snapshot]
  F --> R
```

## 7. Deny-by-default interaction path

An interaction menu is a suggestion, not an authorization token. Optional facility metadata can point to an existing scenario action/form, but the academic command is resolved from the frozen scenario and current assignment, not granted by a building or world binding. Client does not select model, capabilities or arbitrary code to execute. The same essential form and information remain available through the non-spatial session workspace.

Required checks at submission:

1. Claims identity, active participant episode, matching session/team, current unrevoked assignment, Running status and non-read-only mode.
2. Frozen scenario, enabled academic action and model compatibility. Optional facility metadata must resolve safely when used, but missing world binding/projector/target/presence must not deny the same essential action through the conventional session UI.
3. Existing required capability, action phase, rule count/preconditions; reject stale expected round/phase before accepting into a different round.
4. Equivalent non-spatial access and scenario-defined decision opportunity; do not require avatar proximity, presence lease, movement epoch or successful rendering for essential decisions.
5. Existing model payload validation and invariants; atomically persist via existing submission/idempotency services.

Reuse the existing HTTP action contract internally through a shared authorized application service, not an HTTP call from one endpoint to another. Extract current endpoint membership/status checks into that boundary so world/hub/future callers cannot bypass them. Preserve existing authorization behavior and keep instructor shock commands separate.

The canonical `/actions` route remains an equitable academic path, not a bypass to be closed by world gating. Share academic identity/membership/role/phase/model validation across transports. Essential Nectar Market submissions must not require facility context or return world-context-required merely because a student uses the session workspace. Instructor commands retain explicit ownership checks. A future academically justified spatial model requires separate approval and an equitable alternative; no such exception is enabled here.

For requests, retain existing user/key scope and payload deep comparison. Review additive expected round/phase context for opt-in scenario commands and carry it consistently through validation and retry equivalence. Do not make economic identity depend on which facility or menu opened the same form. A repeat of an accepted identical request returns its original receipt after current read-access authorization. A changed request/key pair conflicts; revocation must not expose an old receipt to an unauthorized principal. Exact additive contracts await Batch 4A approval.

Expected revision is an optimistic UI freshness signal; refresh if relevant preconditions changed, rather than reject all requests merely because an unrelated board indicator changed. Expected round/phase and server validation prevent decisions leaking into later rounds. Transactionally re-read membership/assignment/phase with submission persistence to close precheck races. Use trusted server state for target capacity/resources; client fields are never authority.

For initial market order counts, add an explicit scenario rule (e.g. one bid/ask per assignment per round) if that is the chosen teaching assumption. Distinguish duplicate-key retry from a genuinely new order. Any future instant purchase requires model-supported settlement and database concurrency tests; visuals do not supply this feature.

## 8. Movement, presence and SignalR contracts

Use per-(session,team) instance rooms in the current process. Start with 20–30 students per classroom spread over valid teams. Server checks active participant/team on join and rechecks admission on movement/action boundaries using revocation-aware state. Never trust client group names/team IDs. Add a separate `world:{session}:{team}:{epoch}` group after authorization; retain the existing session group for harmless invalidation. Instructors may spectate only owned instances.

Client predicts movement immediately in Phaser and sends normalized direction intent, not authoritative x/y or client elapsed time. Server integrates accepted intent at a bounded fixed step using server monotonic time and the hash-bound collision grid. This is small navigation validation for game rules; Phaser remains responsible for visual physics/rendering. Stop on stale input/disconnect; reject non-finite/out-of-range direction, old/duplicate sequence, excessive rates and wrong epoch. Cap sequence jumps and use a new input generation on reconnect. Actor animation/heading are derived from accepted motion, with allowlisted cosmetic state.

Proposed initial settings: 10Hz client intent, 20Hz server navigation step, 10Hz coalesced pose batches; server movement speed/map bounds from template, not client. Per-connection token bucket plus per-user cap prevents multiple connections multiplying speed. One controlling connection per user per instance; newest authorized lease supersedes previous control. Interpolate remote actors over roughly 100–150ms and reconcile local accepted poses; do not block input on a round-trip. These values require measured tuning.

Movement integrity remains useful independently of academic permission: validate speed, swept static geometry, sequences and leases under the implemented presence v1 protocol. The earlier economic proximity prerequisite is withdrawn under the educational foundations. Nectar Market actions must remain available without any pose or controlling lease; proximity can suggest an optional panel, not grant academic opportunity. Any future explicitly spatial academic mechanism needs separate model/fairness approval.

All queues are bounded. Slow clients receive latest pose batches rather than accumulating every step. SignalR sends use deadlines and per-client/room failure isolation; a blocked client must not stall all rooms. Movement does not use PostgreSQL/outbox. Expire disconnected actors after e.g. 15s grace, empty rooms after 60s, and clean up on participant removal/session completion. Configure rate and message-size limits; do not let an unauthenticated request allocate rooms. Begin with a single API instance, no backplane. Horizontal scale later needs explicit room ownership; a Redis SignalR backplane alone does not synchronize authoritative pose state.

| Hub method/event | Direction | Contract / behavior |
|---|---|---|
| Existing `JoinSession`, `LeaveSession` | client→server | Existing authorization and session invalidation |
| `JoinWorld(sessionId, knownEpoch?)` | client→server | Resolves own team; spectator team allowed only through owned instructor request; returns stream/presence metadata; no secret state |
| `LeaveWorld(sessionId)` | client→server | Releases control lease/presence subscription |
| `MoveWorld(sessionId, MoveIntent)` | client→server | Bounded, sequenced direction input, accepted controlling connection only |
| Existing `SessionStateChanged` | server→client | Invalidation; causes coalesced HTTP recovery |
| `WorldPresenceBatch` | server→instance | Stream, presenceEpoch, tick, accepted poses and input acknowledgements |
| `WorldPresenceReset` | server→instance | New transient generation; discard stale interpolation/input buffers |
| Existing `SessionAccessRevoked` | server→user | Immediately clear menus/private data; detach world presence too |
| `WorldRevisionAvailable` (later) | server→instance | Public stream/revision hint, not role/private data |
| `WorldDeltaCommitted` (deferred) | server→instance | Exact same public delta schema as HTTP, duplicate/gap handling mandatory |

Existing outbox is used for committed lifecycle/results notifications and future cache revision notifications when justified. Do not emit outcome cues before model commit, and do not assume outbox order. Hub JWT query-token handling must remain restricted to hub routes; avoid access-token logging and test expiry/revocation behavior.

## 9. HTTP plan and versioning

Individual decision history, private feedback and instructor evaluation/review APIs are additive and specified in section 15.7. Their authorization is independent of world presence; no individual assessment data is broadcast to an instance group.

Routes below are historical future sketches under `/api/v1`, not the current Batch 4A scope. Essential academic submissions retain the canonical `/actions` route without required world context. Authenticate every query and derive allowed instance from current membership; return existing not-found convention for foreign resources. Response cache headers are private/no-store for principal-dependent data. Asset paths may be public only when they contain no scenario secrets.

| Endpoint | Semantics |
|---|---|
| `GET /sessions/{id}/world/bootstrap` | Authorized binding, immutable asset/nav references, public snapshot, protocol and presence generation; fail closed on incompatible binding |
| `GET /sessions/{id}/world/snapshot` | Latest released public snapshot plus source freshness; instructor team query is explicitly ownership-checked |
| `GET /sessions/{id}/world/recovery?epoch=E&afterRevision=R` | Contiguous retained deltas through a stated revision, else full snapshot; page/count/byte limits and stable through revision |
| `GET /sessions/{id}/world/entities/{entityId}/interactions` | Live per-principal availability/reason codes/schema references; no grant from client location |
| `POST /sessions/{id}/world/interactions` | Deferred optional presentation adapter, not required for Batch 4A; essential academic actions retain equivalent non-spatial access through `/actions` |
| `GET /world/templates` | Approved compatible catalog metadata, bounded/paginated; excludes private scenario data |
| Existing `/sessions/{id}/commands/pause`, `/resume`, `/advance-phase` | Instructor simulation controls; no duplicate world economic control API |
| `POST /sessions/{id}/world/commands/reset-presence` (later) | Owned instructor, audited/idempotent, accepted spawn reset only; never resets model state |

A generic payload-schema key references a deployed model-owned JSON schema; form schema does not replace backend validation. Explicit status map: 400 malformed envelope; 401 authentication; existing 404 foreign/missing; 409 stale round/phase/idempotency/concurrency; 422 denied/precondition/model errors consistent with current API; 429 throttled; 503 unavailable projection. Avoid mapping new errors accidentally to 500. Add typed ProblemDetails codes and OpenAPI response definitions.

Protocol version, world schema version, model version, template version, projector version, asset version and stream epoch have different meanings. Breaking wire schema gets a new protocol/API contract; breaking model behavior gets a new model version; changing template/projector creates a new binding/epoch, never mutates a running scenario silently. No projection code travels in user-authored JSON.

## 10. Honeyville map, art and observable behavior

First map: a finite orthogonal 64×48 grid with 32 world units per tile, one town region and walkable roads. Tile art resolution can differ (e.g. 16px prototype art at integer scale). These are proposed production constraints, not existing assets. Tiled source is the functional map definition; compile/export JSON, not one background illustration.

Layers: Ground, Roads, GroundDetails, Buildings, AboveActors/Canopy, Decorations; object layers: SpawnPoints, InteractionZones, Regions, NavigationCollision. Named objects carry stable `entityId`, `prefabKey`, `interactionId`, `regionId`; bindings resolve action codes. Ground and static buildings stay cached; actors sort by foot Y, roofs/trees use explicit above layers. Camera follows the bee with bounded smoothing and zoom limits; local avatar collision hull is smaller than wing art.

Place residential hives around a central market square, a nectar field, processing facility, town hall, bank, laboratory and port silhouette. **Only market decision targets and learning-information displays are functional in the first scenario.** Future facilities remain clearly informational/scenario-disabled; they do not imply available actions, fabricated production or purchasable upgrades. Every spawn must reach market and exits in navigation validation. Roads carry cosmetic NPC routes; no NPC decisions alter model state.

```json
{
  "name": "market-interaction",
  "type": "WorldInteractionZone",
  "x": 768, "y": 640, "width": 96, "height": 64,
  "properties": [
    { "name": "entityId", "type": "string", "value": "market.hall" },
    { "name": "interactionId", "type": "string", "value": "market.submit-order" },
    { "name": "regionId", "type": "string", "value": "town" }
  ]
}
```

Importer validates all references, supports multiple tilesets, normalizes offsets/origins, rejects unsafe external URLs and generates the shared navigation hash. Prefab recipes map stable keys to spritesheets, colliders, interaction outlines and allowed indicator anchors; backend never chooses frame filenames dynamically from untrusted metadata. Asset loading failure shows a neutral placeholder, disables dependent actions if geometry/template integrity is uncertain, and leaves existing accessible console available.

Bee sprite pipeline: one palette and adult-oriented restrained silhouettes, consistent scale and foot anchor, idle/walk four or eight directions plus brief interaction frames. Export sheet PNG and frame metadata from LibreSprite, retain editable sources and licenses. Avoid per-avatar texture duplication; reuse atlas frames and tint only where readable. Soft shadows/lighting are optional and bounded; reduced-motion setting disables decorative motion and intense cue effects.

| Model source | Visible consequence | Explicit limit |
|---|---|---|
| Accepted current user's bid/ask submission | React receipt/pending-order panel | No cleared-price claim yet; no other player's private order |
| Released `lastResult.Price` and `QuantityExchanged` | Market board and chart with round/method labels | Values come from model; price label awaits academic review |
| Released quantity exchanged | Bounded cargo/nectar transfer cue intensity | Decorative representation of aggregate volume, not physical inventory settlement |
| Released unmatched demand/supply | Queue/unsold-offer indicators with text explanation | No invented owned stock or dissatisfaction reward |
| Released surplus/tax metrics | Optional detail panel with method/assumption disclosure | Enable only after correctness review; no arbitrary score multiplier |
| No model data for bank/factory/lab | Informational scene props | No production, finance or growth outcomes fabricated |

UI: compact phase/round/connection strip, intentional focus panel near a target, keyboard-accessible React forms, readable numbers with units, instructor charts on demand. No constant popups, arbitrary points, forced sound or color-only signals. WASD/arrows plus remapping where feasible; Escape returns focus; camera/input must not interfere with screen-reader forms. Offer a fully usable non-canvas action/results path. Anonymous in-world names follow classroom privacy policy rather than showing email addresses.

## 11. Compatibility across model families

| Requirement | CompetitiveMarket now | InternationalTrade future | SolowGrowth future |
|---|---|---|---|
| Model semantics | Team-round bids/asks, matching | Own technologies, regions, flows, tariffs, comparative advantage | Capital/savings/depreciation/population/technology equations and time scale |
| Projection components | Market indicators, aggregate activity | Region entities, directed port routes and model-produced flow indicators | Facility variants, output/capital indicators and time-series displays |
| Interactions | Existing action codes and role capabilities | Trade/production/policy actions selected by that scenario | Savings/investment controls only if model defines them |
| Instance scope | Team isolated | Explicit shared multi-region model scope; never stitch independent team states into one market | Team/cohort as defined by model |
| Recovery | Released team snapshots plus projection | Region-aware full/delta state from one coherent source | Historical period snapshots without a real-time economic tick |

Validate contracts using small non-production test projectors for trade-like region/flow data and Solow-like scalar/time-series data; do not implement those full models. If current team snapshot API cannot support a cross-team shared trade state, add a deliberate model/runtime scope extension later with transaction boundaries, not hidden shared state in the projector. A generic route/resource/indicator describes presentation; it does not force all disciplines into supply/demand or universal currency.

## 12. Verification, failure injection and performance plan

Section 16 adds attribution, hindsight, evidence completeness, evaluator isolation, counterfactual validity, override and privacy checks. The existing test baseline below does not validate the proposed assessment subsystem.

Reuse existing xUnit/PostgreSQL/architecture infrastructure; add FsCheck only when real properties are implemented and Playwright only for real browser work. Required suites:

| Property / failure | Acceptance evidence |
|---|---|
| Model independence | Core layers cannot reference economics/Phaser; projectors for three family-shaped fixtures use same DTOs |
| Projection determinism | Stable ordering/IDs, canonical hash, invariant culture, pinned content; same source repeats byte-identical canonical state; no clock/random/GUID dependence |
| Session/team/privacy isolation | Cross-session/team/role/spectator query and subscription attempts denied; public output excludes private valuations and unreleased results |
| Role and action authorization | Unregistered action, revoked membership, wrong assignment/team/phase and pause races deny without writes; essential academic actions remain available without presence/proximity/world assets |
| Transaction consistency | Parallel submit/execution and configured action-count limits; no double execution; failed invariant rolls back; no phantom purchase feature assumed |
| Idempotency | Same key/same academic command returns same receipt after access checks; reviewed stale-round handling and changed-command conflicts; concurrent duplicate keys commit once regardless of UI entry point |
| Recovery and ordering | Duplicate/shuffled/missing notifications/deltas, startup race, response from old team, epoch change, expired delta retention and source changes during publication all converge |
| Projector failure | Throw/timeout/invalid prefab/cache write failure after model commit leaves authoritative snapshot/results usable; recovery reports stale/unavailable explicitly |
| Outbox failure | Inject crash after publish before mark-processed, expired lease and two dispatchers; no repeated outcome or corrupt revision chain |
| Movement | Speed/NaN/sequence/rate/tunneling/region bypass/multi-connection/reconnect pose attempts rejected; control lease, grace and room cleanup tested with fake time |
| Math invariants | Reference economic examples for tax/subsidy/controls, valid price/quantity/valuation-cost bounds and surplus identities; shrink randomized counterexamples before fixing versioned model behavior |
| Backward compatibility | Legacy manifest hashes/serialization, no-world scenarios and existing frontend/HTTP/SignalR recovery tests remain valid |
| Browser/art | StrictMode/unmount, focus controls, missing atlas/frame, reduced motion, keyboard-only forms, two-client isolation, asset/nav hash mismatch |

Failure injection should use explicit test seams (fake clock/projector/publisher/cache faults), patterned after the existing proposal fault injector, never production arbitrary-code hooks. Assert durable database state after failures, not just response status. Snapshots are recovery caches; test deleting world cache and reprojecting from existing authoritative history.

Performance experiment: one API/PostgreSQL instance and a SignalR .NET load driver for 30 authenticated students in valid teams, plus representative real browsers on an ordinary integrated-GPU laptop. Run 15 minutes of movement and round transitions, then reconnect storm, stalled reader and repeated recovery. Record hardware/browser/build/map dimensions/RTT; count inbound/outbound bytes, queue depth, CPU, allocations, memory, DB commands, projection latency, frame time and cleanup counts. Compare no-world baseline. Do not claim capacity from a unit test.

Initial acceptance targets to validate: p95 frame time <=33ms on named target laptop (60fps aspirational); local movement visible by next frame; accepted remote pose p95 age <250ms on controlled LAN; p95 cached bootstrap/recovery <500ms; no movement-driven SQL writes; no unbounded queues; memory/room count return near baseline after TTL; model commands preserve existing consistency. A worst-case unbatched all-to-all 30-player/10Hz fanout is about 8,700 actor deliveries/s before overhead; batching reduces message count, not necessarily bytes. Measure rather than extrapolate this into a capacity claim.

## 13. Phased roadmap and acceptance gates

| Phase | Work and dependencies | Risks | Acceptance criteria |
|---|---|---|---|
| 0: review and academic decisions | Review audit/contracts; settle team-world scope, price/welfare policy and order counts | Attractive output could misrepresent existing math | Written decisions; no foundation code until this review |
| 1: minimal backend preparation | First coding batch below | Boundary/auth regression | Legacy tests plus pure projection/contract tests pass; no required DB migration |
| 2: derived recovery | Add optional manifest binding, validator/freeze support, cache schema/materializer and HTTP bootstrap/recovery | Source races, privacy, hash compatibility | Old manifests unchanged; concurrent publication yields one chain; cache failure cannot fail model execution |
| 3: local playable map | Pin Phaser, implement lifecycle bridge, Tiled import/nav artifact, avatar/camera/collision, React forms | Engine version drift, asset inconsistency | Existing frontend builds; scene cleanup/input/assets verified; map is functional code/data |
| 4: server presence | Controlling leases, validated navigation and authorized peer delivery; implemented Batch 3A/3B contracts govern | Presence leak, backlog, technical access barriers | Forged movement denied; no frame writes; recovery/cleanup pass; presence never gates essential academic actions |
| 5: Nectar Market E2E | Bind existing actions; released results projector; instructor team spectating/replay | Misleading metrics, role capacity confusion | Full twelve-step experience below with exact computed outcomes |
| 6: classroom validation | 20–30 users, failure/load/browser/accessibility runs; tuning and observability | Hardware/network bottleneck | Published measurements meet agreed budgets and no state/privacy failures |
| 7: extension proof | Trade/Solow fixture projectors; later full model proposals separately | Hidden economics coupling | Generic schema works without universal economy assumptions |

The parallel assessment track in section 16 starts with attribution before any numerical evaluation. World phases do not authorize scores or leaderboard delivery. Attribution can ship independently of Phaser, movement and world-cache migrations; validated information/objective capture must precede automated decision-quality judgments.

Revised academic acceptance walkthrough: instructor publishes an approved scenario → creates a session → students use existing admission/join → teams/roles/readiness confirmed → observe/analyze in the accessible session workspace → optionally explore Honeyville/open the same form at the market → submit authorized decisions and recover accepted receipts → instructor closes and executes → released, accurately labeled outcomes appear in text and optional world projection → reflect and complete/advance. The full academic path must also work without Phaser or presence; technical reconnect must not replay an economic action. The narrow proposed Batch 4A slice and its model limitations are specified separately.

## 14. First coding batch proposed for approval

Keep this batch small and independently mergeable; **do not implement it as part of this research response**.

1. Add the minimal generic entity/projection DTOs and `IWorldProjector` contract in Core; version descriptors and compatibility validation. No persistent world aggregate, hub movement or new package.
2. Add a pure CompetitiveMarket public projector using released test fixtures, with a strict field allowlist, stable IDs and no fabricated balances/inventories. Return current public round/aggregate output only; do not run it inside execution transactions.
3. Add an in-process registry selected by exact model/projector version, returning unavailable for unknown combinations and permitting models without a projector. Register it in composition root without enabling world endpoints for current scenarios.
4. Test determinism, private-field exclusion, wrong model/version rejection, three model-family-shaped fixtures and core dependency isolation. Run existing unit/architecture tests and relevant PostgreSQL regression tests.

Historical candidate files: `Simulations.Core/World/WorldContracts.cs`, `Simulations.Economics/CompetitiveMarket/World/CompetitiveMarketWorldProjector.cs`, registry in Infrastructure, focused tests and registration. Batch 1 subsequently delivered the approved foundation, including optional manifest binding without a migration. Future shared academic guards and stale-round context require their own review; required world-context persistence and database migrations are not assumed prerequisites for the revised Batch 4A slice.

For the additional evaluation requirement, the smallest independent coding batch is **A0 in section 16**: truthful individual attribution from existing submissions and retained assignments, with no evaluator scores or leaderboard. It is separable from this world-projection batch and should precede assessment implementation.

Separate prerequisite fixes, if confirmed by targeted tests, should address stable action ordering and versioned market mathematics; do not bundle them into a rendering commit. Preserve original model versions for already-published sessions. This scope makes the next review concrete while keeping the requested research-before-foundation boundary.

## Verification status of this proposal

Existing backend build passed with zero errors and two NU1903 SSH.NET integration-dependency warnings. Unit tests: **107 passed**. Architecture tests: **5 passed**. PostgreSQL integration tests: **123 passed**, zero failed/skipped, approximately 1m21s test duration, using the existing suite and Docker access. Tests ran with `--no-build --no-restore` after the successful build. These results validate the existing working-tree baseline, not the unimplemented world design. No world implementation, migration, assets, dependency installation, frontend mutation, load benchmark or claim of playable delivery is included.

The individual-evaluation addendum is documentation only. Additional inspected services are listed in audit section 10; no production source, migration, score calculation or leaderboard was implemented for this extension. Prior test counts were not rerun or represented as validation of new evaluation behavior.

## 15. Individual attribution and performance evaluation

### 15.1. Evidence and outcome are different records

Preserve three separate concepts: **what an authenticated student did**, **how defensible that decision was under their circumstances**, and **what happened to the team/country afterward**. A good decision can have an adverse outcome under uncertainty or another actor's policy; a favorable collective outcome can follow weak reasoning, luck or someone else's action. Do not copy collective output, welfare, growth or objective achievement onto each individual's grade. Do not turn participation counts into a quality ranking.

The subsystem is independent of Bee World and must work with existing console-only scenarios. Generic contracts use subject, decision, objective, constraint, evidence and observation; economic concepts remain in CompetitiveMarket's evaluator. There is no universal utility function, universal score scale or cross-model leaderboard.

```mermaid
flowchart LR
  S[Existing authenticated submissions and events] --> A[Attribution reader and optional context capture]
  H[Historical roles, participant episodes and frozen scenario] --> A
  V[Decision-time entitled information and constraints] --> A
  A --> E[Immutable evidence package with completeness markers]
  O[Released team outcomes and exact execution inputs] --> E
  E --> Q[Generic evaluation orchestration]
  R[Registered model evaluator plus pinned rubric] --> Q
  Q --> P[Append-only evaluation runs]
  P --> I[Private student feedback and owned instructor analytics]
  P --> C[Append-only instructor annotations and overrides]
  C --> I
  P -. validity and explicit opt-in gates .-> L[Optional future leaderboard]
```

No arrows return from evaluation to model state. Evaluator failures, timeouts or instructor overrides cannot change decisions, clearing prices, executions or snapshots. Evaluation plugins receive immutable inputs and no runtime-write services. Registries use trusted compile-time DI; scenarios select an approved evaluator/rubric, never upload executable evaluation rules.

A useful provenance reference is the [ADL xAPI data specification](https://github.com/adlnet/xAPI-Spec/blob/master/xAPI-Data.md): actor/action/object/context/time and immutable statements with referenced corrections separate evidence from later interpretation. Adapt that concept without an xAPI dependency, an LRS service or a claim of conformance. Our own evidence/review schema is intentionally smaller; the specification is not a scoring-validity framework.

### 15.2. What can actually be attributed in CompetitiveMarket

| Observed decision | Reliable individual claim today | Not established today |
|---|---|---|
| `SUBMIT_BUYER_BID` | Account X, assignment A, team T submitted this price/quantity in phase/round R | Personal valuation/endowment, originating author, reason for price, exact matched trade or personal surplus |
| `SUBMIT_SELLER_ASK` | Account X, assignment A submitted this ask/quantity | Personal cost allocation, actual inventory, personal profit, peer endorsement |
| `SUBMIT_MARKET_PREDICTION` | Account X submitted these prediction/explanation strings before a recorded phase/time | Sound reasoning merely from non-null text; a numerical forecast if the string is ambiguous; causal influence on clearing |
| Instructor executes/advances round | Instructor command actor and observed aggregate result | A student's approval or authorship of the executed policy |
| Synthetic fallback orders | Model supplied orders when a submitted side was absent | A student's implicit decision or contribution; synthetic orders get no student credit |
| No recorded student action | No accepted submission found in the queried evidence scope | Disengagement, poor ability or lack of useful discussion; do not assign zero quality |

`ActionSubmission.UserId` establishes submitting-account attribution only. Keep the explicit label `SubmittedBy`; `ProposedBy`, `ApprovedBy`, `OriginatedBy` and `ExecutedBy` are distinct roles, not aliases. Never infer authorship from role membership, nearest bee, last connection or classroom email. Historical attribution resolves `RoleAssignmentId` and the submission's team, including revoked assignments and departed participants; current role/team must not overwrite past context.

Future collaborative models may add server-validated decision episodes: proposal version → independently attributed approval/rejection of that exact version → final submission → execution-input inclusion. Each stage references its immutable parent/version, actor, assignment, time, content hash and authorization result. Revising a proposal invalidates prior approvals unless the scenario explicitly defines another rule. An approver endorses a proposal, not necessarily its authorship; a final submitter does not inherit the proposer's reasoning. Missing stages remain absent. Existing instructor scenario-authoring proposals must never be repurposed as student decision evidence.

Initially link a submission to its team's round as `RoundContextOnly`. Do not claim `IncludedInExecution` until an exact recorded execution-input list supports it, or `IndividualOutcomeLinked` until the model emits stable action/order-result links. Current `RoundAction` omits identity; no identity-guessing match by equal prices/quantities is acceptable. Attribution can be implemented without changing that model interface or any mathematical output.

### 15.3. Decision-time context, objectives and information

Before automated quality judgments, freeze an optional `AssessmentBinding` with evaluator/rubric versions, model compatibility, role-to-objective IDs/text/versions, enabled dimensions, feedback release policy and leaderboard-off default. Store the binding in new published/frozen scenario manifests; maintain null/default compatibility and unchanged hashes for existing manifests. CompetitiveMarket publication currently loses role objective lists; preserve those exact lists in the new binding, validated against assigned roles. Global learning objectives are not interchangeable with a student's assigned objectives.

For an accepted decision capture an immutable context reference atomically with its submission: session/team/participant episode, historical assignment/capability snapshot, frozen manifest/hash, assigned objectives/rubric, model/configuration version, source snapshot ID, known phase/round, applicable constraints and the model-authorized information available at decision time. Reference existing immutable records where possible; persist bounded canonical JSON/hash for information/context that cannot be reconstructed exactly. Do not duplicate a full model snapshot per decision. Record limitations and capture method explicitly.

Distinguish `Entitled`, `Delivered` and `Acknowledged`; none proves the student read or understood information. The backend can prove what it authorized and, if instrumented, which context response it delivered; a client acknowledgment is only an acknowledgment. If a student received context C1 then submits after C2, record both and which constraints apply. Reject materially expired contexts or mark the information gap; never silently evaluate against unrevealed C2 facts. A short-lived opaque context handle is bound to actor/session/assignment/round and cannot authorize an otherwise forbidden action. Membership, phase and model checks still execute at commit.

Maintain two evaluator views: `DecisionContext` contains only the student's valid information/choices/objectives at that point; `OutcomeContext` contains permitted later observations, uncertainty/shocks and explicit causal-link status. Evaluators must not use later hidden valuations to retroactively claim a student should have known them. Instructor-only evidence can explain an outcome but must be labeled separately and redacted from student explanations until disclosure is permitted.

Historical submissions can be indexed for authorship now. If exact objective, information, constraint or choice-set history is missing, record `LegacyContextMissing` and leave affected dimensions `InsufficientEvidence`. Do not backfill contemporary defaults or reconstruct an allegedly exact knowledge state from timestamps alone. Any later student recollection/instructor-supplied evidence is a new attributed artifact labeled retrospective, not a rewrite of the original decision context.

### 15.4. Optional evaluator extension and generic orchestration

Proposed Core contracts below are separate from `ISimulationModel`. The evaluator has no obligation to produce numbers. Application service owns authorization, source selection, release/redaction, idempotency, persistence and version resolution; the model-owned evaluator owns disciplinary interpretation.

```csharp
public sealed record PerformanceEvaluatorDescriptor(
    string Identifier, string Version, string ModelIdentifier,
    IReadOnlySet<string> SupportedModelVersions, int EvidenceSchemaVersion);
public sealed record EvidenceReference(string Kind, Guid Id, string Hash);
public sealed record AssignedObjective(string Id, string Version, string Text);
public sealed record RoleObjectiveBinding(string RoleCode,
    IReadOnlyList<AssignedObjective> Objectives);
public sealed record AssessmentBinding(
    string EvaluatorId, string EvaluatorVersion,
    string RubricId, string RubricVersion, int EvidenceSchemaVersion,
    IReadOnlyList<RoleObjectiveBinding> RoleObjectives,
    IReadOnlySet<string> EnabledDimensions, string FeedbackReleasePolicy,
    bool LeaderboardEnabled = false);
public sealed record AttributedDecision(
    Guid SubmissionId, Guid ActorUserId, Guid? ParticipantEpisodeId,
    Guid RoleAssignmentId, Guid SessionId, Guid TeamId, int Round,
    string Phase, string Stage, string ActionCode, JsonElement Payload,
    DateTimeOffset AcceptedAt, string AttributionStatus,
    IReadOnlyList<EvidenceReference> Evidence);
public sealed record DecisionEvidencePackage(
    string Hash, int SchemaVersion, SimulationModelDescriptor Model,
    string FrozenManifestHash, AttributedDecision Decision,
    IReadOnlyList<AssignedObjective> Objectives,
    JsonElement DecisionContext, JsonElement? OutcomeContext,
    IReadOnlyList<string> MissingEvidenceCodes);
public enum EvidenceFinding
{
    Supported, PartiallySupported, Concern,
    InsufficientEvidence, NotApplicable
}
public sealed record RubricFinding(string DimensionCode, EvidenceFinding Finding,
    string ExplanationCode, string Explanation,
    IReadOnlyList<EvidenceReference> SupportingEvidence,
    IReadOnlyList<string> Limitations);
public sealed record PerformanceEvaluationRequest(
    DecisionEvidencePackage Evidence, string RubricId, string RubricVersion);
public sealed record PerformanceEvaluationResult(
    IReadOnlyList<RubricFinding> Findings,
    IReadOnlyList<string> Limitations, string ComparisonStatus);
public interface IModelPerformanceEvaluator
{
    PerformanceEvaluatorDescriptor Descriptor { get; }
    ValueTask<PerformanceEvaluationResult> EvaluateAsync(
        PerformanceEvaluationRequest request, CancellationToken ct);
}
public interface IModelPerformanceEvaluatorRegistry
{
    IModelPerformanceEvaluator? Resolve(string evaluatorId,
        string evaluatorVersion, SimulationModelDescriptor model);
}
public sealed record EvaluateDecisionCommand(
    Guid SessionId, Guid SubmissionId, string EvidenceHash,
    string EvaluatorId, string EvaluatorVersion,
    string RubricId, string RubricVersion);
public interface IPerformanceEvaluationService
{
    ValueTask<Guid> EvaluateAsync(EvaluateDecisionCommand command,
        Guid InstructorUserId, string IdempotencyKey, CancellationToken ct);
}
```

Wire codes use stable validated enums/allowlists even where the sketch uses strings. The server selects/verifies permitted model/evaluator/rubric against frozen policy; client-supplied IDs cannot select arbitrary plugins. Missing registry implementation gives `EvaluatorUnavailable`, not fallback scores. Initial registry may be empty while attribution works. Version matching is exact and fails closed for unsupported models/evidence schemas.

Orchestration: authorize session/subject access → select immutable evidence package and pinned policy → check coverage → run evaluator with a time/size budget outside the model transaction → validate dimensions/evidence references and redact appropriately → append result plus run identity → expose according to feedback release policy. A run records model/evaluator/rubric/evidence hashes, code build/version, input/output schema, source IDs, decision/outcome cutoffs, timestamps and initiator. The identity tuple includes subject/decision, evidence hash, evaluator/rubric versions and comparison specification. Duplicate dispatch/retry reuses its successful result; re-evaluation with new evidence or code creates a new run linked to the prior run. Do not mutate the original result. Failures create a separate operational attempt, never a zero score.

Use existing outbox notifications to enqueue/retry optional evaluation after committed evidence/outcomes, supplemented by reconciliation or instructor requests so lost notifications cannot erase assessments. Initial batch does not need a new worker. Projection/evaluation failures remain independent. No evaluator is called synchronously by market clearing, and read-side evaluation credentials/services have no write path to authoritative runtime tables. Trusted in-process plugins still need architecture tests and reviewed DI; this is not a sandbox for untrusted code.

**Counterfactual gate:** deterministic replay alone is insufficient. Initial CompetitiveMarket assessment disables counterfactuals: no personal trade mapping, no full historical knowledge/choice set, no recorded execution-input manifest, and outstanding mathematical validity questions. A later optional model-specific comparison adapter must declare defensible intervention, feasible alternatives under the student's constraints, information set, fixed opponent/environment assumptions, explicit execution inputs/order, model version/seed and valid comparison horizon. Record assumptions and source hashes, and justify why holding other decisions fixed is valid; do not infer how opponents would have responded. Refuse comparisons with unsupported equilibrium changes, hidden information, unidentifiable inputs or invalid model assumptions. Run on cloned immutable state in a read-only sandbox/process boundary as needed, never the production execution store. Results are conditional model comparisons, not proof that the student caused a welfare change or should have foreseen the realized future. No Shapley allocation, hindsight-optimal ranking or artificial precision is proposed.

### 15.5. Transparent CompetitiveMarket rubric

Initial rubric is qualitative, role-aware and reviewed by instructors. Publish dimensions, required evidence, applicable role/objective and meaning of findings before decisions. `Supported` means the cited evidence supports that dimension, not that a decision was uniquely optimal. `Concern` requires a documented contradiction to a known objective/constraint; a loss or low team welfare is not sufficient. `InsufficientEvidence` is distinct from poor quality and from `NotApplicable`. Do not compute an overall weighted sum or decimal rank.

| Dimension | Buyer evidence | Seller evidence | Government/prediction evidence | Initial treatment |
|---|---|---|---|---|
| Action and constraint consistency | Accepted bid/quantity and binding constraints | Accepted ask/quantity and binding constraints | Permitted prediction and applicable phase | Report validation facts; an accepted request alone does not establish sound strategy. Historical constraint gaps remain explicit. |
| Assigned-objective alignment | Reasoning against that buyer's frozen objective and known value/feasible options | Reasoning against seller objective and known cost/feasible options | Prediction or analysis addressing the assigned monitoring objective | No personal value/cost mapping or lost objective means insufficient evidence; do not assign a synthetic agent's values. |
| Use of available information | Cited decision-time signals and acknowledged uncertainty | Same, role-relevant signals | Stated assumptions and information used in prediction | Requires captured context and actual explanation. Order payload alone lacks reasoning. |
| Causal and tradeoff reasoning | Explanation of bid/quantity, opportunity cost and risk where requested | Explanation of ask/quantity and risk | Explanation of price/quantity/welfare mechanism, including policy assumptions | Existing bid/ask payloads have no explanation; do not fabricate one. Free-text predictions are instructor-reviewable, not keyword-scored. |
| Forecast interpretation | Only if scenario assigns a forecast | Only if scenario assigns a forecast | Exact prediction text with recorded horizon, units and resolution rule | Ambiguous strings are insufficient for automated accuracy. Later structured forecasts need a reviewed rule, not silent parsing. |
| Consequences and reflection | Released team result, own later reflection if captured | Same | Released outcome compared with stated prediction/assumptions | Describe outcome separately; a later reflection is a new stage, not evidence of earlier knowledge. |
| Collaboration process | Recorded proposal/approval of exact content if supported | Same | Same | Not applicable to current model; never allocate equal credit to all team members. |

Example feedback now: “You submitted a bid of 12 for 2 units in Decision, round 2. This identifies the submitting account. Personal valuation, rationale and exact trade linkage were not captured, so objective alignment and individual surplus cannot be assessed. Team quantity exchanged is shown separately.” A later record may support “The explanation considered a known constraint despite an adverse aggregate result,” or concern despite a favorable team outcome. Both must cite decision-time evidence.

Participation and accepted-action counts may be shown descriptively with opportunity/coverage caveats; they are not quality scores. Invalid requests are not secretly graded using raw error logs. Fair absence/late-join rules and any opportunity metrics must be declared in the scenario, backed by evidence and subject to review. Automated evaluation never infers collaboration, effort or competence from movement/presence.

### 15.6. Additive database and audit plan

Reuse `runtime.action_submissions`, events, snapshots, executions, participant episodes, retained role assignments, frozen session manifests, `runtime.idempotency_records` and instructor ownership. They remain sources of truth. No second decision-history table is needed for already accepted submissions. World templates/cache versions are not assessment identities.

| Stage / proposed table | Contents, constraints and audit behavior |
|---|---|
| A0: attribution reader | No migration. Query scoped submission rows and exact retained assignments/episodes; label legacy gaps. Expose submitting account, not unobserved contribution. |
| A1: `learning.decision_contexts` | One immutable context per accepted submission; unique submission ID, schema/hash, frozen policy/objectives, information/source references, constraints, capture method and limitations. FK to actual submission and scoped assignment/episode references. Insert atomically in the existing submission transaction only when evidence capture is enabled. |
| A1: optional `learning.execution_input_sets` | Execution ID, ordered submission IDs/content hashes, model/version/seed/source snapshot identity. One immutable input set per existing execution; captured in execution transaction. References reuse submissions, never duplicate economic settlement. No behavioral/action-order change hidden in this migration. |
| Later collaborative support: `learning.decision_stages` | Attributed proposal/revision/approval/rejection/reflection artifacts with parent IDs/content hashes and server-derived actor/assignment; final stage references existing submission. Defer for CompetitiveMarket until it supports those workflows. |
| A2: `learning.evaluation_runs` | Immutable run ID, subject/decision/session/team, evidence/model/evaluator/rubric identities, coverage, findings/explanations and structured outcome context; unique successful evaluation identity. No required score column. Store bounded versioned JSON plus indexed identities. |
| A2: `learning.evaluation_attempts` | Operational pending/running/failed/succeeded attempts, retry metadata and sanitized errors; mutable job status must not mutate successful result content or penalize student. |
| A3: `learning.evaluation_reviews` | Append-only annotation/override/retraction entries, source run, prior review ID, reviewer, reason, per-dimension replacement, visibility/release decision and time. Unique sequence per review stream; expected prior ID/CAS prevents competing overrides silently winning. |
| A3: feedback releases | Append-only release/revoke records referencing exact run/review revision and audience; effective read model can be rebuilt. Feedback publication does not mutate evidence or results. |

Extend existing assessment comment infrastructure for typed Decision/Evaluation targets only after adding target/session validation, visibility and immutable revision history, or store evaluation-specific annotations in `evaluation_reviews` with links to legacy comments. Do not treat existing overwriteable comment text as an immutable review record or a numeric override. Existing Student/Role/Team/Session comments remain valid and unchanged. Avoid duplicating a generic commenting system in the first attribution batch.

Run/review records retain original evidence references and hashes. Record correction/retraction as a new reference, not UPDATE/DELETE of decision/evaluation content; enforce application guards plus appropriate DB grants/triggers for immutable tables when implemented. Hashes detect changed content but are not by themselves tamper-proof against a database administrator. Mutable queue/current-review pointers are rebuildable indexes, not original history. Store raw private evidence in access-controlled records with minimal duplication; exports and logs use scoped redaction. Apply documented retention/deletion requirements explicitly rather than claiming append-only data is exempt from retention policy.

New manifest assessment fields are optional; old scenarios remain evaluation-disabled unless an instructor selects a future policy with explicit historical limitations. An opt-in after the fact cannot recreate missing information or objectives. Migration order: A0 no migration → A1 evidence tables and optional binding → A2 run storage → A3 reviews/releases. Validate empty/existing databases and rollback without changing authoritative outcomes; retain original hashes and lifecycle migrations.

### 15.7. HTTP, TypeScript and privacy contracts

Proposed under `/api/v1`. Reuse claims identity and owned-course/session checks. For student self-routes derive subject from claims, never a supplied user ID. Historical access for departed participants requires an explicit course/feedback access policy; active-membership-only legacy recovery does not automatically grant or erase that right. Instructor historical queries include retained contributors, not just active roster. Deny foreign session/run/subject references, including reviews and exports. No peer access to submissions/private feedback by default.

| Route | Purpose and boundaries |
|---|---|
| `GET /sessions/{id}/decisions/me` | A0, paginated own accepted decision attribution with evidence gaps and historical role; no rankings or peer payloads |
| `GET /sessions/{id}/decisions?subjectId=...&round=...` | A0, owned instructor historical attribution, subject filters and stable `(round,time,id)` cursor; include left/removed contributors |
| `GET /sessions/{id}/performance/rubric` | Later, authorized frozen objectives/rubric disclosure; redact other roles' private objectives |
| `GET /sessions/{id}/performance/me` | Later, only released self feedback and effective review, evidence coverage and separately labeled collective context |
| `GET /sessions/{id}/performance` | Later, owned instructor analytics; distinguish missing/unevaluated/reviewed and team outcome from individual findings |
| `POST /sessions/{id}/performance/evaluations` | Later, owned instructor request with idempotency key and pinned evidence/policy; 202 run receipt, no simulation mutation |
| `GET /sessions/{id}/performance/evaluations/{runId}` | Later, original result, versions, explanations and authorized review history; student receives released/redacted own view only |
| `POST /sessions/{id}/performance/evaluations/{runId}/reviews` | Later, owned instructor annotation/override/retraction; mandatory reason, expected prior review ID and idempotency key; 409 on concurrent review |
| `POST /sessions/{id}/performance/evaluations/{runId}/releases` | Later, explicit publication/revocation of a particular revision with audience; idempotent and audited |
| Leaderboard | No initial route, table or hub event. Separate later acceptance gate; disabled in all initial policies. |

Review command fields: `kind`, `expectedPriorReviewId`, `replacesReviewId` for correction/retraction, exact `dimensionChanges`, `reason`, and `visibility`; actor/time from server. Overrides can mark a dimension unassessable as well as replace a qualitative finding. They cannot alter original submissions, outcomes or evaluator runs. Return both original and effective interpretations with provenance. New evaluator runs do not silently inherit or cancel an instructor override; an explicit reviewed supersession policy selects the effective run. Students can see released feedback, review reasons and correction history appropriate to them; instructor-only notes remain separate.

Generate OpenAPI types for the approved DTOs; illustrative additions:

```typescript
type EvidenceStatus = 'captured' | 'reconstructed-with-limits' | 'missing';
type DecisionAttribution = {
  submissionId: string; actorUserId: string; roleAssignmentId: string;
  teamIdAtDecision: string; roleCodeAtDecision: string | null;
  round: number; phase: string; actionCode: string;
  stage: 'submitted'; acceptedAt: string;
  attribution: 'submitting-account';
  contextStatus: EvidenceStatus; missingEvidenceCodes: string[];
  consequenceLink: 'round-context-only' | 'execution-input-linked'
    | 'individual-outcome-linked';
};
type QualitativeFinding = {
  dimensionCode: string;
  finding: 'supported' | 'partially-supported' | 'concern'
    | 'insufficient-evidence' | 'not-applicable';
  explanation: string; evidenceIds: string[]; limitations: string[];
};
type IndividualPerformance = {
  runId: string; subjectId: string;
  evaluator: { id: string; version: string };
  rubric: { id: string; version: string }; evidenceHash: string;
  findings: QualitativeFinding[]; coverageCodes: string[];
  collectiveContext: { scope: 'team' | 'country'; observationIds: string[] };
  effectiveReviewId: string | null;
  comparisonStatus: 'not-supported' | 'not-requested' | 'conditional-comparison';
};
```

A0 `stage` exposes only observed submission; expand the enum only when actual staged records exist. Evaluation payloads contain no aggregate grade or rank in the initial schema. Detailed evidence endpoint responses are filtered independently of field names and DTO typing. Store instructor-only and student-releasable explanations with explicit audience metadata; do not rely on clients hiding fields. `PerformanceFeedbackAvailable` may later be a user-scoped invalidation with no findings/payload, followed by authorized HTTP. No student evaluation details on `SessionStateChanged`, public world cues, team groups or in-world bee labels. Responses/exports are private and cache-safe; never put a subject's scores in asset URLs.

Optional leaderboards require instructor opt-in, published validated rubric, defensible comparability within matching role/objective/information/opportunity cohorts, sufficient coverage and a review/correction process. Unknown/no-evidence cases are excluded with explanation, not ranked last. Prefer ordinal bands/ties and aliases; do not compare buyer versus seller or across incompatible models/rubric versions. Leaderboard projection is separately privacy-filtered, must respect release/retraction/override revisions, and never exposes private rationale, valuations or individual deficits. Until these conditions are established, even a favorable team outcome produces no individual ranking.

## 16. Assessment roadmap, validity gates and smallest safe batch

| Batch | Scope and dependencies | Acceptance gate |
|---|---|---|
| **A0: truthful attribution** | Read-only Core/Application attribution DTO/query, scoped EF reader over existing submissions/retained assignments/participant episodes, two decision-history HTTP routes and focused tests. Independent of world renderer/evaluator. | Exact submitting account and historical assignment; retries represented once; historical contributors retained; missing context explicit; no scores, attribution guesses or migrations. |
| A1: decision context | Optional frozen assessment binding and actual role objective preservation; bounded information/constraint capture at accepted submission; exact execution-input references where supported. Requires reviewed capture/authorization design. | Capture commits/rolls back atomically with accepted action; objective/view version verified; entitled vs delivered distinguished; legacy contexts remain unknown; unchanged model outcomes. |
| A2: qualitative evaluation | `IModelPerformanceEvaluator` registry/orchestrator and versioned runs; instructor-reviewed CompetitiveMarket rubric; private feedback initially held for review. | Model/evidence compatibility, academic validity and coverage checks pass; no arbitrary scalar scoring; failures cannot change simulation. |
| A3: review and release | Append-only annotations/overrides/retractions, optimistic review concurrency, explicit private feedback publication, historical access policy. | Original history intact; effective view reproducible; foreign students/peers denied; corrected results do not leak or silently replace reviewed judgments. |
| A4: validity studies | Instructor calibration on annotated cases, ambiguity/coverage/inter-rater analysis, controlled model reference cases; separate counterfactual adapter only if defensible. | Documented limits and reproducible examples; evaluator agrees with approved disciplinary criteria or abstains. Numerical metrics require their own rubric review and reporting precision justification. |
| A5: optional leaderboard proposal | Only after A0–A4 and explicit instructor enablement with comparable cohorts and privacy design. | No poor-outcome⇒poor-decision or good-outcome⇒good-decision shortcut; abstentions/ties/review rules tested. No complete leaderboard in current scope. |

**Smallest implementation batch (A0):** add `DecisionAttribution` contracts under `Application/Assessment`, an `IDecisionAttributionReader`, a scoped EF implementation under `Infrastructure/Persistence`, and an `AssessmentEndpoints` mapping for the two read routes. Reuse accepted submission IDs as canonical evidence IDs. Left join exact retained assignments/episodes; select historical team from the submission. Fail closed on foreign IDs; label orphan/missing context rather than filling it from today's role or scenario draft. No call to `ExecuteRoundAsync`, evaluator, LLM, macro score aggregation or external grading service. No write migration is necessary for reliable existing submitting-account attribution.

A0 output makes explicit: accepted account attribution, payload with authorized redaction, historical role reference, phase/round/time, and `LegacyContextMissing`/`RoundContextOnly` limitations. UI presents “submitted by” and “team result,” never “contribution score.” Exact inclusion/settlement remains unavailable until A1/model support. An evaluator interface contract may be reviewed alongside A0 but no evaluator execution or ranking is enabled by this batch. Attribution context capture in A1 must ship before numerical evaluation is even considered.

Legacy submissions have no participant-episode foreign key. A0 therefore returns a nullable episode reference and an explicit linkage status; do not guess the episode from today's active row, changed team membership or a nearest timestamp. Only an unambiguous validated retained-history link may be presented as reconstructed, with its basis disclosed. A1 stores the actual episode ID at acceptance. Likewise a missing role row leaves the existing RoleAssignmentId visible with `HistoricalAssignmentUnavailable`; it does not invent a role code.

Required new checks when implementing:

- Two students/teams submitting equal action codes/prices never share attribution or assessment evidence accidentally; one person changing role/team retains the prior assignment. Include departed participants and missing legacy references.
- Same idempotency key returns one accepted evidence identity; rejected submissions and synthetic agents create no accepted student contribution. Approval/proposal identities exist only for supported immutable stages; submitter is not automatically originator/approver.
- Frozen role objectives survive publication/freeze; old manifests/hashes remain unchanged. Mutable draft changes and today's information cannot alter a historical evidence package.
- Hidden future information cannot improve a decision-quality judgment; favorable outcome/weak evidence and adverse outcome/strong reasoning remain possible without copying collective scores. Equal outcome does not imply equal findings.
- Missing evidence, no evaluator, ambiguous predictions, absent opportunities and failed jobs return explicit abstention/unavailability, never fabricated zero or a precise rank.
- Context/evidence capture and execution-input recording are atomic with their respective existing transactions; compare authoritative outputs before/after instrumentation. Evaluator throw/timeout/retry does not change model state; duplicate notifications create no duplicate successful run.
- Counterfactuals reject infeasible alternatives, unsupported causal links, omitted opponent reactions, wrong versions and unreconstructable inputs; comparisons are labeled conditional and never write production state.
- Original run/decision content survives instructor override, annotation, correction and retraction; concurrent review produces conflict, re-evaluation preserves prior review provenance, private feedback remains subject-scoped.
- Property-based tests shuffle notifications and change current role/membership/round while retaining fixed historical evidence; evidence/run identity and source hashes remain stable. No historical macro action-code-only joins are allowed in the new reader/evaluator.
- Model-independence tests use non-economic fixture evaluators and optional no-evaluator models; no renderer dependency. Reuse existing unit/integration infrastructure and extend architecture checks; no new test/dependency installation for this documentation-only update.

Before A2, separately investigate and regression-test the macro analytics attribution issues in audit section 10. Existing analytics exports must not be relabeled as valid individual grades while that work is pending. Evaluation validity and instructor calibration, rather than game polish or leaderboard demand, determine when later phases are ready.
