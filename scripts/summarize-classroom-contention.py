"""Extract counts/timings only; never copy SQL, HTTP bodies, identities or tokens."""
import argparse
from collections import Counter, defaultdict
from datetime import datetime
import json
from pathlib import Path
import re


def distribution(values):
    values = sorted(values)
    import math
    return {"count": len(values), **{name: values[min(len(values)-1, math.ceil(len(values)*p)-1)] if values else None
            for name, p in (("p50", .5), ("p95", .95), ("p99", .99), ("max", 1))}}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    result = {"logs": []}
    for path in sorted(args.directory.glob("*api*.jsonl")):
        starts = {}
        durations = defaultdict(list)
        counts = Counter()
        queues = []
        for line in path.open(encoding="utf-8-sig"):
            try:
                entry = json.loads(line)
            except json.JSONDecodeError:
                continue
            message = entry.get("Message", "")
            diagnostic = message + "\n" + entry.get("Exception", "")
            # Counts are log occurrences, not distinct requests or database retries.
            for needle in ("40001", "concurrent update", "read/write dependencies", "deadlock detected"):
                if needle in diagnostic:
                    counts[needle] += 1
            if entry.get("Category") == "WorldPresenceCleanup" and "Streams" in entry.get("State", {}):
                state = entry["State"]
                queues.append({k: state[k] for k in ("Streams", "Pending", "Dropped", "Dispatched", "Failures")})
            request = next((s for s in entry.get("Scopes", []) if isinstance(s, dict) and "RequestId" in s), None)
            if not request or not entry.get("Timestamp"):
                continue
            stamp = datetime.fromisoformat(entry["Timestamp"])
            key = request["RequestId"]
            if entry.get("EventId") == 20200:
                starts[key] = (stamp, entry.get("State", {}).get("isolationLevel", "unknown"), request.get("RequestPath", ""))
            elif entry.get("EventId") in (20202, 20204) and key in starts:
                start, isolation, route = starts.pop(key)
                route = re.sub(r"[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}", "{id}", route)
                durations[(isolation, route)].append((stamp-start).total_seconds()*1000)
        result["logs"].append({"file": path.name, "errorLogOccurrences": dict(counts),
            "transactionDurationMs": [{"isolation": isolation, "route": route, **distribution(values)}
                                      for (isolation, route), values in sorted(durations.items())],
            "queueSamples": len(queues), "queueIdleSamples": sum(q["Streams"] == 0 and q["Pending"] == 0 for q in queues),
            "queuePeak": {k: max((q[k] for q in queues), default=None) for k in ("Streams", "Pending")},
            "queueFinal": queues[-1] if queues else None})
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2)+"\n", encoding="utf-8")


if __name__ == "__main__":
    main()
