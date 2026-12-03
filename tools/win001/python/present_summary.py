"""Summarize the workload's own raw-QPC Present log per timeline segment.

This proves what the workload submitted, not what a display or frame generator
presented. It uses only the Python standard library and never infers adoption.
"""
import argparse
import bisect
import csv
import json
import math
from pathlib import Path


def percentile(values, fraction):
    if not values:
        return None
    ordered = sorted(values)
    return ordered[max(0, math.ceil(len(ordered) * fraction) - 1)]


def read_journal(path):
    records = []
    data = path.read_text(encoding="utf-8")
    lines = data.splitlines()
    for index, line in enumerate(lines):
        if not line.strip():
            continue
        try:
            records.append(json.loads(line))
        except json.JSONDecodeError:
            if index != len(lines) - 1 or data.endswith("\n"):
                raise
            records.append({"kind": "journal_truncated_tail"})
    return records


def read_presents(path, chain=None, pid=None):
    with path.open(newline="", encoding="utf-8-sig") as stream:
        reader = csv.DictReader(stream)
        required = {"qpc", "pid", "swapchain"}
        if not required.issubset(reader.fieldnames or []):
            raise ValueError("presents CSV needs qpc,pid,swapchain headers")
        rows = []
        for row in reader:
            tick, row_pid = int(row["qpc"]), int(row["pid"])
            if tick <= 0 or row_pid <= 0 or not row["swapchain"]:
                raise ValueError("invalid present row")
            if chain is not None and row["swapchain"] != chain:
                continue
            if pid is not None and row_pid != pid:
                continue
            rows.append((tick, row_pid, row["swapchain"]))
    ticks = [row[0] for row in rows]
    if ticks != sorted(ticks):
        raise ValueError("present timestamps must be ordered")
    return rows


def summarize(rows, records, chain, pid):
    sessions = [r["data"] for r in records if r.get("kind") == "session"]
    if len(sessions) != 1:
        raise ValueError("exactly one workload session record is required")
    session = sessions[0]
    frequency = session["qpcFrequency"]
    if not isinstance(frequency, int) or frequency <= 0:
        raise ValueError("invalid QPC frequency")
    workload_pid = session["pid"]
    if pid is not None and pid != workload_pid:
        raise ValueError("selected PID is not the workload renderer")

    ticks = [row[0] for row in rows]
    segments = []
    for record in records:
        if record.get("kind") == "segment_start":
            data = record["data"]
            segments.append({
                "name": data["name"], "expected_fps": data["fps"],
                "planned_seconds": data["seconds"], "start_qpc": data["qpc"],
            })
    if not segments:
        raise ValueError("workload journal has no segments")
    ends = [r["data"]["qpc"] for r in records if r.get("kind") == "session_end"]
    first_qpc = segments[0]["start_qpc"]
    last_qpc = ends[-1] if ends else (ticks[-1] if ticks else first_qpc)

    output = []
    for index, segment in enumerate(segments):
        start = segment["start_qpc"]
        end = segments[index + 1]["start_qpc"] if index + 1 < len(segments) else max(last_qpc, start + 1)
        left = bisect.bisect_left(ticks, start)
        # Segment windows are half-open so a present exactly at the next marker
        # belongs to the new segment, not the old one.
        right = bisect.bisect_left(ticks, end) if index + 1 < len(segments) else bisect.bisect_right(ticks, end)
        inside = ticks[left:right]
        gaps = [(b - a) * 1000.0 / frequency for a, b in zip(inside, inside[1:])]
        observed = ((len(inside) - 1) * frequency / (inside[-1] - inside[0])
                    if len(inside) >= 2 and inside[-1] > inside[0] else None)
        expected = segment["expected_fps"]
        output.append({
            "name": segment["name"],
            "start_qpc": start,
            "end_qpc": end,
            "planned_seconds": segment["planned_seconds"],
            "active_seconds": (end - start) / frequency,
            "expected_fps": expected,
            "present_count": len(inside),
            "observed_fps": observed,
            "observed_expected_ratio": (observed / expected) if observed is not None and expected > 0 else None,
            "gap_median_ms": percentile(gaps, 0.5),
            "gap_p95_ms": percentile(gaps, 0.95),
            "gap_max_ms": max(gaps) if gaps else None,
            "coverage": "no_events" if not inside else "events_observed",
        })

    duration = (last_qpc - first_qpc) / frequency if last_qpc > first_qpc else 0
    return {
        "schema": 1,
        "measurement": "workload-submitted Present start QPC; not displayed/synthetic frame evidence",
        "pid": workload_pid,
        "hwnd": session.get("hwnd"),
        "qpc_frequency": frequency,
        "swapchain": chain,
        "total_presents": len(ticks),
        "first_qpc": ticks[0] if ticks else None,
        "last_qpc": ticks[-1] if ticks else None,
        "duration_seconds": duration,
        "overall_fps": ((len(ticks) - 1) * frequency / (ticks[-1] - ticks[0])
                        if len(ticks) >= 2 and ticks[-1] > ticks[0] else None),
        "segments": output,
        "limitations": [
            "Submission pacing only; DWM/display composition can coalesce presents",
            "A paused segment intentionally has no presents",
            "This file does not classify frame generation or settings adoption",
        ],
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("presents", type=Path)
    parser.add_argument("journal", type=Path)
    parser.add_argument("--chain", default=None)
    parser.add_argument("--pid", type=int, default=None)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    rows, records = read_presents(args.presents, args.chain, args.pid), read_journal(args.journal)
    report = summarize(rows, records, args.chain, args.pid)
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2, allow_nan=False)
        stream.write("\n")


if __name__ == "__main__":
    main()
