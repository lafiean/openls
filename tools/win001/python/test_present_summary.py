import csv
import json
import tempfile
import unittest
from pathlib import Path

import present_summary


class PresentSummaryTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)

    def tearDown(self):
        self.temp.cleanup()

    def write(self, ticks, segments, frequency=10_000_000, pid=123, chain="0xworkload",
              session_end=None, extra_rows=()):
        presents = self.root / "presents.csv"
        with presents.open("w", newline="", encoding="utf-8") as stream:
            writer = csv.writer(stream)
            writer.writerow(["qpc", "pid", "swapchain"])
            for tick in ticks:
                writer.writerow([tick, pid, chain])
            for row in extra_rows:
                writer.writerow(row)
        journal = self.root / "workload.jsonl"
        records = [{"kind": "session", "qpc": 0, "data": {
            "pid": pid, "hwnd": 99, "qpcFrequency": frequency}}]
        for name, fps, seconds, qpc in segments:
            records.append({"kind": "segment_start", "qpc": qpc, "data": {
                "name": name, "fps": fps, "seconds": seconds, "qpc": qpc}})
        if session_end is not None:
            records.append({"kind": "session_end", "qpc": session_end,
                            "data": {"qpc": session_end}})
        journal.write_text("\n".join(json.dumps(r) for r in records) + "\n", encoding="utf-8")
        return presents, journal

    def test_constant_rate(self):
        ticks = [1_000_000 + i * 1_000_000 for i in range(11)]
        presents, journal = self.write(ticks, [("baseline", 10, 1, ticks[0])])
        report = present_summary.summarize(
            present_summary.read_presents(presents), present_summary.read_journal(journal),
            "0xworkload", None)
        segment = report["segments"][0]
        self.assertEqual(segment["present_count"], 11)
        self.assertAlmostEqual(segment["observed_fps"], 10.0)
        self.assertAlmostEqual(segment["observed_expected_ratio"], 1.0)
        self.assertAlmostEqual(segment["gap_median_ms"], 100.0)
        self.assertEqual(report["total_presents"], 11)

    def test_segments_split_at_actual_markers(self):
        ticks = ([1_000_000 + i * 1_000_000 for i in range(11)] +
                 [30_000_000 + i * 5_000_000 for i in range(5)])
        presents, journal = self.write(
            ticks, [("fast", 10, 1, ticks[0]), ("slow", 2, 1, 30_000_000)])
        report = present_summary.summarize(
            present_summary.read_presents(presents), present_summary.read_journal(journal),
            "0xworkload", None)
        self.assertAlmostEqual(report["segments"][0]["observed_fps"], 10.0)
        self.assertAlmostEqual(report["segments"][1]["observed_fps"], 2.0)

    def test_pause_has_no_presents(self):
        ticks = [1_000_000 + i * 1_000_000 for i in range(5)]
        presents, journal = self.write(
            ticks, [("before", 10, 1, ticks[0]), ("pause", 0, 1, 20_000_000),
                    ("after", 10, 1, 30_000_000)], session_end=40_000_000)
        report = present_summary.summarize(
            present_summary.read_presents(presents), present_summary.read_journal(journal),
            "0xworkload", None)
        self.assertEqual(report["segments"][1]["present_count"], 0)
        self.assertIsNone(report["segments"][1]["observed_fps"])
        self.assertIsNone(report["segments"][1]["observed_expected_ratio"])
        self.assertEqual(report["segments"][1]["coverage"], "no_events")

    def test_chain_filter_and_other_pid(self):
        ticks = [1_000_000 + i * 1_000_000 for i in range(4)]
        presents, journal = self.write(ticks, [("only", 10, 1, ticks[0])],
                                       extra_rows=[(9_000_000, 123, "0xother")])
        report = present_summary.summarize(
            present_summary.read_presents(presents, chain="0xworkload"),
            present_summary.read_journal(journal), "0xworkload", None)
        self.assertEqual(report["total_presents"], 4)
        self.assertEqual(present_summary.read_presents(presents, pid=999), [])

    def test_rejects_unsorted_and_bad_headers(self):
        presents, _ = self.write([10, 5], [("x", 10, 1, 1)])
        with self.assertRaises(ValueError):
            present_summary.read_presents(presents)
        bad = self.root / "bad.csv"
        bad.write_text("qpc,pid\n1,2\n", encoding="utf-8")
        with self.assertRaises(ValueError):
            present_summary.read_presents(bad)

    def test_rejects_wrong_pid_selection(self):
        ticks = [1_000_000 + i * 1_000_000 for i in range(3)]
        presents, journal = self.write(ticks, [("x", 10, 1, ticks[0])])
        with self.assertRaises(ValueError):
            present_summary.summarize(present_summary.read_presents(presents, pid=999),
                                      present_summary.read_journal(journal), "0xworkload", 999)


if __name__ == "__main__":
    unittest.main()
