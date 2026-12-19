"""在隔离的数据目录试跑真实后台，不改动用户的开机启动项。"""
import json
import os
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import time
import sqlite3
from http.client import HTTPConnection

import psutil


def smoke(command):
    with tempfile.TemporaryDirectory() as temp:
        home = Path(temp)/"ActivityTracker"
        home.mkdir()
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        (home/"bootstrap.ini").write_text(f"[http]\nport={port}\n")
        env = dict(os.environ, LOCALAPPDATA=temp)
        args = [*command, "--service"]
        proc = subprocess.Popen(args, env=env)

        def call(route, method="GET"):
            token = (home/"session.key").read_text()
            conn = HTTPConnection("127.0.0.1", port, timeout=5)
            conn.request(method, "/api/v1/"+route, "{}",
                         {"X-Tracker-Token": token, "Content-Type":"application/json"})
            response = conn.getresponse()
            assert response.status == 200, response.status
            return json.loads(response.read())

        try:
            for _ in range(100):
                if (home/"session.key").is_file():
                    break
                if proc.poll() is not None:
                    raise RuntimeError("启动失败或已有实例运行")
                time.sleep(.1)
            subprocess.run(args, env=env, check=True, timeout=8)
            assert "afk" in call("settings")
            assert isinstance(call("apps"), list)
            assert "ActivityTracker" in call("changelog")
            for route in ("/", "/style.css", "/app.js"):
                conn = HTTPConnection("127.0.0.1", port, timeout=5)
                conn.request("GET", route)
                response = conn.getresponse()
                assert response.status == 200 and response.read()
            seconds = int(os.getenv("TRACKER_SMOKE_SECONDS", 5))
            parent = psutil.Process(proc.pid)
            started = time.monotonic()
            processes = [parent, *parent.children(recursive=True)]
            for p in processes:
                p.cpu_percent()
            rss_samples = []
            for elapsed in range(1, seconds + 1):
                time.sleep(1)
                rss_samples.append(sum(p.memory_info().rss for p in processes))
                if elapsed % 10 == 0:
                    assert call("stats?range=all")["error"] == ""
                    print("elapsed:", elapsed, "rss_MiB:", round(rss_samples[-1]/2**20, 1))
            info = call("stats?range=all")
            cpu = sum(p.cpu_percent() for p in processes)
            print("sample_s:", round(time.monotonic()-started,1),
                  "cpu_one_core_pct:", round(cpu, 2),
                  "machine_pct:", round(cpu/(psutil.cpu_count() or 1), 3),
                  "max_sampled_MiB:", round(max(rss_samples)/2**20, 1))
            mem = [p.memory_info() for p in [parent, *parent.children(recursive=True)]]
            print("audio:", info["audio_state"], "awake_ms:", info["awake"],
                  "working_set_MiB:", round(sum(m.rss for m in mem) / 2**20,1),
                  "private_MiB:", round(sum(m.private for m in mem) / 2**20,1))
            assert info["awake"] > 0
            if seconds >= 40:
                assert max(rss_samples) <= 80_000_000, "采样工作集超出 80 MB"
                snapshot = sqlite3.connect((home/"activity.db").as_uri()+"?mode=ro", uri=True)
                try:
                    committed = snapshot.execute("SELECT SUM(awake) FROM daily").fetchone()[0]
                    print("committed_before_exit_ms:", committed)
                    assert committed and committed >= 25000
                finally:
                    snapshot.close()
            assert info["focus"] + info["idle"] == info["awake"]
            assert info["audio_state"] in ("正常","部分可用","无可用输出")
            call("shutdown","POST")
            assert proc.wait(timeout=8) == 0
            db = sqlite3.connect(home/"activity.db")
            try:
                assert db.execute("PRAGMA integrity_check").fetchone()[0] == "ok"
                assert db.execute("PRAGMA journal_mode").fetchone()[0] == "wal"
                assert db.execute("SELECT SUM(awake) FROM daily").fetchone()[0] >= info["awake"]
            finally:
                db.close()
        finally:
            if proc.poll() is None:
                proc.terminate()
                proc.wait(timeout=5)
            log = home/"activity.log"
            if log.exists() and log.stat().st_size:
                # 原始回溯可能含机器路径、进程名等个人信息。
                print("本轮运行产生了本机诊断日志，已省略具体内容。")


if __name__ == "__main__":
    smoke(sys.argv[1:] or [sys.executable, "main.py"])
