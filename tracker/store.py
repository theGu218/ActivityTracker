"""一个串行访问的 SQLite 连接。写缓冲与查询快照共用短临界区。"""
import json
import sqlite3
from collections import Counter, defaultdict
from threading import RLock

SCHEMA = """
CREATE TABLE IF NOT EXISTS daily (
    day TEXT PRIMARY KEY, awake INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS usage (
    day TEXT NOT NULL, app TEXT NOT NULL, focus INTEGER NOT NULL,
    audio INTEGER NOT NULL, standby INTEGER NOT NULL, uses INTEGER NOT NULL,
    PRIMARY KEY(day, app)
) WITHOUT ROWID;
CREATE INDEX IF NOT EXISTS by_app ON usage(app, day);
CREATE TABLE IF NOT EXISTS segments (
    id INTEGER PRIMARY KEY, day TEXT NOT NULL, app TEXT NOT NULL,
    start_ms INTEGER NOT NULL, duration INTEGER NOT NULL
);
CREATE INDEX IF NOT EXISTS by_day ON segments(day, id);
CREATE TABLE IF NOT EXISTS settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
PRAGMA user_version=1;
"""


class Store:
    def __init__(self, path):
        self.lock = RLock()
        self.conn = sqlite3.connect(path, timeout=5, check_same_thread=False)
        self.conn.execute("PRAGMA busy_timeout=5000")
        self.conn.execute("PRAGMA journal_mode=WAL")
        self.conn.execute("PRAGMA synchronous=FULL")
        self.conn.execute("PRAGMA cache_size=-1024")
        if self.conn.execute("PRAGMA user_version").fetchone()[0] > 1:
            self.conn.close()
            raise RuntimeError("数据库由较新版本创建")
        self.conn.executescript(SCHEMA)
        self.awake = Counter()
        self.rows = defaultdict(lambda: [0, 0, 0, 0])
        self.spans = []
        self.tail_id = None
        self.tail_key = None

    def add(self, start, ms, app, audio, standby, switched):
        day = start.date().isoformat()
        at = int(start.timestamp() * 1000)
        with self.lock:
            self.awake[day] += ms
            for key in audio:
                self.rows[day, key][1] += ms
            for key in standby:
                self.rows[day, key][2] += ms
            if app:
                row = self.rows[day, app]
                row[0] += ms
                row[3] += int(switched)
                if not switched and self.spans and self.spans[-1][:2] == [day, app]:
                    self.spans[-1][3] += ms
                else:
                    extend = not switched and not self.spans and self.tail_key == (day, app)
                    self.spans.append([day, app, at, ms, self.tail_id if extend else None])

    def flush(self):
        with self.lock:
            if not self.awake:
                return
            tail = self.tail_id
            with self.conn:
                self.conn.executemany("""
                    INSERT INTO daily VALUES (?,?) ON CONFLICT(day) DO UPDATE SET
                    awake = awake + excluded.awake""", self.awake.items())
                self.conn.executemany("""
                    INSERT INTO usage VALUES (?,?,?,?,?,?) ON CONFLICT(day,app) DO UPDATE SET
                    focus=focus+excluded.focus, audio=audio+excluded.audio,
                    standby=standby+excluded.standby, uses=uses+excluded.uses""",
                    ((*key, *values) for key, values in self.rows.items()))
                for day, app, at, ms, existing in self.spans:
                    if existing:
                        self.conn.execute("UPDATE segments SET duration=duration+? WHERE id=?", (ms, existing))
                    else:
                        tail = self.conn.execute(
                            "INSERT INTO segments(day,app,start_ms,duration) VALUES (?,?,?,?)",
                            (day, app, at, ms)).lastrowid
            if self.spans:
                self.tail_id, self.tail_key = tail, tuple(self.spans[-1][:2])
            self.spans.clear()
            self.rows.clear()
            self.awake.clear()

    def settings(self):
        with self.lock:
            return {k: json.loads(v) for k, v in self.conn.execute("SELECT key,value FROM settings")}

    def update(self, changes):
        with self.lock, self.conn:
            self.conn.executemany("INSERT OR REPLACE INTO settings VALUES (?,?)",
                                  ((k, json.dumps(v)) for k, v in changes.items()))

    def report(self, first, last):
        with self.lock:
            bounds = (first, last)
            awake = self.conn.execute("SELECT SUM(awake) FROM daily WHERE day BETWEEN ? AND ?",
                                      bounds).fetchone()[0] or 0
            awake += sum(ms for d, ms in self.awake.items() if first <= d <= last)
            totals = defaultdict(lambda: [0, 0, 0, 0])
            for app, *values in self.conn.execute("""
                SELECT app, SUM(focus), SUM(audio), SUM(standby), SUM(uses)
                FROM usage WHERE day BETWEEN ? AND ? GROUP BY app""", bounds):
                totals[app] = values
            for (day, app), values in self.rows.items():
                if first <= day <= last:
                    for i, n in enumerate(values):
                        totals[app][i] += n
            spans = [list(row) for row in self.conn.execute("""
                SELECT app,start_ms,duration,id FROM segments
                WHERE day BETWEEN ? AND ? ORDER BY day DESC,id DESC LIMIT 201""", bounds)]
            for day, app, at, ms, existing in self.spans:
                if first <= day <= last:
                    if existing and spans and spans[0][3] == existing:
                        spans[0][2] += ms
                    else:
                        spans.insert(0, [app, at, ms, None])
        keys = ("focus", "audio", "standby", "uses")
        apps = [dict(app=a, **dict(zip(keys, v))) for a, v in sorted(totals.items())]
        sums = {k: sum(row[k] for row in apps) for k in keys}
        return dict(awake=awake, idle=awake-sums["focus"], apps=apps,
                    timeline=[dict(app=a, start=t, duration=n) for a,t,n,_ in spans[:200]],
                    truncated=len(spans)>200, **sums)

    def close(self):
        self.flush()
        self.conn.close()
