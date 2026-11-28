# Paired Quotation Laboratory v2 confirmation and correction protocol

Batch 4C backend handoff, 2026-11-26. [Consumer types](contracts/paired-quotation-v2.ts), [implementation report](bee-world-batch-4c.md). These rules require explicit scenario gameplay binding `Honeyville.PairedQuotation` version **2**. The mathematical model remains `Economics.CompetitiveMarket` / `1.0.0`; world/projector/presence versions are unchanged. The [v1 guide](bee-world-paired-quotation-v1.md) and contract continue to describe v1 sessions.

## Select and freeze the policy

The existing instructor authoring templates API now also offers `HONEYVILLE_PAIRED_QUOTATION_V2`. Its content explicitly includes `pairedQuotationLaboratory:true` and `gameplayPolicyVersion:2`. An absent version still selects policy 1; a version without the laboratory flag or an unknown version is rejected. Publishing and session creation use the existing immutable version/hash/frozen-manifest path. Do not change old drafts/publications/sessions automatically or reinterpret their quantities/submissions.

V2 retains two designated roles, one period, the installed Honeyville binding, no policies/shocks and existing information grants. It rejects additional declarative rules that could invalidate a reopened opportunity. Initial synthetic configuration remains one entry/unit per side; v2 separately enforces **submitted quantity exactly one**. A failed quantity check does not change the value or consume a slot.

Starting a v2 session creates one durable slot per team/period/action, tied to the existing designated account and assignment. The instructor/Draft lobby establishes roles before start; quotation arrival never chooses a role. Different sides and teams have independent slots. The first successfully committed confirmation from a designated account seals its slot; concurrent contradictory confirmations from that account are **commit-order dependent**. This is not order-independent intent selection or a priority rule between students.

## Student workspace and confirmation

The existing Student workspace route remains:

`GET /api/v1/economics/competitive-market/sessions/{sessionId}/workspace`

For v2 it returns `protocolVersion:2`, `gameplay.version:2`, quantity input bounds 1/1 and `decisionSlots` for the caller's own designated side only. Existing v1 responses remain protocol 1 and omit the new optional fields. V1 clients must not coerce a protocol-2 response into the old schema; update the frontend consumer explicitly before enabling v2 in classrooms.

Each slot reports team, originating period, action/role, designated user, generation, `open/confirmed/reopened` state, current confirmation ID, `correctionPending`, `wasReopened`, `canResubmit`, and ordered own correction receipts. The initial generation is 0. Confirmation retains that generation; only instructor reopening increments it. `wasReopened` stays true after reconfirmation; `correctionPending` clears once the student confirms the reopened generation. `canResubmit` means the designated user may create a confirmation now, including initial submission; it is false when confirmed, paused, closed or invalidated. The action's `canSubmit` reflects that slot state plus session/phase/role eligibility. Backend validation remains final.

POST to the existing `/api/v1/sessions/{sessionId}/actions` with Student JWT, a stable `Idempotency-Key` and the existing body plus `expectedSlotGeneration`:

```json
{
  "teamId":"11111111-1111-1111-1111-111111111111",
  "roleAssignmentId":"22222222-2222-2222-2222-222222222222",
  "actionCode":"SUBMIT_BUYER_BID",
  "payload":{"price":100,"quantity":1},
  "expectedRound":1,
  "expectedPhase":"Decision",
  "expectedSlotGeneration":0
}
```

Prices remain numeric decimal inputs in the existing 0–10000 range. Quantity must be integer one; sending 2, a string, a fraction, zero or a negative number never silently clamps it. The existing numeric JSON validation and exact-price frontend guidance remain applicable. No world position, presence connection, movement lease or proximity is required.

202 is the original immutable submission acknowledgment, not a trade. A same-key/equivalent active-generation retry returns that receipt without adding input. Different keys cannot add another current confirmation. An identical payload under a fresh key is a distinct request and receives `market.quotation_already_confirmed` once the slot is occupied. Keep keys/body stable for uncertain outcomes and recover the workspace before retrying.

The existing Running-status HTTP gate still applies to POSTs; paused/completed clients use read-only recovery. Previously accepted acknowledgments can become historical after an instructor correction. The workspace lists original and new receipts; superseded rows have `status:"superseded"` and `executionEligibility:"superseded"`; the active row has `executionEligibility:"effective"`. Effective identifies the current candidate, not a guarantee of execution: current designation, readiness, phase and other invariants are revalidated. Generic session recovery similarly labels superseded rows. Neither payload is deleted or changed.

## Instructor reopen command

Owned-instructor endpoint:

`POST /api/v1/economics/competitive-market/sessions/{sessionId}/quotation-slots/reopen`

Requires Instructor platform authorization, current owned-course access, a bounded `Idempotency-Key`, exact target and nonblank reason of at most 2000 characters:

```json
{
  "teamId":"11111111-1111-1111-1111-111111111111",
  "period":1,
  "actionCode":"SUBMIT_BUYER_BID",
  "expectedGeneration":0,
  "reason":"Student requested correction of a mistaken quotation before closure."
}
```

Reopening is permitted only in **Decision**, with status Running or Paused, before **any** team execution record for that period. Locked is already closed, even if no model has executed yet. A paused correction creates no right to submit until the instructor resumes. The designated participant and assignment must remain active; this command cannot transfer a role or its slot to another account.

The transaction voids the old confirmation for execution, increments generation, leaves the slot reopened/pending, appends a correction record plus audit/lifecycle evidence, and clears only that designated student's current-period readiness. The opposite side's slot, quotation and readiness are untouched. The original price/quantity remain in `action_submissions`. The command contains no new quotation payload; the instructor cannot use it to change the student's price secretly.

200 returns an immutable `DecisionSlotCorrection` receipt: correction ID, session/team/period/action, new generation, voided submission ID, instructor ID, normalized reason and timestamp. Repeating the exact instructor operation/key returns that receipt, including after subsequent confirmation or execution, **without repeating the reopen**. It is not a statement that the slot is currently open. A changed request/key association conflicts. A fresh key targeting an old generation cannot void a newer confirmation.

After recovery, the student sees the reason, generation 1 and reopened state, explicitly reviews a new quotation and confirms with a **new** key and generation 1. The old key is never reused for the new opportunity. Submitting the old acknowledgment/key receives `decision.confirmation_superseded`; a new key carrying the old generation receives `decision.slot_stale`. Neither can restore the voided quote.

No automatic amendment, resubmission, price replacement or opposing-side disclosure occurs. The instructor remains responsible for equitable deadlines and correction reasons; reasons should not copy counterpart private quotations. An audit trail does not establish that every pedagogical judgment is fair.

## Instructor execution readiness

`GET /api/v1/economics/competitive-market/sessions/{sessionId}/decision-readiness`

Instructor-owned, private/no-store. Returns protocol 2, session/period/phase/status and each team's designated slots, effective confirmation IDs, readiness blockers, completed execution flag and `canExecute`. It contains no quotation prices, private schedule values or model welfare. Representative blockers are `BUYER:confirmation-missing`, `BUYER:correction-pending`, `SELLER:not-ready`, `BUYER:designation-invalid`, `slots-unavailable`, `execution-started`, `already-executed`.

Use this endpoint for v2 instructor progress rather than counting all historical submission rows in the legacy diagnostic console. After correction there can legitimately be three or more historical rows but exactly two effective model inputs. Raw inspection remains audit/history, not the effective-input counter. Readiness is a consistent read, not an authorization token; commands revalidate it.

The student must mark round readiness again after reconfirming. Superseded work cannot satisfy v2 readiness. Closing/executing requires both active designated confirmations, quantity one and the ordinary readiness/phase requirements. Execution filters to the two current confirmation IDs, then calls the unchanged mathematical model. Missing or pending correction blocks; no synthetic fallback or hidden winner is chosen. Existing execution uniqueness prevents double execution. Once Locked/execution has begun, a new correction is rejected; executed results are never rewritten. The original all-team result release and Reflection/Completed retention remain intact.

## Frontend concurrency and recovery requirements

- Keep academic forms available directly from the session UI; a facility visit is an optional entry point.
- Include generation in pending-operation/cache identity alongside user/session/team/period/assignment/action. The Batch 4B operation key without generation is insufficient for a reopened opportunity.
- Separate historical receipt display from current slot eligibility. An acknowledgment arriving after a reopen may be a valid receipt from before correction; it must not overwrite a newer-generation workspace or automatically reseal a local form. Refresh and compare generation/confirmation ID.
- Before uncertain retries recover authoritative state. Same generation/current confirmation can resolve a lost acknowledgment. A changed generation ends that pending opportunity and requires explicit student action; never regenerate a key and replay the old quotation automatically.
- Show the correction reason and superseded history only to authorized own-side/instructor views. No opposing quotation is included in the correction DTO or public SignalR messages.
- After correction, confirmation, readiness change, session invalidation, reconnect or focus, coalesce HTTP workspace/readiness refresh. Existing `SessionStateChanged` invalidation remains the notification; no new economic SignalR stream is introduced.
- Disable ordinary new-confirmation controls when confirmed. An eligible idempotent receipt retry is distinct from permission to create a new quotation.
- Old v1 scenarios retain native quantities/ambiguity behavior. Choose UI by authoritative protocol/gameplay version, not by world template alone. No frontend was modified in Batch 4C.

## Errors and persistence

| HTTP | Code / interpretation |
|---|---|
| 401/403/404 | Existing authentication/role/owned-session rules; foreign/missing slot is 404 `decision.slot_not_found` |
| 422 | `market.quantity_fixed`, `decision.slot_context_required`, `decision.correction_reason_required`, existing malformed-input errors, `readiness.confirmation_required` |
| 409 | `market.quotation_already_confirmed`, `decision.slot_stale`, `decision.confirmation_superseded`, `decision.slot_not_confirmed`, `decision.correction_closed`, `decision.correction_pending`, `decision.designation_invalid`, `idempotency.conflict` |
| 409 contention | Existing `concurrency.conflict`/duplicate mappings can remain after contention. The v2 API makes one retry in a fresh scope to resolve same-key receipt or specific distinct-confirmation conflict; it does not loop over dirty EF state |

The additive migration creates `runtime.decision_slots` and `runtime.decision_slot_corrections`. Slots have a composite primary key per session/team/period/action and optimistic version checks. Corrections have unique instructor/key and slot/generation identities, link the voided submission, and are append-only through the application. Database foreign keys restrict deletion of referenced evidence. No claim of resistance to arbitrary administrator edits or a universal database append-only trigger is made.

Apply migration `20261126062348_DecisionSlotsAndCorrections` before enabling v2. Old sessions are not backfilled. New slot state survives server restart. Rollback refuses to drop these tables when any slot/correction data exists; use an explicit archive/restore/retention procedure rather than deleting evidence. Back up and coordinate application/consumer deployment. World presence retains its existing single-instance limitation; these economic operations use shared PostgreSQL transactions and do not depend on presence.
