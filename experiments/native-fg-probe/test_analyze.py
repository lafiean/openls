import unittest
import tempfile
from pathlib import Path

from analyze import analyze, read_journal, window


class GapChecks(unittest.TestCase):
    def test_cross_boundary_gap_is_kept_without_polluting_baseline_distribution(self):
        sample = window([90, 100, 110, 160, 170], 100, 120, 1000)
        self.assertEqual(sample["gap_max_ms"], 10)
        self.assertEqual(sample["boundary_inclusive_gap_max_ms"], 50)
        self.assertEqual(sample["window_gap_lower_bound_ms"], 10)

    def test_no_present_is_unknown_rate_and_censored_gap(self):
        sample = window([], 100, 200, 1000)
        self.assertIsNone(sample["present_rate_estimate"])
        self.assertIsNone(sample["gap_max_ms"])
        self.assertEqual(sample["window_gap_lower_bound_ms"], 100)
        self.assertTrue(sample["left_censored"] and sample["right_censored"])

    def test_pause_straddling_whole_window_is_measured(self):
        sample = window([50, 250], 100, 200, 1000)
        self.assertEqual(sample["boundary_inclusive_gap_max_ms"], 200)
        self.assertEqual(sample["window_gap_lower_bound_ms"], 100)

    def test_events_on_window_edges_are_not_censored(self):
        sample = window([100, 110], 100, 110, 1000)
        self.assertFalse(sample["left_censored"] or sample["right_censored"])

    def journal(self):
        return [
            {"kind": "session", "qpc": 1, "data": {"frequency": 1000, "outputPid": 1,
                "sourcePid": 2, "engineSha256": "fixture", "Trial": "target"}},
            {"kind": "phase", "qpc": 100, "data": {"name": "baseline"}},
            {"kind": "phase", "qpc": 200, "data": {"name": "change-1"}},
            {"kind": "observation_end", "qpc": 300},
            {"kind": "journal_end", "droppedRecords": 0},
        ]

    def test_wrong_swapchain_and_pid_are_excluded_and_health_stays_explicit(self):
        rows = [(qpc, 1, "out") for qpc in [90, 110, 130, 210, 290, 310]]
        rows += [(qpc, 1, "unrelated") for qpc in range(100, 300)]
        rows += [(qpc, 99, "out") for qpc in range(100, 300)]
        report = analyze(self.journal(), rows, "out", "src", "lost")
        self.assertEqual(report["phases"][0]["output"]["present_count"], 2)
        self.assertIsNone(report["phases"][0]["output_source_ratio"])
        self.assertEqual(report["trace_health"], "lost")
        self.assertEqual(report["internal_capture_continuity"], "unknown")
        self.assertTrue(report["settings_adoption"].startswith("unclassified"))

    def test_wrong_time_origin_fails(self):
        with self.assertRaises(ValueError):
            analyze(self.journal(), [(10000, 1, "out")], "out", "src", "unknown")

    def test_duplicate_timestamps_fail(self):
        with self.assertRaises(ValueError):
            analyze(self.journal(), [(110, 1, "out"), (110, 1, "out")], "out", "src", "clean")

    def test_partial_journal_is_not_completed(self):
        report = analyze(self.journal()[:3], [(110, 1, "out"), (190, 1, "out")], "out", "src", "unknown")
        self.assertFalse(report["observation_completed"])
        self.assertFalse(report["journal_complete"])

    def test_truncated_crash_tail_is_explicit_and_prior_corruption_fails(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "crash.jsonl"
            path.write_text('{"kind":"session"}\n{"kind":', encoding="utf-8")
            records = read_journal(path)
            self.assertEqual(records[-1]["kind"], "journal_truncated_tail")
            self.assertEqual(records[0]["kind"], "session")
            path.write_text('{"kind":\n{"kind":"session"}\n', encoding="utf-8")
            with self.assertRaises(ValueError):
                read_journal(path)


if __name__ == "__main__":
    unittest.main()
