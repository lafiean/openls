"""Summarize an externally captured, same-machine, raw-QPC per-present CSV.

Uses Python's standard library. Never infers displayed/synthetic frames or adoption.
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


def window(ticks, start, end, frequency):
    # Include gaps crossing either window boundary; distinguish complete and censored gaps.
    left, right = bisect.bisect_left(ticks, start), bisect.bisect_right(ticks, end)
    inside = ticks[left:right]
    complete = [(b - a) * 1000 / frequency for a, b in zip(inside, inside[1:])]
    crossing = [(b - a) * 1000 / frequency for a, b in zip(ticks, ticks[1:])
                if a < end and b > start]
    clipped = [start] + inside + [end]
    lower_bound = max((b - a) * 1000 / frequency for a, b in zip(clipped, clipped[1:]))
    return {
        "present_count": len(inside),
        "present_rate_estimate": ((len(inside) - 1) * frequency / (inside[-1] - inside[0])
                                  if len(inside) >= 2 and inside[-1] > inside[0] else None),
        "gap_median_ms": percentile(complete, .5),
        "gap_p95_ms": percentile(complete, .95),
        "gap_max_ms": max(complete, default=None),
        "boundary_inclusive_gap_max_ms": max(crossing, default=None),
        "window_gap_lower_bound_ms": lower_bound,
        "left_censored": bisect.bisect_right(ticks, start) == 0,
        "right_censored": bisect.bisect_left(ticks, end) == len(ticks),
        "coverage": "no_events" if not inside else "events_observed",
    }


def analyze(journal, rows, output_chain, source_chain, trace_health):
    sessions = [r["data"] for r in journal if r["kind"] == "session"]
    if len(sessions) != 1:
        raise ValueError("Exactly one session record is required.")
    session = sessions[0]
    frequency = session["frequency"]
    if not isinstance(frequency, int) or frequency <= 0:
        raise ValueError("Invalid QPC frequency.")
    selected = {"output": (session["outputPid"], output_chain), "source": (session["sourcePid"], source_chain)}
    events = {}
    for label, (pid, chain) in selected.items():
        ticks = [qpc for qpc, row_pid, row_chain in rows if row_pid == pid and row_chain == chain]
        if ticks != sorted(ticks) or len(ticks) != len(set(ticks)):
            raise ValueError(f"{label} timestamps must be ordered and unique within the selected swap chain.")
        events[label] = ticks
    phases = [(r["data"]["name"], r["qpc"]) for r in journal if r["kind"] == "phase"]
    ends = [r["qpc"] for r in journal if r["kind"] == "observation_end"]
    terminal = ends[-1] if ends else max(r["qpc"] for r in journal if "qpc" in r)
    summaries = []
    for index, (name, start) in enumerate(phases):
        end = phases[index + 1][1] if index + 1 < len(phases) else terminal
        if end == start and not ends:
            continue  # A partial journal can end exactly at the next phase marker.
        if end <= start:
            raise ValueError("Invalid phase time ordering.")
        samples = {label: window(ticks, start, end, frequency) for label, ticks in events.items()}
        source_rate = samples["source"]["present_rate_estimate"]
        output_rate = samples["output"]["present_rate_estimate"]
        summaries.append({"phase": name, "start_qpc": start, "end_qpc": end, **samples,
                          "output_source_ratio": output_rate / source_rate if source_rate and output_rate else None})
    # Sanity check alignment; absence/empty data remains unknown, never zero FPS.
    if phases and not any(start <= qpc <= terminal for qpc in events["output"] for _, start in phases[:1]):
        raise ValueError("No output events overlap observation: check PID, swap chain, timestamp units, and QPC origin.")
    lost = sum(r.get("droppedRecords", 0) for r in journal if r["kind"] == "journal_end")
    return {
        "schema": 1, "engine_sha256": session["engineSha256"], "trial": session["Trial"],
        "trace_health": trace_health, "journal_dropped_records": lost,
        "journal_complete": bool(journal and journal[-1]["kind"] == "journal_end"),
        "truncated_tail": any(r["kind"] == "journal_truncated_tail" for r in journal),
        "observation_completed": bool(ends),
        "measurement": "external per-present events; submission/display semantics depend on observer",
        "settings_adoption": "unclassified; requires rate AND content review",
        "internal_capture_continuity": "unknown",
        "phases": summaries,
        "calls": [r["data"] for r in journal if r["kind"] == "call_end"],
        "callbacks": [r for r in journal if r["kind"] == "callback"],
        "failures": [r for r in journal if r["kind"] in ("failure", "cleanup_failure", "cancelled")],
        "limitations": ["No input latency measurement", "No resource lifecycle readback",
                        "Trace loss/unknown health or dropped journal records invalidate continuity claims",
                        "Review watchdog sidecar for crash/timeout and verify observer coverage independently"],
    }


def read_rows(path, qpc_column, pid_column, chain_column):
    with path.open(newline="", encoding="utf-8-sig") as stream:
        reader = csv.DictReader(stream)
        if not {qpc_column, pid_column, chain_column}.issubset(reader.fieldnames or []):
            raise ValueError("CSV needs the selected QPC, PID, and swap-chain headers.")
        rows = []
        for row in reader:
            # int() intentionally rejects seconds, floats, missing timestamps and unavailable values.
            tick, pid = int(row[qpc_column]), int(row[pid_column])
            if tick <= 0 or pid <= 0 or not row[chain_column]:
                raise ValueError("CSV contains invalid QPC/PID/swap-chain values.")
            rows.append((tick, pid, row[chain_column]))
        return rows


def read_journal(path):
    data = path.read_text(encoding="utf-8")
    lines = data.splitlines()
    records = []
    for index, line in enumerate(lines):
        if not line.strip():
            continue
        try:
            records.append(json.loads(line))
        except json.JSONDecodeError:
            if index != len(lines) - 1 or data.endswith("\n"):
                raise  # Corruption within a journal must never be silently ignored.
            records.append({"kind": "journal_truncated_tail"})
    return records


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("journal", type=Path)
    parser.add_argument("presents", type=Path)
    parser.add_argument("--output-chain", required=True)
    parser.add_argument("--source-chain", required=True)
    parser.add_argument("--qpc-column", default="qpc")
    parser.add_argument("--pid-column", default="pid")
    parser.add_argument("--chain-column", default="swapchain")
    parser.add_argument("--trace-health", choices=["clean", "lost", "unknown"], default="unknown")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    journal = read_journal(args.journal)
    report = analyze(journal, read_rows(args.presents, args.qpc_column, args.pid_column, args.chain_column),
                     args.output_chain, args.source_chain, args.trace_health)
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2, allow_nan=False)
        stream.write("\n")


if __name__ == "__main__":
    main()
