# Batch 4G-A — Classroom reliability remediation

## A. Root-cause analysis

Baseline branch `backend/bee-world-4e-handoff`, HEAD `a28200ffce98c936f087c40d14a25c46311bea3a`; baseline runtime sources `97cf58fdf35bdaa487f613f4ed7448e27f2c3ab4` (same relevant C#). Uncommitted 4F tooling/evidence was preserved in local commit `37d00dd` on `backend/bee-world-4g-reliability`; unrelated lobby/doc/test edits remain excluded. Remediation runtime `76b8ffa82ead6e4d47fa3613b815e7a88229ca05` has the long soaks; final runtime `a47e22cfa24a63f9100e5a77325da42c15c585d9` adds only the admission-review correction below. Both were tested from clean `.artifacts/4g-final` at their recorded revisions; intermediate `c694e15` is retained separately. No push or merge into another development branch was performed.

There are distinct contention mechanisms. Lobby joins/team/role selections increment the session version. Quotation append does **not** increment that version: the old persistence path read every event ID for the session before inserting an event, broadening serializable predicate dependencies. Readiness updates do not rewrite the session either; concurrent independent inserts/reads can still conflict through PostgreSQL serializable predicate/page/relation locks, especially on small tables. The 4F shared-session category must not be interpreted as proof that every operation updated the same row.

Presence revisions were assigned under `WorldPresenceStore`'s lock, then separate asynchronous callers sent them outside that synchronization boundary. Application sends could overtake one another despite an ordered transport. The production consumer detected genuine revision gaps and repeatedly fenced movement to recover snapshots.

The reproduced baseline logged 677 occurrences of SQLSTATE40001: 72 concurrent-update and 605 read/write-dependency occurrences. These are duplicated logging occurrences, not distinct requests/retries. Actual client retries are reported separately. The first full regression also exposed an existing admission-review race: approval and rejection did not increment their mapped Version token, allowing terminal rejection to overwrite approval while retaining enrollment. The final narrow fix advances that existing token on both transitions; a losing transaction rolls back and receives the existing HTTP409 concurrency response. No schema or admission-workflow replacement was needed.

## B. Changed files

Runtime files: API `Program.cs`, `WorldPresenceHub.cs`; Application `Abstractions/RuntimeAbstractions.cs`, `Actions/SubmitAction.cs`, `Runtime/ExecuteRound.cs`; Infrastructure `Persistence/EfClassroomWorkflow.cs`, `EfClassroomWorkflow.Lobby.cs`, `EfDecisionSlotService.cs`, `EfRuntimeStore.cs`, `EfTransactionRunner.cs`, new `SessionCommandLease.cs`; `World/WorldPresenceStore.cs`, new `WorldPresenceBroadcastQueue.cs` (all under `src/SimulationPlatform.*`). Tests: new `tests/Tests.Integration/SessionCommandConcurrencyTests.cs`, new `tests/Tests.Unit/WorldPresenceBroadcastQueueTests.cs`, extended `tests/Tests.Unit/WorldPresenceTests.cs`. Tooling: `scripts/classroom-load.cjs`, `run-classroom-load.ps1`, `sample-classroom-load.ps1`, new `summarize-classroom-contention.py`. Documentation: this report, `docs/bee-world-presence-v1.md`, and `docs/acceptance/4g/**`. No economic model, frontend, package reference, migration or wire schema changed. The unrelated lobby guard deletion, lobby tests and classroom workflow document remain outside these commits.

Also changed: `src/SimulationPlatform.Api/ClassroomEndpoints.cs`, `tests/Tests.Integration/ClassroomAdmissionBatch3Tests.cs` and `scripts/summarize-classroom-load.py`. Exact paths, including evidence, are in [changed-files.txt](acceptance/4g/changed-files.txt). The additive `ITransactionRunner.ExecuteForSessionAsync` has a default implementation for other adapters; model interfaces remain independent of worlds. Existing 4F files were preserved separately rather than represented as new runtime remediation.

## C. Transaction remediation

A PostgreSQL session-command advisory lease is acquired on the same physical connection **before** beginning the existing Serializable transaction. Queued commands therefore obtain a fresh transaction snapshot after the previous command commits. Session lifecycle, lobby, readiness, confirmation, correction and execution cooperate through this scope; unrelated sessions use different lock keys. Original version checks, unique keys, authorization, phase checks and serializable isolation remain. Retry limits are unchanged. Event deduplication now probes only candidate event IDs instead of scanning the session history.

Cancellation/rollback releases the lease. An uncertain release clears that connection pool before closing, so a connector with an unconfirmed lock is not returned for reuse. No additional connection, distributed service, schema or persisted state is introduced. The 64-bit namespaced SHA-256-derived advisory key has a theoretical collision risk; a collision would serialize unrelated commands, not grant access or mix data. The actual session UUID remains in every existing authorization and persistence check. This is a per-session database gate, not a global classroom lock.

## D. Presence remediation

Changes synchronously enter a bounded per-session/epoch channel under the same mutation lock that assigns revisions. One consumer dispatches that epoch in order, outside the store lock and any DB transaction. There are at most 256 streams and 128 pending entries per stream. Empty-room departure completes its writer; drained streams remove themselves. Send cancellation is one second, queue age is bounded to one second, and disposal cancels/drains receipts. Independent sessions have independent workers.

The guarantee is ordered dispatch of **retained events within a live epoch**, not exactly-once delivery. Full/old queues and failed sends remain best effort: revisions are never renumbered; the next retained higher revision exposes the gap, and authoritative/periodic snapshots remain the v1 recovery mechanism. If no later event is sent, the existing periodic recovery still applies. Old in-flight epochs can require a new snapshot during genuine transitions. No private data, economic event or decision receipt uses this transient queue.

The first ordered-delivery build eliminated revision disorder but still achieved only 90.46% connected duty at thirty: 28 timing-jitter rejections caused needless consumer recovery. The final hub waits asynchronously for at most 91ms before performing the existing movement validation, then re-reads authorization. The store retains its strict 90ms attempt spacing, lease/sequence, finite coordinates, geometry and speed checks. Account reads use no-tracking queries so a post-wait check cannot reuse a stale tracked account. No economic path waits for this movement delay.

## E. Before-and-after measurements and predeclared gates

Required correctness gate: zero unauthorized successes, duplicate active slots, wrong model outcomes, superseded execution or stale overwrites. Required reliability gate: no legitimate admission/decision retry exhaustion at 20/30 students. Targets retained from 4F: academic HTTP p95 <= 1000 ms / p99 <= 2000 ms; instructor execution p95 <= 2000 ms; movement p95 <= 250 ms / p99 <= 500 ms. New recovery target: existing consumer connected duty >=95% over the measured interval, including startup/quiescence, with zero reproducible server-induced reorder/gaps on healthy retained streams. Active queue must not overflow; tested soak memory must remain bounded with all streams reclaimed after departure. These are engineering gates, not external standards.

### Environment and method

Windows 11 Home build26300, i5-11400H (6 physical/12 logical cores), 16,905,072,640 bytes RAM. SDK10.0.404/runtime10.0.15. PostgreSQL17.11 in the existing local Docker VM (~7.63GiB available, no per-container CPU/RAM cap); max_connections100 and default Npgsql maximum pool100. One API process, generator/API/database on one workstation. This is not a cloud-host benchmark. Shared API5070 and `simulation_platform` were untouched. Dedicated API5072 used unique retained `simulation_4f_*` databases (existing harness safety prefix). All sixteen existing migrations, including `20261126062348_DecisionSlotsAndCorrections`, were applied; no new migration.

Every student registers/logs in independently. The instructor uses the established disposable test role bootstrap then ordinary JWT authentication. Admission requests/approval, Draft session joining, team/role assignment and readiness use existing APIs. Thirty students means fifteen independent buyer/seller markets. Sources/hashes/environment records identify each binary; final-version results are separated from earlier long soaks. No full long soak is claimed after the admission-only correction.

Bounds: 30 students, 15s HTTP timeout, five-minute deadline per size, movement interval5–180s, 1.5GiB emergency private-memory stop. Main matrix: admission concurrency10, confirmation/readiness30, 10s exploration. Combined bursts interleave readiness with confirmations and refresh workspaces every5s; each has 120s movement. Consumer comparisons use20s; final consumer soak120s. One invocation/configuration; cold-start costs are included, no separate warm-up or statistical confidence interval is claimed. Extra paced controls are diagnostics, not a participation requirement. Timing/resource samples come from the client and one-second process/PostgreSQL probes.

### Reproduced before/after

| Metric | Before | After (`76b8ffa`) |
|---|---|---|
| Six-student ordinary lifecycle | PASS, 28 retries | PASS, 0 retries |
| Twenty-student admission | FAIL at team selection, 65 retries before stop | PASS, 0 retries |
| Thirty-student staged admission/burst confirmation | FAIL HTTP409, 86 retries before stop | PASS with concurrent admission too, 0 retries |
| Thirty-student readiness exhaustion | Reported in 4F; new baseline stopped at confirmation | 0 retries, p95 342ms |
| Six-player consumer connected duty | 64.31% | 99.79% |
| Thirty-player consumer connected duty | 53.07% | 99.46% |
| Thirty-player movement p95 (short raw workload) | 31.9ms in failed burst | 23.6ms in completed lifecycle |

Consumer figures include startup/quiescence; the baseline is comparable to historical ~34%/~46% recovery time. No new 2/20 consumer baseline was measured. Failed runs stop early, so their economic latencies are not complete-class measurements. [Before](acceptance/4g/before/summary.json), [intermediate](acceptance/4g/intermediate/summary.json) and [after](acceptance/4g/after/summary.json) retain actual conditions and failures. Intermediate thirty-player connected duty90.46% missed the95% gate and was not accepted as the final result.

Short lifecycle at `76b8ffa`, milliseconds:

| Students | Markets | Retries | Join p95 | Confirm p95 | Ready p95 | Execute p95 | Movement p95 |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 2 | 1 | 0 | 215 | 198 | 114 | 130 | 12 |
| 6 | 3 | 0 | 85 | 46 | 87 | 36 | 11 |
| 20 | 10 | 0 | 89 | 532 | 271 | 42 | 19 |
| 30 | 15 | 0 | 99 | 711 | 342 | 45 | 24 |

Unchanged-consumer20s tests at2/6/20/30 all passed: connected duty99.83%/99.79%/99.60%/99.46%, with no rejected moves or revision regressions. The two-minute thirty-player consumer soak accepted32,506 moves (~271/s, not a certified300/s), p95 24.8ms/p99 29.6ms, connected duty99.74%. Its390 recovery/entry calls match initial plus periodic snapshots, with no extra churn. The harness loads the real TypeScript consumer/bridge headlessly and records its source hash; this is not a new mock consumer.

### Database and resources

Sampled lock waiters are now advisory waiters rather than retry storms. Short thirty-student burst observed51 connections including the probe and15 waiters; combined thirty observed71 connections and14 advisory waiters, with no deadlocks or logged SQLSTATE40001. One-second sampling cannot capture every wait or precise acquisition duration. PostgreSQL `conflicts` is not a Serializable-abort counter; rollbacks include normal read-only disposal/expected domain errors and must not be labeled failed student operations.

EF transaction begin-to-commit/dispose distributions are separate from HTTP queueing: [sanitized transaction/queue evidence](acceptance/4g/after/contention-summary.json). Early mixed-run Serializable p95 diagnostics were about39ms confirmation,10ms join and20ms round readiness; final aggregate evidence is authoritative. No precise DB CPU attribution, query-plan or N+1 certification is claimed. Pool/retry limits were not increased.

Combined CPU p95 was2.2%/6.1%/8.4% of twelve logical processors at6/20/30, with higher short burst peaks. Combined thirty peak private193MiB/working set308MiB; private first/last139/126MiB. Consumer soak thirty peak private179MiB, first/last123/137MiB. Across the short matrix peak private246MiB/working set356MiB. No unbounded growth was observed over these bounded runs; multi-hour stability remains unverified. Queue samples peaked at15 pending entries, with zero drops/failures; drained intervals and final shutdown show zero streams/pending. An intentional API restart ends the old log with active transient presence, which is expected state loss rather than durable corruption.

## F. Combined workload

Two-minute combined runs at `76b8ffa` all passed, with zero client retries, rejected movements or revision regressions:

| Students | Accepted moves | Confirm p95 ms | Ready p95 ms | Movement p95 ms | Correct markets |
|---:|---:|---:|---:|---:|---:|
| 6 | 4,766 | 142 | 61 | 8.8 | 3 |
| 20 | 15,604 | 760 | 223 | 15.1 | 10 |
| 30 | 23,310 | 1079 | 269 | 20.6 | 15 |

**P2 miss:** thirty-student confirmation p50/p95/p99 was674/1079/1099ms. The one-second p95 target is exceeded by79ms; p99 remains below2s. This is bounded queueing without retry exhaustion, but must not be reported as full responsiveness compliance. Full per-operation p50/p95/p99 is in [combined results](acceptance/4g/after/final-combined.json). Final-version short matrix is recorded separately.

Every cycle checks receipt recovery, distinct-confirmation conflicts, missing confirmation, correction reason/audit, generation fencing, stale retry rejection, deliberate reconfirmation, readiness, independent midpoint/no-match expectations, withheld results, Reflection and Completion. World-only socket interruption preserves economic HTTP receipts. All-player reconnect creates a new epoch and unique roster (combined thirty ~106ms locally). Multiple tabs share one actor; obsolete leases/stale sequences fail. Pause/resume and completion are exercised.

Six-student security/restart case passed30 assertions: foreign classroom/session, wrong instructor/side/quantity, duplicate execution, Running membership immutability, Draft participant removal, correction and durable outcome/receipt recovery. Restart recovery was~4.4s. Separate six-student TCP proxy (100ms plus0–25ms jitter per chunk/direction) preserved correctness/no retries, but movement p95 625.5ms **missed**250ms. Confirmation p95 348.8ms, execution341.4ms, class reconnect~1.4s. This is neither true packet loss nor campus Wi-Fi certification. Draft admission precedes launch; economic access never requires presence or movement.

## G. Regression results

Initial clean validation: Release build passed;146 unit and6 architecture tests passed; PostgreSQL150 passed/1 failed (the admission race above). That failure is retained. After the two token increments, all6 targeted admission tests passed, including six approval/rejection races with Version+1, one terminal audit and matching enrollment. Full final suites are recorded separately in the validation evidence.

**Final fresh validation at `a47e22c`:** Release build passed (0 errors,22 existing advisory/analyzer warnings);146 unit,6 architecture and151 PostgreSQL integration tests passed,0 skipped: **303 total**. Integration duration~72s. See [validation.json](acceptance/4g/validation.json). Final6/20/30 live matrix also passed with0 retries: confirmation p95 187/567/758ms, readiness109/252/397ms, execution119/94/53ms, movement13/18/25ms. Final thirty-student production consumer20s passed99.26% connected duty,0 rejects/regressions, and final six-student security/restart passed30 assertions. [Final-version evidence](acceptance/4g/final/summary.json) is separate from the pre-admission-fix long soaks.

New coverage includes thirty real-JWT clients joining/confirming/readiness without client retries; Serializable isolation; lease cancellation/reacquisition and inter-session progress; concurrent ordered movement and snapshot fencing; independent slow session; bounded overflow exposing a real gap; aged backlog; stream cap; shutdown cancellation/receipt settlement; strict jitter/rate/lease validation. Existing policy-v1/v2, correction/close races, stale-generation, authorization, privacy and presence integration tests remain enabled.

## H. Academic integrity

CompetitiveMarket equations, one-unit policy-v2 input restriction, first-committed slot ownership, immutable evidence, generation fencing, independent markets, instructor execution and release rules are unchanged. Model interfaces have no world/renderer dependency.

Known fixtures independently verify bid>=ask matching and midpoint price, including equal quotes and no-match cases. Corrected bid90/ask20 yields55. Commit-order-dependent confirmation selection is not described as order independent. No personal wealth, welfare, efficiency or classroom-wide equilibrium claim was introduced.

## I. Deployment limitations

Presence remains single-instance. PostgreSQL coordinates session commands across cooperating instances, but this is not certification of distributed presence. Local workstation results do not certify remote hosting, constrained CPUs, TLS/proxies, campus Wi-Fi or hour-long sessions. No database reset/drop or paid infrastructure is authorized/performed.

Acceptance databases/audits are retained; ordinary regression fixtures dispose only databases they created. No new dependency was installed. Tooling reuses existing SignalR8.0.29(MIT), ws7.5.13(MIT), TypeScript(Apache-2.0), Node/Python standard libraries. Existing PKCS advisory warnings remain; no unrelated dependency upgrade was attempted. See build evidence rather than assuming historical SSH.NET warnings establish direct runtime exposure.

## J. Frontend handoff

Presence v1 and paired-quotation v1/v2 wire contracts remain unchanged. No frontend patch, smoothing workaround or changed revision numbering is required. Clients must retain genuine gap/epoch recovery and idempotent confirmation recovery. Additive operational logs expose queue counts only, not identities, positions or decisions.

Routes `/hubs/sessions`, `/hubs/world`, bootstrap and academic HTTP APIs retain their schemas. A valid movement invocation may now wait up to91ms for pacing jitter; do not increase transmission frequency or remove reconciliation. Concurrent instructor review uses existing HTTP409 `concurrency.conflict`. Use the [executable rerun guide](acceptance/4g/README.md) and exact environment fingerprint; do not assume shared5070 is this binary. Dedicated test APIs are stopped after validation. No credentials are committed.

## K. Classroom readiness assessment

| Scale | Classification | Scope/conditions |
|---|---|---|
| Six-student supervised pilot | **READY WITH CONDITIONS** | Correct measured local lifecycle/consumer and regressions; use reviewed single-instance hosting, instructor supervision and direct academic access. |
| Twenty-student classroom | **READY WITH CONDITIONS** | No retry exhaustion; mixed120s run and final short matrix pass responsiveness/correctness. Validate intended host/network and operational prerequisites before actual teaching. |
| Thirty-student classroom | **NOT READY** for unrestricted classroom acceptance | Correct15-market execution,0 retries, bounded resources and recovery improvement are verified locally. Combined confirmation p95 1079ms misses the predeclared1000ms target; intended host/network remains unverified. No target was silently waived. |

[Gate record](acceptance/4g/gates.json): required correctness, retry-exhaustion, healthy ordering/recovery and boundedness checks passed in the exercised scope. P2 responsiveness is **not fully passed**, as documented. None of these classifications certifies production or multi-hour operation. The remaining thirty-student issue is bounded latency/hosting validation, not the previous lost-progress/retry-exhaustion failure.

## L. Remaining risks

- P2: thirty-student mixed burst p95 exceeds target79ms; synthetic delayed-network movement misses its target.
- Operational prerequisite: validate intended single-instance host, HTTPS/WSS/proxy, pool budget, backups/rollback and token-expiry/revocation policy. The session hub does not set `CloseOnAuthenticationExpiration`; the world hub does. This previously documented policy review was not silently changed.
- Not verified: true packet loss/campus Wi-Fi, multi-hour/long-idle stability, sustained300 accepted moves/s, every DB/network fault and distributed presence. Failure/overflow/cancellation are bounded unit fault tests, not a slow-client Internet certification.

## M. Next recommended milestone

Repeat the bounded acceptance on the intended single-instance host, then a supervised six-student teaching pilot with direct academic access available. Re-measure thirty-student mixed bursts and networking before declaring unrestricted classroom readiness. Pursue another query/critical-section optimization only if deployment measurements justify it; no new economic/gameplay feature is needed.
