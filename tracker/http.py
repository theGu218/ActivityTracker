import hashlib
import json
import logging
import secrets
from datetime import date, timedelta
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from threading import BoundedSemaphore, Event
from urllib.parse import parse_qs, urlsplit

from . import VERSION
from .rules import describe, NAMES
from .windows import ROOT, startup, startup_path

DEFAULTS = dict(afk=180, interval=2, refresh=10, allowlist=[], apps={}, aliases={})
FILES = {"/": ("index.html", "text/html"), "/app.js": ("app.js", "text/javascript"),
         "/style.css": ("style.css", "text/css")}


def dates(params):
    today = date.today()
    period = params.get("range", ["today"])[0]
    if period == "today":
        return str(today), str(today)
    if period == "week":
        return str(today-timedelta(days=today.weekday())), str(today)
    if period == "all":
        return "0001-01-01", str(today)
    if period == "custom":
        start, end = (date.fromisoformat(params[key][0]) for key in ("start", "end"))
        if start <= end:
            return str(start), str(end)
    raise ValueError("日期范围无效")


def valid_key(key):
    return isinstance(key, str) and 0 < len(key) <= 255 and not any(c in key for c in "/\\\0")


def validate(data):
    if not isinstance(data, dict) or data.keys() - DEFAULTS.keys():
        raise ValueError
    for key, low, high in (("afk", 5, 86400), ("interval", 1, 5), ("refresh", 0, 3600)):
        if key in data and (type(data[key]) is not int or not low <= data[key] <= high):
            raise ValueError
    allowed = data.get("allowlist", [])
    if not isinstance(allowed, list) or not all(map(valid_key, allowed)):
        raise ValueError
    apps, aliases = data.get("apps", {}), data.get("aliases", {})
    if not isinstance(apps, dict) or not isinstance(aliases, dict):
        raise ValueError
    for key, info in apps.items():
        if not valid_key(key) or not isinstance(info, dict) or info.keys() - {"name", "category"}:
            raise ValueError
        if not all(isinstance(v, str) and len(v) <= 60 for v in info.values()):
            raise ValueError
    for key, target in aliases.items():
        if not valid_key(key) or not key.endswith(".exe") or not valid_key(target):
            raise ValueError


class Server(ThreadingHTTPServer):
    daemon_threads = False
    allow_reuse_address = False

    def __init__(self, port, db, audio, stop, token):
        self.db, self.audio, self.stop, self.token = db, audio, stop, token
        self.config = DEFAULTS | db.settings()
        self.slots = BoundedSemaphore(6)
        self.error = ""
        self.save_finished = Event()
        self.saved = False
        super().__init__(("127.0.0.1", port), Handler)
        self.host = f"127.0.0.1:{self.server_port}"

    def process_request(self, request, address):
        if not self.slots.acquire(False):
            self.shutdown_request(request)
            return
        request.settimeout(4)
        super().process_request(request, address)

    def process_request_thread(self, request, address):
        try:
            super().process_request_thread(request, address)
        finally:
            self.slots.release()


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def send(self, code, obj, mime="application/json"):
        body = obj if isinstance(obj, bytes) else json.dumps(obj).encode()
        self.send_response(code)
        self.send_header("Content-Type", mime+"; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Referrer-Policy", "no-referrer")
        self.send_header("Content-Security-Policy", "default-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'")
        self.end_headers()
        self.wfile.write(body)

    def dispatch(self):
        s = self.server
        url = urlsplit(self.path)
        path = url.path
        get = self.command == "GET"
        origin = self.headers.get("Origin")
        if self.headers.get("Host") != s.host or (origin and origin != "http://"+s.host):
            return self.send(403, {"error":"来源无效"})
        if get and path in FILES:
            filename, mime = FILES[path]
            return self.send(200, (ROOT/"web"/filename).read_bytes(), mime)
        if get and path == "/api/v1/health":
            return self.send(200, {"id":hashlib.sha256(s.token.encode()).hexdigest()})
        if not secrets.compare_digest(self.headers.get("X-Tracker-Token", "").encode(), s.token.encode()):
            return self.send(403, {"error":"请重新双击 ActivityTracker 打开看板"})
        if not get:
            size = int(self.headers.get("Content-Length", "0"))
            if not 0 < size <= 65536 or self.headers.get_content_type() != "application/json":
                raise ValueError
            data = json.loads(self.rfile.read(size))
        if path == "/api/v1/stats" and get:
            result = s.db.report(*dates(parse_qs(url.query)))
            for row in result["apps"]:
                row.update(describe(row["app"], s.config))
            result.update(audio_state=s.audio.read()[1], error=s.error, version=VERSION)
            return self.send(200, result)
        if path == "/api/v1/settings" and (get or self.command == "PATCH"):
            if not get:
                validate(data)
                with s.db.lock:
                    s.db.update(data)
                    s.config = s.config | data
            return self.send(200, s.config | {"autostart":startup_path().exists()})
        if path == "/api/v1/apps" and get:
            keys = set(NAMES) | set(s.config["apps"]) | set(s.config["allowlist"])
            keys.update(r["app"] for r in s.db.report("0001-01-01","9999-12-31")["apps"])
            return self.send(200, [dict(app=k, **describe(k, s.config)) for k in sorted(keys)])
        if path == "/api/v1/autostart" and self.command == "POST":
            if not isinstance(data, dict) or type(data.get("enabled")) is not bool:
                raise ValueError
            startup(data["enabled"])
            return self.send(200, {"autostart":startup_path().exists()})
        if path == "/api/v1/changelog" and get:
            return self.send(200, (ROOT/"changelog.md").read_text(encoding="utf-8"))
        if path == "/api/v1/shutdown" and self.command == "POST":
            s.stop.set()
            if not s.save_finished.wait(12) or not s.saved:
                return self.send(503, {"error":"未确认最终保存，请检查本地日志和剩余磁盘空间。"})
            return self.send(200, {"stopping":True})
        self.send(404, {"error":"接口不存在"})

    def handle_api(self):
        try:
            self.dispatch()
        except (ValueError, KeyError, TypeError, RecursionError):
            self.send(400, {"error":"请检查输入的日期、范围或设置"})
        except (ConnectionError, TimeoutError):
            pass
        except Exception:
            logging.exception("本地接口异常")
            self.send(500, {"error":"操作失败，请检查本地运行日志"})

    do_GET = do_POST = do_PATCH = handle_api
