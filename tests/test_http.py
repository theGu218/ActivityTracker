import json
import unittest
from http.client import HTTPConnection
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Thread, Event
from unittest.mock import patch

from tracker.store import Store
from tracker.http import Server
from tracker.audio import Audio


class HttpTests(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.home = Path(tmp.name)
        self.db = Store(self.home/"test.db")
        self.addCleanup(self.db.close)
        self.server = Server(0, self.db, Audio(), Event(), "test-token")
        self.addCleanup(self.server.server_close)
        Thread(target=self.server.serve_forever, daemon=True).start()
        self.addCleanup(self.server.shutdown)

    def request(self, path, body=None, token="test-token", **headers):
        conn = HTTPConnection(*self.server.server_address, timeout=3)
        conn.request("GET" if body is None else "PATCH", "/api/v1/"+path,
                     None if body is None else json.dumps(body),
                     {"X-Tracker-Token":token,"Content-Type":"application/json",**headers})
        response = conn.getresponse()
        return response.status, json.loads(response.read())

    def test_access_and_settings(self):
        self.assertEqual(self.request("settings", token="bad")[0],403)
        self.assertEqual(self.request("settings", Host="other.test")[0],403)
        self.assertEqual(self.request("settings", {}, Origin="https://example.org")[0],403)
        self.assertEqual(self.request("settings", {"afk":0})[0],400)
        self.assertEqual(self.request("settings", {"afk":120})[0],200)
        self.assertEqual(self.request("settings")[1]["afk"],120)
        self.assertEqual(self.request("stats?range=custom&start=bad")[0],400)
        self.assertEqual(self.request("stats?range=today")[1]["awake"],0)

    def test_exit_reports_failed_save(self):
        def fail():
            if self.server.stop.wait(2):
                self.server.save_finished.set()  # 未确认保存成功

        worker = Thread(target=fail)
        worker.start()
        conn = HTTPConnection(*self.server.server_address, timeout=3)
        conn.request("POST", "/api/v1/shutdown", "{}",
                     {"X-Tracker-Token": "test-token", "Content-Type": "application/json"})
        response = conn.getresponse()
        response.read()
        worker.join()
        self.assertEqual(response.status, 503)

    def test_failed_service_exits_nonzero(self):
        import main
        from contextlib import nullcontext
        with (patch.object(main, "HOME", self.home), patch.object(main, "RotatingFileHandler"),
              patch.object(main, "instance", return_value=nullcontext(True)),
              patch.object(main, "run", side_effect=OSError("模拟保存失败")),
              patch("sys.argv", ["main.py", "--service"]), self.assertLogs(level="ERROR")):
            with self.assertRaises(SystemExit) as exc:
                main.main()
        self.assertEqual(exc.exception.code, 1)
