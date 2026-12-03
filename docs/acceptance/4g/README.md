# Reproducing Batch 4G-A

This is real authenticated HTTP/SignalR acceptance against isolated PostgreSQL, not fixture-backed browser testing. No credentials, bearer tokens or raw SQL/application logs are committed.

## Versions and evidence

- `before/`: original runtime `97cf58f` (relevant sources identical to `a28200f`), reproduced failed bursts and successful paced controls.
- `intermediate/`: `c694e15`, ordered delivery with remaining pacing-jitter recoveries. Its thirty-player duty90.46% did not meet the95% target.
- `after/`: `76b8ffa`, full combined120s and production-consumer120s measurements, paced controls, security/restart and local proxy.
- `final/`: `a47e22cfa24a63f9100e5a77325da42c15c585d9`, adds the admission-review concurrency-token correction. Fresh6/20/30 matrix, thirty-player20s production consumer, six-player security/restart. No second120s soak is claimed on this binary.
- `validation.json`: initial failed regression and final passing build/suites. Original private logs/TRX remain under `.artifacts/4g-validation`; no failing result is replaced by an undocumented retry.
- `changed-files.txt`: exact remediation inventory, excluding unrelated pre-existing lobby/doc/test edits and separately preserved4F files.

Environment records identify API source commit, assembly SHA256, database and configuration. Historical `apiPid` values are evidence, not authority to kill a current process: Windows can reuse PIDs. The `simulation_4f_*` name is the existing harness safety prefix. Never rename a shared database to bypass that restriction.

## Prerequisites

Windows/PowerShell7, .NET10 SDK, Python3, Node, running local PostgreSQL container `modelsimulator-backend-postgres-1`, local disposable database creation permission, reviewed Development configuration, and the existing frontend dependency installation. No paid service or new runtime package is needed. The measured workstation, pool limits and single-instance constraint are described in the main report. Keep credentials in existing private local configuration; never paste them into commands or evidence.

Run from the backend repository root. Use a **clean checkout of the recorded runtime**; root may contain unrelated lobby changes. A new optional validation worktree can be created locally:

```powershell
git -c core.longpaths=true worktree add --detach .artifacts/4g-rerun a47e22cfa24a63f9100e5a77325da42c15c585d9
dotnet build .artifacts/4g-rerun/SimulationPlatform.slnx -c Release
pwsh -NoProfile -File scripts/run-classroom-load.ps1 `
  -ApiDirectory .artifacts/4g-rerun/src/SimulationPlatform.Api `
  -Sizes 6,20,30 -Seconds 10 -TransactionDiagnostics
```

The runner refuses occupied5072, creates a unique database, applies existing migrations through normal startup, checks `/health/ready`, samples resources and stops its API in `finally`. It retains the database. Instructor test role provisioning is the established disposable-environment bootstrap; all login, student admission, membership, assignment and economic requests then use actual authorization. One JWT per independently registered account is held only in memory.

## Follow-up workloads

Use `-KeepApi` **only** for follow-ups, and replace `<isolated-database>` and `<run-directory>` with the exact printed environment record. It deliberately leaves a process requiring explicit shutdown. Ports5072/5073 are test-only; never target shared5070.

```powershell
node scripts/classroom-load.cjs --allow-test-data --database=<isolated-database> `
  --students=6,20,30 --seconds=120 --max-attempts=1 --burst --interleaved-readiness `
  --signalr-module=../ModelSimulator-frontend/Model-Simulator-frontend/node_modules/@microsoft/signalr `
  --output=<run-directory>/combined.json

node scripts/classroom-load.cjs --allow-test-data --database=<isolated-database> `
  --students=2,6,20,30 --seconds=20 --max-attempts=1 --admission-concurrency=1 `
  --frontend-recovery --frontend-root=../ModelSimulator-frontend/Model-Simulator-frontend `
  --signalr-module=../ModelSimulator-frontend/Model-Simulator-frontend/node_modules/@microsoft/signalr `
  --output=<run-directory>/consumer.json
```

For the consumer soak use `--students=30 --seconds=120`. For baseline-equivalent paced controls use admission concurrency1, confirmation/readiness concurrency2, seconds10. `--max-attempts=1` disables client contention retries; default5 preserves the original baseline harness behavior. Retry counts/distributions are explicit. Expected domain/security conflicts are not infrastructure failures.

For security/restart, run a separate six-student case with `--security-probes --restart-spec=<run-directory>/environment.json`; only the recorded isolated API is restarted and the metadata PID is updated. HTTP economic receipt recovery is checked independently from world/session connectivity. For local jitter, start `node scripts/classroom-network-proxy.cjs 100 240` and use `--url=http://localhost:5073`; stop only that proxy after the run. It self-expires after240s and is not a true packet-loss model.

During follow-ups, run `scripts/sample-classroom-load.ps1` with the exact recorded API PID/database, output path and a new stop-file path. Its maximum lifetime is15min, one-second sampling and emergency private-memory limit1.5GiB. Signal it by writing the stop file. It never resets a database. Final reports use:

```powershell
python scripts/summarize-classroom-load.py <run-directory> --output=<run-directory>/summary.json
python scripts/summarize-classroom-contention.py <run-directory> --output=<run-directory>/contention-summary.json
```

The contention parser exports counts/timings only. SQLSTATE counts are log occurrences, not unique retries. Transaction timing pairs request-scoped EF begin/commit/dispose events; it excludes advisory-lease wait before BEGIN. Resource percentiles are sampled, normalized to recorded logical CPU count. Do not mix another generator or regression suite into a timed run.

## Regression and cleanup

From the clean runtime checkout, after stopping timed workloads:

```powershell
dotnet test tests/Tests.Unit/Tests.Unit.csproj -c Release
dotnet test tests/Tests.Architecture/Tests.Architecture.csproj -c Release
dotnet test tests/Tests.Integration/Tests.Integration.csproj -c Release
```

Integration fixtures create and dispose their own unique databases; acceptance databases and prior scenarios/audits are retained. Stop test clients/monitors/proxy, verify the5072 listener PID matches the environment record **and** the recorded dotnet command/working directory before stopping that API. Do not terminate shared5070 or a reused PID. No DROP/reset/deletion of existing acceptance data is part of these instructions. Failed test sessions may remain partially progressed; preserve them instead of fabricating completed decisions.

Production deployment, true packet loss, intended-host capacity, campus Wi-Fi and multi-hour memory are not verified here. Preserve the single-instance presence constraint, backups, HTTPS/WSS, appropriate CORS and current snapshot/idempotency recovery. Read the report's remaining latency and authentication-expiry constraints before a teaching pilot.
