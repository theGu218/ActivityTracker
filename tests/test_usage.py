import unittest
from datetime import datetime, timedelta
from pathlib import Path
from tempfile import TemporaryDirectory

from tracker.store import Store
from tracker.ledger import Ledger, Sample


class UsageTests(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.path = Path(tmp.name) / "test.db"
        self.db = Store(self.path)
        self.addCleanup(self.db.close)
        self.ledger = Ledger(self.db)
        self.start = datetime(2026, 12, 19, 14)

    def report(self):
        return self.db.report("2026-12-19", "2026-12-19")

    def test_input_just_before_threshold_preserves_focus(self):
        self.ledger.record(self.start, 2000, Sample("code.exe", 179000), 180000,
                           end_idle_ms=1500)
        self.ledger.record(self.start + timedelta(seconds=2), 2000,
                           Sample("code.exe", 1500), 180000)
        r = self.report()
        self.assertEqual((r["focus"], r["uses"], r["idle"]), (4000, 1, 0))

    def test_afk_recovery_splits_whitelist_and_focus_at_input(self):
        self.ledger.record(self.start, 2000, Sample("mumu", 179000, running={"mumu"}),
                           180000, end_idle_ms=500)
        r = self.report()
        self.assertEqual((r["focus"], r["standby"], r["uses"]), (1500, 500, 2))
        self.assertEqual([x["duration"] for x in r["timeline"]], [500, 1000])

    def test_four_hours(self):
        # 四段已判定的稳定区间。最后一段开始前已达到闲置阈值。
        for i, app in enumerate(["code.exe", "code.exe", "msedge.exe", "msedge.exe"]):
            self.ledger.record(self.start + timedelta(hours=i), 3600000,
                               Sample(app, idle_ms=180000 if i == 3 else 0,
                                      audio={"cloudmusic.exe"},
                                      running={"mumu"} if i else set()), afk_ms=180000 if i == 3 else 7200000)
        r = self.report()
        self.assertEqual((r["awake"], r["focus"], r["idle"]), (14400000, 10800000, 3600000))
        self.assertEqual((r["audio"], r["standby"]), (14400000, 10800000))
        self.assertEqual(r["uses"], 2)
        self.assertEqual(len(r["timeline"]), 2)
        self.db.flush()
        self.assertEqual(self.report(), r)
        second = Store(self.path)
        self.addCleanup(second.close)
        self.assertEqual(second.report("2026-12-19", "2026-12-19"), r)

    def test_afk_lock_audio_and_grouping(self):
        from tracker.rules import identify, eligible
        a = identify("MuMuNxMain.exe", {})
        b = identify("MuMuPlayer.exe", {})
        self.assertEqual(a, b)
        self.assertFalse(eligible("MuMuUpdater.exe", {}))
        self.assertFalse(eligible("steamwebhelper.exe", {}))
        self.ledger.record(self.start, 2000, Sample(a, 179000, running={a,b}), 180000)
        self.ledger.record(self.start + timedelta(seconds=2), 2000,
                           Sample(a, 250000, {a}, {a}), 180000)
        self.ledger.record(self.start + timedelta(seconds=4), 2000,
                           Sample(a, 250000, {a}, {a}, True), 180000)
        r = self.report()
        self.assertEqual((r["focus"], r["standby"], r["audio"], r["uses"]), (3000,1000,2000,2))

    def test_midnight_and_flush_do_not_create_new_uses(self):
        at = datetime(2026,12,19,23,59,58)
        for i in range(5):
            self.ledger.record(at + timedelta(seconds=i),1000,Sample("code.exe"),180000)
            self.db.flush()
        self.assertEqual(self.report()["focus"],2000)
        r = self.db.report("2026-12-19","2026-12-20")
        self.assertEqual((r["uses"], len(r["timeline"]), r["focus"]), (1,2,5000))

    def test_gap_between_samples_does_not_join_segments(self):
        self.ledger.record(self.start, 2000, Sample("code.exe"), 180000)
        self.db.flush()
        resumed = self.start + timedelta(minutes=15)
        self.ledger.record(resumed, 2000, Sample("code.exe"), 180000)
        r = self.report()
        self.assertEqual((r["uses"], len(r["timeline"]), r["awake"]), (2, 2, 4000))
        self.assertEqual(r["timeline"][0]["start"], int(resumed.timestamp()*1000))
