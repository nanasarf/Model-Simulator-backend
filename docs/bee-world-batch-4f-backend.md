# Batch 4F-B — Classroom-scale backend assessment

## A. Executive assessment

**The existing backend is not ready for unrestricted 20–30-student classroom use.** Its model calculations and durable quotation slots remained correct in completed tests, but real contention exhausted bounded retries during admission, confirmation and readiness bursts. A separate ordered-delivery problem produces frequent presence revision gaps; the existing consumer recovers them, at substantial usability cost.

Six students can proceed to a **supervised nonproduction academic pilot with conditions**, using the direct quotation workspace, prepared roles, recovery/retry supervision and no dependence on multiplayer movement. This is not approval of smooth six-player world exploration. Twenty and thirty students are **NOT READY** for unrestricted simultaneous classroom operation. A successful paced 30-student experiment is diagnostic evidence, not a workaround students should be required to administer themselves.

No runtime, equations, scenario rules, migrations, dependencies or frontend files were changed. This batch adds bounded real-network test tooling and evidence. The observed problems deserve a focused correctness-preserving reliability patch, followed by the same workloads again.

## B. Tested implementation

Audit baseline: branch `backend/bee-world-4e-handoff`, HEAD `a28200ffce98c936f087c40d14a25c46311bea3a`. Runtime sources are identical to clean implementation `97cf58fdf35bdaa487f613f4ed7448e27f2c3ab4`; unrelated lobby/document/test edits are preserved outside the tested clean checkout. A separate API/unique database will be used, without changing the shared 5070 environment.

Tests ran 2026-12-03 UTC on Microsoft Windows 11 Home, build 26300, Intel i5-11400H (6 physical/12 logical processors), 16,905,072,640 bytes RAM (approximately 15.75 GiB). SDK 10.0.404; the API loaded .NET 10.0.15/CoreCLR file version `10,0,1526,53008`. The clean API assembly SHA-256 is `31443AC53DB53772A895C75D714A9E01CBEA9048D2ABB9ABC45FF8578070A423`. The shared 5070 API was not restarted or loaded by these tests.

Dedicated API: `http://localhost:5072`, Development, AI generation disabled, one API instance for the test database. Target database: **`simulation_4f_20261203063717_37b5fc`**, PostgreSQL **17.11** in the existing local Docker PostgreSQL container; a separate `simulation_4f_20261203063534_ed12be` database was used for the diagnostic smoke. Both were newly created; no shared database reset, deletion, configuration change or migration rollback occurred. Normal initialization applied all 16 migrations, including `20261126062348_DecisionSlotsAndCorrections`. `/health/ready` checked the actual configured database at each run.

The PostgreSQL server is shared with the otherwise idle handoff database. Docker reported a 7.628 GiB VM memory budget, no per-container memory/CPU limit, and PostgreSQL `max_connections=100`. Npgsql pooling was unchanged: minimum 0, maximum 100 per connection-string pool, connection timeout 15 s and command timeout 30 s; these are the provider defaults, not tuned limits ([Npgsql documentation](https://www.npgsql.org/doc/connection-string-parameters.html)). API/load generator ran on the same workstation; database traffic traversed the local Docker port. This is not a limited cloud VM, dedicated benchmark host, physical student-laptop cohort or campus Wi-Fi test.

Original structured environment/build metadata: [environment.json](acceptance/4f/environment.json). Process IDs may be stale after intentional isolated restarts; they are provenance, not an instruction to kill a current process. Raw local artifacts are retained under `.artifacts/4f/20261203063717_37b5fc/`.

## C. Test methodology and predeclared acceptance rubric

Thresholds below are engineering targets for this introductory classroom, not industry standards. They were chosen before final measurements. Local targets do not certify a cloud deployment or campus Wi-Fi.

| Priority | Requirement | Provisional criterion |
|---|---|---|
| P0 | Identity, role, isolation, durable slots, mathematical results | Zero incorrect authorization successes, double execution, duplicate active confirmations, lost accepted decisions or wrong outcomes |
| P1 | Completed academic lifecycle | All participants recover receipts and results; no unresolved infrastructure errors; explicit bounded retry counts reported separately |
| P1 | Presence correctness | Exactly one actor per account, recoverable rosters, clean leave, exclusive controller lease, stale updates rejected |
| P2 | Academic HTTP latency | p95 <= 1000 ms, p99 <= 2000 ms; instructor close/execution p95 <= 2000 ms |
| P2 | Movement responsiveness | Invocation p95 <= 250 ms, p99 <= 500 ms; offered rate and missed schedule slots reported, not hidden by backpressure |
| P2 | Recovery | Explicit reconnect and snapshot recovery <= 5 seconds without duplicate actors |
| P2 | Resources | API private bytes < 1 GiB; no sustained machine-wide CPU saturation; no unexpected DB deadlocks/timeouts; memory trend reported rather than claiming a short run proves no leak |
| P3 | Optimization | Change runtime only after a measured bottleneck; retain all P0 semantics and compare the same workload |

Safety: maximum 30 students plus instructor, bounded per-request timeout, per-run deadline, finite iterations; stop on P0 mismatch or repeated 5xx. Synthetic test data only, no physical deletion/reset of the shared database. Test database and processes are explicitly named. Credential/token values remain only in memory/process environment, never results. Any resource monitor or proxy is stopped in finally/controlled cleanup. Expected negative-test rejections are recorded separately from unexpected failures.

Profiles: A uses real registration/login, classroom request/approval, session/team/role/readiness workflows and hub entry; B offers legal bounded movement near the spawn corridor, idle intervals and recovery; C mixes scheduled and burst confirmation, duplicate/conflicting requests and instructor correction; D completes all independent team markets through released results, Reflection and Completion. Enrollment/join occurs while Draft admission is open, followed by instructor launch: the existing implementation does not admit new students to a Running session. Recovery/connection entry after launch tests the supported late-network-arrival case instead of inventing a running-session join mechanism.

Every classroom student had a separate registered/logged-in account. Instructor grants used the established local bootstrap pattern **only in the explicitly named isolated database**. Admission requests, approvals, team/role selections, publication, launch and decisions used authenticated HTTP; no participant rows were fabricated. A 30-student class had **15 separate pair markets**, not one shared market. Negative ownership tests used an additional nonparticipating synthetic instructor; those actors are not counted as world participants.

The instructor used HTTP controls throughout. The final repeated-six and uncontended-soak runs also connected the instructor to the session hub; instructor world-avatar presence was not measured. Thus the final soak has thirty student world connections and thirty-one session connections, not thirty-one moving avatars.

HTTP timings use Node's monotonic clock from send through full response read; logical timings include any bounded conflict retries, and attempt counts are retained. One in-flight movement per actor, 100 ms after acknowledgment, gives an upper bound below 10 Hz under latency; mixed movement includes stop/idle intervals and valid positions near spawn. Consequently the achieved rate is reported, not a claim that 300 movements/s was sustained. The raw harness recovers periodically, whereas a separate test loads/transpiles the **existing** frontend `WorldPresenceClient` and bridge without modifying them. The latter exercises real gap-triggered recovery headlessly, not Phaser rendering or a mocked browser.

The initial matrix used up to ten concurrent lobby flows, six-way account/admission provisioning, full quotation/readiness bursts and at most five client attempts for narrowly identified concurrency conflicts (40–160 ms backoff plus 0–60 ms jitter). Business conflicts are not retried into new opportunities. Cases <=6 distribute initial confirmations in 50 ms increments; >=10 use bursts. Diagnostic pacing explicitly reduces lobby flows to one and confirmation/readiness writers to two. These conditions are in the JSON and must not be silently compared as equivalent workloads.

Warm-up: readiness plus two model-catalog reads before each case, then real workspace/bootstrap requests. There was no long steady-state warm-up; the first two-student run includes cold endpoint/JIT costs. Initial 2/6/10/20 matrix runs once; six students repeat once; twenty has a staged-admission follow-up; thirty has multiple failed and paced follow-ups plus a final two-minute soak. Tail percentiles from only a few execution/confirmation requests are descriptive, not confidence bounds. Resource sampling is approximately once per second, with actual timestamps used for CPU deltas; short lock waits can be missed. Some staged runs have incomplete resource coverage, explicitly null in the summary.

HTTP response/request body byte counts exclude headers. Measured WebSocket payload bytes include JSON protocol handshakes, notifications and acknowledgments, but exclude framing/TCP/TLS overhead. Delivery timing uses one generator clock and sequence-to-send correlation; it is not cross-host clock synchronization. API CPU is normalized to all 12 logical processors; 100% means the entire 12-thread machine, not one core. Source/source-consumer hashes are recorded in later runs. Windows background activity and the shared PostgreSQL server remain confounders; the final soak had no overlapping load generator or regression suite.

## D. Capacity matrix

All timings below are client-observed milliseconds. PASS in a raw result means its scripted correctness/lifecycle checks completed; it does not override the predeclared performance rubric or certify the production consumer.

| Students / markets | Workload | Outcome | Workspace p95 | Confirm p95 | Movement p95 | Execute p95 | Client conflict retries |
|---|---|---|---:|---:|---:|---:|---:|
| 2 / 1 | Initial 20 s, concurrent lobby | Completed | 112.4 | 212.6 | 11.5 | 133.9 | 3 |
| 6 / 3 | Initial 20 s, concurrent lobby | Completed | 35.3 | 43.0 | 11.1 | 42.1 | 17 |
| 6 / 3 | Repeat 20 s, concurrent lobby | Completed | 40.5 | 249.1 | 11.6 | 105.0 | 22 |
| 10 / 5 | Initial 20 s, quotation burst | Completed | 56.5 | 759.5 | 11.1 | 37.4 | 65 |
| 20 / 10 | Concurrent lobby | **FAIL: join retry exhaustion** | — | — | — | — | 39 before stop |
| 20 / 10 | Staged lobby, decision/readiness burst, 20 s | Completed, **confirmation p95 misses 1 s target** | 124.1 | 1223.3 | 17.4 | 31.6 | 68 |
| 30 / 15 | Staged lobby, quotation burst | **FAIL: confirmation retry exhaustion** | 148.6 | 1471.0 (partial) | 40.6 (partial) | — | 67 before stop |
| 30 / 15 | Lobby staged, confirmations limited to 2, readiness burst | **FAIL: readiness retry exhaustion** | See JSON | See JSON | See JSON | — | 75 before stop |
| 30 / 15 | Lobby 1, confirmations/readiness 2, 20 s | Completed under pacing | 199.2 | 208.1 | 23.0 | 48.1 | 8 |
| 30 / 15 | Same pacing, final uncontended 120 s | Completed under pacing | 114.6 | 453.4 | 19.0 | 34.9 | 9 |

The initial matrix stops at the 20-student failure; it did not attempt thirty-player simultaneous admission afterward. Thirty was actually tested in the separate profiles, where later academic bursts failed. No 30-student result is extrapolated from six. Failed cases preserve the partial workload/data and are not counted as full lifecycle completions.

Primary evidence: [initial matrix](acceptance/4f/results.json), [staged admission](acceptance/4f/staged-admission.json), [staged confirmations](acceptance/4f/staged-confirmations-30.json), [paced thirty](acceptance/4f/paced-writes-30.json), [repeat six](acceptance/4f/repeat-six.json), [final soak](acceptance/4f/soak-uncontended-30.json), [complete statistical summary](acceptance/4f/summary.json). Full p50/p95/p99, maxima, attempt counts and response codes remain in those artifacts; the table does not hide retry latency.

## E. SignalR performance

Raw-protocol final soak: **23,414 accepted moves over 120 s**, approximately **195.1/s** for thirty mixed active/idle actors; no movement rejection. Invocation p50/p95/p99 **9.9/19.0/29.0 ms**, max 286.7 ms. There were **702,420 matched delivery-latency samples**, thirty per accepted movement, with p95 18.8 ms and p99 28.7 ms. The implementation sends to all current world connections **including the sender**, so the measured fan-out is about 5,854 recipient deliveries/s in this workload, not 8,700 or 9,000 measured deliveries/s. Those larger numbers remain theoretical for a different offered rate.

The whole soak profile received **356,471,848 WebSocket payload bytes** and sent **7,183,356**, including lifecycle/recovery overhead. These are actual payload counts, not packet-capture bandwidth or a serialization CPU breakdown. There was no exposed queue-depth/backpressure metric; no queue-capacity or serialization-cost claim is made from invocation timings alone.

**Ordering matters more than the low raw latency.** The same soak recorded 105,643 non-increasing revision observations and 170,415 forward-gap observations across receiver streams. These counters are transitions in received revisions, not unique lost packets. Store mutation increments revisions under a lock, but `WorldPresenceDelivery.Send` runs outside that lock on concurrent hub/cleanup paths. Concurrent asynchronous fan-out therefore need not arrive in revision order. Ordered TCP transport does not order independently scheduled application sends. Recovery succeeds, but repeatedly pausing for snapshots is expensive.

The actual existing consumer was tested for 20 seconds at each size, with continuous legal pose proposals:

| Students | Accepted moves | Entry/recovery calls | Time in existing consumer's `connected` view | Movement p95 |
|---|---:|---:|---:|---:|
| 6 | 700 | 360 | 66.5% | 12.4 ms |
| 30 | 2769 | 2751 | 53.9% | 27.9 ms |

All consumers ended with complete unique rosters. The duty fraction includes setup and 1.5 s of final quiescence; it measures the actual client's published connection/recovery status, not network uptime or rendered FPS. There was no predeclared duty-fraction threshold, so this is an exploratory usability finding rather than a retroactively invented benchmark. Nonetheless, 33–46% of that interval outside `connected` is material recovery churn. Actual consumer evidence: [actual-consumer-6-30.json](acceptance/4f/actual-consumer-6-30.json); the exact loaded source SHA-256 is included. No frontend files were edited or copied into backend runtime.

The actual six-player consumer had two `world.rate_limited` timing rejections, which invoke its normal retry/recovery path; the thirty-player consumer had none. Those expected guards are separate from infrastructure failures and do not explain away the thirty-player gap-recovery result. No impossible-position rejection is counted as a throughput failure.

Recovery checks passed: all-world abrupt socket termination followed by a new epoch and unique roster; HTTP receipt recovery while world transport was down; single-player stop/start; exclusive new-tab lease and same actor identity; stale sequence rejection; pause/resume; completion rejection; leave/disconnect cleanup. In the final soak, whole-class reconnect took **92.2 ms**, single reconnect **20.4 ms** on localhost. A separate six-student API restart recovered the durable receipt/result and a new complete presence epoch in **4368.5 ms**, including startup, one explicitly counted stale HTTP-connection retry and both hubs. Transient positions reset on restart; authoritative economic state did not.

Final soak API private memory peaked at **311.1 MiB**, working set **414.1 MiB**. Private memory was 285.9 MiB at its first sample and 137.5 MiB at its last; no monotonic growth was demonstrated. CPU p95 was **10.1% of 12 logical processors**, maximum sampled 37.8%. This is a two-minute bounded soak, not a proof of no leak, hour-long idle expiry or long-term cancellation/subscription stability. Object allocation and individual swept-geometry CPU costs were not separately instrumented. Source bounds remain 128 rooms, 64 players/room, four connections/account and a 30 s stale-presence lifetime; cleanup runs every 2 s. The test's movement and roster activity continually refreshes presence, so a 30 s silent-idle expiry remains covered by regression tests rather than this live soak.

## F. Economic concurrency

Completed lifecycles verified one active durable slot/side, fixed-one-unit enforcement, correct period association, original receipt recovery, distinct-key conflict, audited correction and generation increment, stale/superseded retry denial, deliberately renewed confirmation, readiness, execution and released outcomes. Persistent SQL checks verify `students` slots/current confirmations, one correction and `students/2` completed execution records. The original confirmation remains evidence; execution selected the correction. No accepted quotation was observed lost or silently overwritten.

The burst failures are real P1/P2 findings. Joins, team/role changes and readiness update the same `SessionRow.Version` under serializable transactions. Quotations append to the same session aggregate; the existing decision recovery performs only one fresh-scope server retry. Independent pairs therefore still contend on shared session writes. Client-side bounded retries recovered many conflicts at 6/10 students but exhausted at 20/30. They must not be described as thirty independent contention-free transactions, and operators must not increase PostgreSQL pool limits to hide this issue.

Instructor execution was sequential across teams, matching normal control flow, while students moved and refreshed their workspaces. Missing seller/unresolved correction blocked closure; a duplicate execution was rejected in the six-student security run. The first executed market's results remained unreleased until all markets executed. The final instructor execution transitioned automatically to Results; Reflection/Completion retained period 1. This is not a newly introduced manual release gate.

Concurrent same-account competing confirmations and identical simultaneous retries are freshly covered by the existing real-PostgreSQL regression suite. The load harness exercised concurrent **different** accounts, followed by same-account retry/conflict and correction; it did not add a separate thirty-user same-account race matrix. Selection between contradictory confirmations remains **first successfully committed**, not order-independent intent selection or a score for speed.

## G. Database performance

`pg_stat_statements` is available but not installed/preloaded; no shared PostgreSQL restart/configuration change was made. Approximately one-second `pg_stat_activity` samples and `pg_stat_database` deltas were taken, plus an opt-in EF SQL diagnostic smoke. No parameter-sensitive EF logging was enabled. Raw SQL logs remain local; committed summaries contain counts/timings, not query parameter values or quotation bodies.

Observed maximum connections to the test database were **74 including the observer**, during the failed burst sequence; the final uncontended soak peaked at **58**. These include idle pooled connections, not just active SQL commands, and are not Npgsql pool occupancy telemetry. The server-wide limit remained 100, shared with other databases. The final soak recorded no database deadlock; sampled lock waiters peaked at zero. Sampling cannot rule out short locks, and serialization conflicts plainly occurred despite zero sampled lock waits. `pg_stat_database.conflicts` is a recovery-conflict counter, not a serialization-error count. Rollback counts also include intentionally disposed read-only transactions and must not all be interpreted as failed decisions.

EF diagnostic smoke: **1580 command completions**, command latency p50/p95/p99 **1/2/4 ms**, aggregate command time 1919 ms (not wall-clock transaction time). Per-request observed median/p95 command counts:

| Operation | Median / p95 commands |
|---|---:|
| Workspace | 14 / 16 |
| World bootstrap | 8 / 8 |
| Action submission mix (accept/retry/conflict) | 12 / 25 |
| Round readiness | 9 / 9 |
| Instructor decision readiness, one team | 16 / 16 |
| Execute, one team | 28 / 28 |

The one-team readiness measurement does not certify a thirty-student query count. The source loops teams, slots, corrections, designation and readiness checks, so an N+1 pattern is verified architecturally; exact per-team SQL varies with open/confirmed state. World admission/movement/recovery repeatedly reads current user/roles, membership/session and frozen binding, about five authorization reads per movement/recovery before store validation; geometry/state updates themselves do not persist frames. HTTP authentication and periodic cleanup add more reads. The first diagnostic includes startup, expected rejections and the exploratory pacing error, so its costs are indicative SQL observations, not an independent production capacity run. [SQL diagnostic summary](acceptance/4f/sql-diagnostic-summary.json).

Actual transaction duration, pool checkout wait time, per-plan query latency, database CPU attribution and managed allocation profiles were **NOT MEASURED**. HTTP timings include transactions but are not transaction-only timings. A Docker observation during load showed approximately 47% CPU (one-core Docker convention) and 254 MiB container memory; it is a spot sample, not a percentile. No index, migration, isolation-level change or authorization cache was introduced.

## H. Security and authorization

No unauthorized success was observed in the exercised cases: wrong side, cross-team bootstrap, unknown session, actual foreign classroom/session, foreign instructor correction ownership, student instructor endpoint access, stale period, wrong quantity, duplicate execution, private information and unreleased results. The frozen buyer information toggle was off; seller own-side capability remained available. These outcomes were checked server-side, not by hiding frontend controls.

Participant removal is supported only in Draft/Ready in this implementation. The live security test verifies a running removal is rejected, then uses normal classroom admission into a separate Draft session to remove a participant and reject subsequent session/world access. It does not claim that the platform can remove a player during an active period. No roles or memberships were inserted directly to bypass this policy. [Security/restart evidence](acceptance/4f/security-restart-6-complete.json).

A separate isolated configuration used a real three-second JWT lifetime, actual registration/login and the configured 30 s clock skew: fresh `/auth/me` succeeded, world transport closed on expiry, and expired HTTP returned **401** after skew. **The session hub remained Connected.** Unlike the world hub, it does not configure `CloseOnAuthenticationExpiration`; retaining that transport is not proof that expired HTTP can act economically. This distinction requires an explicit deployment/revocation policy review. Live mid-session platform-account/role revocation was not exercised through a supported admin API; the session hub's connection-established claims must not be represented as continuously revalidated Identity state. [Expiry evidence](acceptance/4f/expiry.json).

No password, bearer/refresh token or private human-student data is committed. Synthetic credentials are in memory only; random-account grants were isolated administrative bootstrap, not a second authentication scheme. The raw process/proxy tools never record payload contents. The academic HTTP workflow and idempotent receipt recovery succeeded while world sockets were unavailable. Classroom/session SignalR, world SignalR, PostgreSQL, HTTP and rendering remain separate failure domains.

## I. Academic correctness

Each team is an independent pair, never a classroom-wide market. Known fixtures use one unit, bid >= ask for a match and midpoint price; non-crossing orders must not trade. Quote-derived outputs do not establish personal wealth, independent valuations/costs, welfare or competitive equilibrium. Model determinism is distinct from first-committed confirmation selection.

The correction case deliberately changes the initial bid 80 to 90 against ask 20: independent expected result **55, quantity 1**, rather than the superseded-input midpoint 50. Non-crossing pairs use 50/80 and exchange zero. Later fixtures also test equality 20/20, which matches one unit at 20. The harness computes expectations directly using comparison and arithmetic; it does not compare one backend endpoint to another calculation endpoint. Every authorized student in completed cycles received the correct own-team result and originating period.

The same supplied quotations/configuration produced the same matching/price outcomes across distinct sessions/team GUIDs. Source inspection shows the seed affects synthetic initialization/fallback, while complete v2 quoted inputs determine this single pair. This is evidence for the tested complete-input scenario, not all shocks, policies, multiple-order tie-breaking or every model family. Execution claims/slots prevent repeat execution of historical periods. Existing mathematical invariants and model regressions passed freshly.

The v2 workspace and safe projection filter expose matching, price, exchanged/unmatched order quantities and period status, excluding surplus/welfare/personal inventory. Native model result types/catalogs still contain wider model fields; their existence is not validation of welfare interpretation. No new economic outcome mechanism or pedagogical claim was added here.

## J. Deployment assessment

One API instance; no horizontal-presence claim. HTTPS/WSS, same-origin proxy, resource limits, backups and database readiness require deployment-specific validation. No paid infrastructure will be provisioned.

The existing shared development API remained available; the test API/database were separately identified. Stopping/restarting only the test API demonstrated durable economic recovery but intentionally lost transient positions. Database restart/failure injection was **NOT RUN**, because the PostgreSQL server also hosts existing classroom data. Startup applies migrations automatically; an incompatible Development database can still serve diagnostic endpoints, but database-backed `/health` and `/health/ready` fail. Back up and verify the exact target before deploying pending migrations; do not use Swagger alone as readiness or roll back populated correction history destructively.

Use HTTPS/WSS and the existing same-origin `/api` and `/hubs` reverse proxy; arbitrary cross-origin browser access is not configured. Redact hub query-string tokens in proxy logs, retain bounded timeouts/request limits and monitor CPU, memory, database connections, conflicts and reconnect duty. The world limiter bounds per-connection requests, but authentication/database checks occur before some movement validations; ordinary-player measurements are not an adversarial DoS certification. No horizontal deployment, paid infrastructure or cache that weakens authorization was added.

Measured private memory under 312 MiB does not establish a minimum RAM allocation: budget for runtime, burst/JIT/GC, sockets, logs and OS. A constrained 2-vCPU/1–2-GiB API configuration is a **candidate to test**, not certified by this six-core workstation. PostgreSQL needs its own reserved connection and memory budget. Do not simply raise pools above the server's 100-connection limit. Repeat on intended hosting hardware and real networks before a full class.

Fresh build/restore reports existing cryptography advisories, including PKCS denial-of-service paths ([Microsoft advisory](https://github.com/advisories/GHSA-846f-f764-76mx), [Windows CMS advisory](https://github.com/advisories/GHSA-2fmv-rv2c-59x7)). The API runtime `.deps.json` and output directory did **not** include PKCS or SSH.NET in this tested build; graph/build-tool warnings must be distinguished from reachable runtime code. No application SignedCms/EnvelopedCms/SSH/SCP/SFTP call site was found. Historical SSH.NET warnings were not reproduced in the freshly resolved application project assets; maintainer [security advisories](https://github.com/sshnet/SSH.NET/security/advisories) remain relevant if such a dependency returns. This is reduced observed exposure, not a blanket security clearance. Review and remediate the actual build/deployment graph before production; no unrelated upgrade was attempted.

## K. Optimization findings

No runtime optimization was made. Pacing the harness is a diagnostic workload change, not a server fix or an improvement that can be attributed to backend code. Two measured root causes justify the next narrow patch:

1. **Shared-session write contention:** retain serializable invariants and lifecycle fences; evaluate bounded fresh-context server retry/backoff and/or a properly justified narrower write path. Test admission, role capacity, confirmation/close, correction/execution and readiness races before changing shared-version writes. Do not reuse a dirty EF context or remove the version/transaction check merely to improve benchmark success. Baseline evidence is the 20/30 retry exhaustion, not hypothetical capacity.
2. **Unordered transient delivery:** evaluate a bounded, ordered per-session/epoch delivery path covering hub changes, disconnects and cleanup. Preserve snapshot fences, timeouts, epoch resets, session isolation and failure containment. A broad semaphore around authorization plus network sends could reduce throughput or deadlock; it is not an obviously safe one-line fix. The same actual-consumer test must show reduced recovery churn afterward. No distributed server, new protocol or Node multiplayer runtime is proposed.

Repeated authorization/manifest allocation and N+1 readiness reads are P3 investigation candidates after those reliability failures. No authorization cache/index is justified solely by this local latency. There is **no before/after runtime optimization result** to report.

## L. Classroom readiness

| Level | Classification | Evidence and conditions |
|---|---|---|
| A: 6 students + instructor | **READY WITH CONDITIONS** for a supervised nonproduction **academic** pilot | Two completed concurrent-lobby raw lifecycles, correct economics/recovery, plus separate security/network tests. Preassign/prepare roles, keep deadlines open until all decisions acknowledged, supervise explicit conflict recovery, and provide the direct workspace as the primary path. Multiplayer smoothness is not approved: actual consumer spent about 34% outside connected state. Verify the existing UI handles recoverable 409s; the harness's retries are not evidence that the frontend automatically performs them. If these conditions cannot be met, defer the pilot. |
| B: 20 students + instructor | **NOT READY** for unrestricted classroom use | Concurrent admission failed even with bounded retries; staged admission completed but burst confirmation p95 exceeded target. Pacing is diagnostic, not a fair required classroom procedure. |
| C: 30 students + instructor | **NOT READY** for unrestricted classroom use | Burst confirmation and readiness failed. Paced writes plus 120 s movement completed correctly, but actual consumer recovery churn and write contention remain. No cloud/Wi-Fi certification. |

The conditional small academic pilot does not certify the entire Honeyville multiplayer experience or a larger class. No student is required to move, maintain presence or click earlier to participate economically.

## M. Outstanding blockers

| Severity | Finding / blocker |
|---|---|
| P0 | No observed model/slot/authorization corruption in exercised completed cases. This is scoped evidence, not exhaustive security certification. Preserve those invariants in any fix. |
| P1 | Shared session transactions exhaust retries under realistic admission/academic bursts at 20–30 students. |
| P1 | Presence fan-out revisions arrive out of order, driving heavy production-consumer recovery and movement fencing. |
| P1 operational review | Session-hub token expiry differs from HTTP/world behavior; live platform-account/role revocation policy needs explicit verification. |
| P2 | Twenty-student burst confirmation p95 misses the local target; synthetic delay/jitter movement p95 is 735 ms, also over target despite correct results. |
| Not verified | Intended remote host, sustained full 300 accepted moves/s, actual packet loss/campus Wi-Fi, long idle expiry, multi-hour memory stability, isolated DB failure, detailed allocation/query plans and active Identity revocation. |

Local network emulator: six-student paced lifecycle passed with 100 ms plus 0–25 ms random delay **per TCP chunk per direction**, using bounded pause/resume backpressure. It is not a simple guaranteed 200 ms RTT or packet-loss model. Workspace p95 261.7 ms, confirmation p95 300.8 ms, movement p95 735.0 ms, class reconnect 1388.2 ms. [Delay/jitter result](acceptance/4f/latency-jitter-6.json). Abrupt WebSocket loss and delayed/lost-acknowledgment recovery were exercised separately. No campus Wi-Fi, true packet-loss proxy or physical laptop was tested.

## N. Next development recommendation

Make the smallest controlled **reliability** patch for session-write contention and ordered transient delivery, with race/failure/overflow coverage and unchanged policy-v2 semantics. Re-run the identical unpaced matrix and actual consumer; then validate intended hosting and a supervised small pilot. Do not add economic features, scores, inventories or distributed presence. Avoid presenting paced thirty-user success as classroom readiness.

### Reproduction, artifacts and cleanup

Tooling added:

- `scripts/classroom-load.cjs`: real HTTP/SignalR workloads, independent identities, timing, byte counts, assertions, bounded retries/deadline and shutdown.
- `scripts/run-classroom-load.ps1`, `sample-classroom-load.ps1`: unique test database/API startup and bounded process/database sampling. Only the selected test process may be stopped on the 1.5 GiB emergency memory limit.
- `scripts/classroom-network-proxy.cjs`: local bounded TCP delay/jitter, maximum ten-minute lifetime; no payload logging.
- `scripts/restart-classroom-api.ps1`, `check-classroom-token-expiry.cjs`: isolated restart and temporary three-second JWT fixture, never shared 5070.
- `scripts/load-existing-presence.cjs`: read/transpile existing consumer/bridge headlessly using already installed TypeScript.
- `scripts/summarize-classroom-load.py`: sanitized latency/resource/SQL summaries; incomplete harness invocations remain explicitly incomplete.

No packages installed. Reused frontend SignalR **8.0.29 (MIT)**, `ws` **7.5.13 (MIT)**, existing TypeScript tooling (Apache-2.0), Node built-ins and Python standard library. This is a protocol harness, not a replacement game client/runtime. Source frontend files remain unchanged.

From a backend checkout with a built clean API and the existing local PostgreSQL container:

```powershell
pwsh -NoProfile -File scripts/run-classroom-load.ps1 `
  -ApiDirectory .artifacts/4e-h1-verified/src/SimulationPlatform.Api `
  -Sizes 2,6,10,20,30 -Seconds 20
```

The default runner stops its selected API and monitor in `finally`, retains the new database, and reports the artifact directory. `-KeepApi` is explicit for staged follow-ups; do not use it without stopping the process afterward. `-SqlDiagnostics` enables masked EF command diagnostics; keep those raw logs outside commits. To reproduce a paced diagnostic against a retained test API, pass the exact `simulation_4f_*` name from its environment record:

```powershell
node scripts/classroom-load.cjs --allow-test-data --database=<isolated-database> `
  --students=30 --seconds=120 --admission-concurrency=1 `
  --confirmation-concurrency=2 --readiness-concurrency=2 `
  --signalr-module=../ModelSimulator-frontend/Model-Simulator-frontend/node_modules/@microsoft/signalr `
  --output=.artifacts/4f/soak.json
```

Existing-consumer mode uses `--frontend-recovery --frontend-root=../ModelSimulator-frontend/Model-Simulator-frontend`; it measures presence only and does **not** complete an economic cycle. `--security-probes` exercises separate owned/foreign resources; `--restart-spec=<environment.json>` restarts only the recorded isolated API. The expiry fixture requires the dedicated API lifetime override and is never a normal load configuration. Never point these scripts at production or rename a shared database to bypass the guard.

Fresh clean-checkout Release build passed, zero errors (43 restore/build advisory/analyzer warnings). **141 unit, 6 architecture and 149 PostgreSQL integration tests passed: 296 total**, integration duration approximately 2m34s. Source baseline was clean `a28200f` in `.artifacts/4f-validation`; runtime C# is identical to `97cf58f`. Live results above are fresh, not the historical 4E counts. JavaScript/Python/PowerShell syntax checks accompany the artifacts. No runtime patch means no altered mathematical regression expectation.

Exploratory tooling errors are preserved separately: an initially over-tight movement scheduler hit the expected throttle; an initial long-soak backend cycle reached its assertions but percentile postprocessing overflowed JavaScript argument limits; one restart helper inherited pipes and timed out despite API readiness; a stale keepalive needed an explicit bounded idempotent retry; an invalid-input probe was initially placed after confirmation. These are not classified as backend capacity passes or disguised economic failures. A previous soak also overlapped an exploratory six-user probe for a few seconds; **only `soak-uncontended-30.json` is the final uncontended soak**. The final helper, source consumer and resource fingerprints make later runs distinguishable.

All generators/proxies/samplers were bounded; the dedicated API is stopped after final verification. Synthetic databases and immutable evidence are retained. Failed scenarios may remain partially progressed in the **isolated** database; do not delete or fabricate completed decisions to make cleanup look successful. Client/hub stop/dispose was always attempted; API stop clears residual in-memory presence. Review recorded test process IDs before any later cleanup (IDs can be reused). Physical database removal or restore is not performed by this batch. The shared `simulation_platform` data and original unrelated lobby edits remain untouched.
