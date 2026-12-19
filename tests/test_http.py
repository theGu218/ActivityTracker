import json
import unittest
from http.client import HTTPConnection
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Thread, Event

from tracker.store import Store
from tracker.http import Server
from tracker.audio import Audio


class HttpTests(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.db = Store(Path(tmp.name)/"test.db")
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
