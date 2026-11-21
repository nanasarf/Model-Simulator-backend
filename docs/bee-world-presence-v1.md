# World presence protocol v1

Batch 3A, 2026-11-14. Backend implementation and frontend handoff. C# wire records: `src/SimulationPlatform.Application/World/PresenceContracts.cs`; consumer types: [world-presence-v1.ts](contracts/world-presence-v1.ts). The TypeScript file documents the protocol and does not modify the frontend application.

## Transport and authorization

Connect an authenticated SignalR client to `/hubs/world` with `accessTokenFactory`. Existing `/hubs/sessions` remains unchanged. Query-string access tokens are accepted only under the two hub paths; use TLS and redact query strings in hosting logs. Expired authentication closes the world connection. Normal JWT validation checks current account activity, security stamp and Identity roles at connection establishment.

Every entry, movement and recovery re-reads current account activity and platform roles, owned-course instructor access or active student participation through `SessionReadAccess`, session lifecycle, and frozen scenario-world binding. Team IDs come from that participant record. A client supplies neither account ID nor player ID. Instructors/administrators can enter only sessions in their owned courses and cannot move. Unknown/foreign/removed sessions return `session.not_found`; simulation role codes cannot grant platform access. Existing classroom/session admission is unchanged.

Only the registered Honeyville binding is currently accepted. An unbound/unsupported legacy scenario returns `world.binding_unsupported`; its existing APIs and local frontend exploration are unaffected. Running and paused sessions admit presence; Draft, Completed, deleted and otherwise inactive sessions do not. No dependency on team assignment is needed to join public presence. Public nullable team IDs are shared within the authorized session; names, emails, account IDs, role codes, capabilities and private model views are omitted. This batch establishes no policy authorizing peer visibility of role assignments; authorized instructors continue to use the existing role APIs.

The server delivers to its own connection roster, without client-selectable SignalR groups. A transport occupies one world at a time. Cross-session requests are independently authorized. Presence never publishes economic state. Team-scoped HTTP bootstrap remains the source of released model projections.

## Methods and events

| Method | Arguments | Result |
|---|---|---|
| `EnterWorld` | session UUID | `PresenceSnapshot` |
| `RecoverWorld` | `{protocolVersion:1,sessionId}` | complete `PresenceSnapshot`; also heartbeat |
| `MoveWorld` | `WorldMove` | accepted `PresencePlayer` |
| `LeaveWorld` | session UUID | no result; releases this transport only |

`WorldPresenceChanged` carries `PresenceEvent`, with `kind` `joined`, `moved`, `updated`, or `left`. `updated` covers control reset and pause reconciliation. All public records carry protocol version except the nested player record. IDs are UUID strings. Coordinates are world units; timestamps are server UTC ISO strings. `sequence` and `revision` are nonnegative integers; consumers must reject unsafe JavaScript integers. There are no movement HTTP endpoints or economic deltas in this protocol.

Example move (replace IDs with the entry response):

```json
{"protocolVersion":1,"sessionId":"11111111-1111-1111-1111-111111111111","epoch":"22222222-2222-2222-2222-222222222222","leaseId":"33333333-3333-3333-3333-333333333333","sequence":1,"x":1018,"y":980,"facing":"east","movement":"moving"}
```

Snapshot fields: `protocolVersion`, `sessionId`, `epoch`, `revision`, `geometryVersion`, own `playerId`, own `leaseId`, and full `players`. The private controlling lease never appears in peer events. Empty UUID lease means this tab is an observer. Player fields: `playerId`, nullable `teamId`, `x`, `y`, `facing`, `movement`, last accepted `sequence`, `serverTimestamp`. Event fields: `protocolVersion`, `sessionId`, `epoch`, `revision`, `kind`, `player`, `serverTimestamp`. A left event contains the final accepted player, with the deletion indicated by kind.

## Control, movement and limits

One server-generated player per account per room; up to four transports per account. A new transport obtains a new controlling lease and resets its input sequence to zero while retaining the accepted position. Other tabs observe. Repeated entry on the same controlling connection preserves its lease/sequence. If the controller disconnects but another tab remains, movement stops and control becomes unclaimed; a remaining tab must call `EnterWorld` again. A fully departed account re-enters at server spawn `(1008,980)` with a new player ID. No disconnected movement is replayed.

Send about 10 updates/second, with at least 100ms between attempts. The server rejects attempts less than 90ms apart per player, including attempted invalid updates. All hub invocations share a per-transport bucket of 20 initial tokens, replenishing at 15/s, before database access. Payloads are limited to 2048 bytes; parallel invocations per transport to one. Limits are fixed conservative defaults requiring classroom measurement. Invalid serialized messages may fail at SignalR binding before the method executes.

Positions must be finite, inside server navigation bounds, and reachable at at most 170 units/s using server monotonic elapsed time. Maximum accumulated allowance is 250ms (42.5 units); waiting does not accumulate a teleport allowance. Displacement is Euclidean, so diagonal motion has the same speed limit. Movement also checks the swept segment against radius-expanded static colliders, preventing endpoint-only tunnelling. Facing is allowlisted north/east/south/west; movement is idle/moving and remains cosmetic. Client timing, elapsed time, player identity, spawn and speed are never authoritative inputs.

Sequences must strictly increase by at most 10,000 from the last accepted sequence, under the current epoch and controlling lease. Duplicate and out-of-order packets fail without overwriting accepted state. Rejected attempts do not refresh the presence heartbeat or consume movement sequence. After an idle expiry, recover returns `world.entry_required`; re-enter, do not resend old moves. Errors include `world.rate_limited`, `world.lease_invalid`, `world.sequence_invalid`, `world.movement_invalid`, `world.speed_invalid`, `world.geometry_invalid`, `world.paused`, `world.entry_required`, `world.protocol_unsupported`, `world.capacity`, `world.connection_limit`, and `world.leave_required`. Reconcile from a fresh snapshot after a rejection; do not retry rejected coordinates indefinitely. Legacy SignalR error wrapping can add explanatory text around the stable error code.

## Geometry and proximity trust

Server navigation is an embedded, reviewed backend resource: `Infrastructure/World/honeyville-navigation-v1.json`, copied from the existing Tiled `CollisionObjects` layer. It contains 24 building/tree rectangles. The 2048×1536 map's perimeter tiles impose playable center bounds `[42,2006]×[42,1494]` including the 10-unit actor radius. The original client map has only perimeter collision tiles plus these collision objects. Swept AABB expansion conservatively approximates the circular bee, especially at corners. Player-to-player collisions are deliberately absent.

`geometryVersion` is SHA-256 of the canonical serialized rectangle array, independent of resource whitespace. The v1 fixed perimeter, radius and speed are defined by the protocol/code; changing them requires a protocol/geometry contract review. It is distinct from the old economic template hash, which does not cover the Tiled map. Map changes must update the backend resource, contract and frontend collision settings together. The current frontend is not yet wired to this protocol and may have a slightly different local physics radius; reconcile to accepted positions and align its navigation before rollout.

Positions are plausibility-validated navigation, not proof of human input or decision authorship. Static colliders are authoritative for this registered map, but there are no server interaction zones, facility-distance authorization, dynamic obstacles, model action gates, path intent integration or anti-bot guarantees. No economic endpoint reads these positions. Under the [educational foundations](model-simulator-educational-foundations.md), essential academic actions and information must remain available without movement, a pose, presence lease or successful world rendering. Earlier future economic-proximity gating is superseded; it is not part of Batch 4A. A separately approved spatial academic model would need justified geometry/zone trust and an equitable alternative. This alignment changes no presence v1 wire contract or movement validation.

## Recovery and ordering

Each nonempty room has a random epoch and monotonic revision, allocated under the same lock that captures snapshots. Every visible mutation increments revision. Empty rooms are removed immediately; their next admission creates a new epoch. A process restart loses all presence and requires entry into a new epoch. These revisions have no relationship to economic snapshot hashes, outbox message IDs, model versions or world content hashes.

Register the event handler before entering. While entry/recovery is in flight, buffer a bounded number of events. On the returned snapshot replace the entire roster, adopt epoch/revision, discard buffered events at or below its revision, then apply contiguous later events. Drop duplicates/older revisions. On a gap, buffer briefly and call `RecoverWorld`; the response always supplies a full snapshot, not a delta log. On an unknown epoch discard pending movement/interpolation and re-enter if recovery requires it. An event for another session must be ignored. `MoveWorld` acknowledgements update own accepted pose but do not advance the roster revision: only revision-bearing events or snapshots do so.

State mutation and snapshot fencing are ordered; network sends from concurrent calls can arrive out of order or fail. The protocol does not promise exactly-once delivery or an ordered durable event log. Sends have a one-second deadline, log only error type, and never roll back accepted presence or simulation state. Each connection has at most one invocation in flight; there is no custom unbounded message queue. Recover every 10 seconds while idle, plus on gaps and reconnect; this detects a final missed event even if no later event reveals a gap. Use bounded buffers and coalesce recovery requests.

## Lifecycle, cleanup and deployment

Leaving the world or disconnecting removes that transport. Last transport removes its actor and emits left. This never changes participant status or leaves the classroom. Every connection needs a successful move/recovery/entry within 30 seconds, measured on the monotonic clock. A two-second background sweep expires stale transports and rechecks current access and session status with bounded concurrency of eight. Invalid access, participant removal, team change, account disablement, platform role revocation, completed/deleted sessions or access-query failure remove the relevant presence. Access failures fail closed. Re-admission requires a fresh authorized entry. Paused membership remains visible, is reconciled to idle, and movement is rejected immediately on the next authorization check; resume permits movement with the current valid lease/sequence.

Passive revocation is polling, not instantaneous: target is the next sweep, plus database/scheduling time; in-flight events authorized before revocation cannot be recalled. Membership/lifecycle are re-read on every client operation. A database failure can reset visual presence without changing any durable simulation data. There is no second outbox stream for transient state. Existing durable session events/recovery remain unchanged.

Process bounds: 128 rooms, 64 accounts per room, four transports per account, 4096 connected world transports. Actor snapshots and cleanup scans are bounded by those caps. Deploy exactly **one API instance** for this feature. A SignalR Redis backplane, sticky sessions or SignalR groups alone cannot synchronize this in-memory store. Multi-instance deployment requires explicit room ownership/shared sequenced presence before enabling it. Server restart discards transient data by design. No capacity claim for 30 networked students has been established by the concurrency unit test; measure database query load, hub latency, memory and slow-client behavior before wider rollout.
