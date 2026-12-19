"""只中断测试自己创建的临时子进程，不触碰用户的真实数据库。"""
from pathlib import Path
import sqlite3
import subprocess
import sys
import tempfile
import unittest

from tracker.store import Store


class RecoveryTests(unittest.TestCase):
    def test_reopen_after_abrupt_exit_keeps_last_committed_batch(self):
        with tempfile.TemporaryDirectory() as folder:
            db_path = Path(folder)/"recovery.db"
            result = subprocess.run([sys.executable, "-c", """
import os, sys
from datetime import datetime
from tracker.ledger import Ledger, Sample
from tracker.store import Store
store = Store(sys.argv[1])
ledger = Ledger(store)
ledger.record(datetime(2026,1,2,8), 30000, Sample("app.exe"), 180000)
store.flush()
ledger.record(datetime(2026,1,2,8,0,30), 2000, Sample("app.exe"), 180000)
os._exit(23)
""", str(db_path)], cwd=Path(__file__).resolve().parents[1], timeout=15)
            self.assertEqual(result.returncode, 23)
            db = Store(db_path)
            try:
                data = db.report("2026-01-02", "2026-01-02")
                self.assertEqual((data["focus"], data["uses"]), (30000, 1))
                self.assertEqual(data["timeline"][0]["duration"], 30000)
            finally:
                db.close()
            conn = sqlite3.connect(db_path)
            try:
                self.assertEqual(conn.execute("PRAGMA integrity_check").fetchone()[0], "ok")
            finally:
                conn.close()
