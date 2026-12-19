"""ActivityTracker 的唯一入口。"""
import argparse
import configparser
import ctypes
import hashlib
import json
import logging
import os
import secrets
import signal
import sqlite3
import time
from datetime import datetime
from http.client import HTTPConnection
from logging.handlers import RotatingFileHandler
from pathlib import Path
from threading import Event, Thread

from tracker.audio import Audio
from tracker.http import Server
from tracker.ledger import Ledger, Sample
from tracker.store import Store
from tracker.windows import idle_ms, instance, sample, user_sid

HOME = Path(os.environ["LOCALAPPDATA"]) / "ActivityTracker"


def port_number():
    config = configparser.ConfigParser()
    config.read(HOME/"bootstrap.ini", encoding="utf-8-sig")
    value = config.getint("http", "port", fallback=18765)
    if not 1024 <= value <= 65535:
        raise ValueError("端口必须在 1024～65535 之间")
    return value


def notify(message):
    ctypes.windll.user32.MessageBoxW(None, message, "ActivityTracker", 0x10)


def open_dashboard(port):
    # 先验证实例身份，避免把访问令牌交给占用端口的其他程序。
    for _ in range(30):
        conn = HTTPConnection("127.0.0.1", port, timeout=.4)
        try:
            token = (HOME/"session.key").read_text(encoding="ascii")
            conn.request("GET", "/api/v1/health")
            digest = json.loads(conn.getresponse().read(512))["id"]
            if token and digest == hashlib.sha256(token.encode()).hexdigest():
                os.startfile(f"http://127.0.0.1:{port}/#{token}")
                return
        except (OSError, ValueError, KeyError, TypeError):
            pass
        finally:
            conn.close()
        time.sleep(.15)
    notify(f"无法连接到本地看板，请检查端口 {port} 和运行日志。")


def collect(server):
    stop = server.stop
    ledger = Ledger(server.db)
    flush_at = time.monotonic() + 30
    failures = 0
    while not stop.is_set():
        config = server.config
        server.audio.aliases = config["aliases"]
        interval = config["interval"]
        start, before = datetime.now(), time.monotonic()
        try:
            observed = sample(config, server.audio.read()[0])
        except Exception:
            logging.exception("本轮采集失败")
            observed = Sample()
        stop.wait(max(0, before + interval - time.monotonic()))
        now = time.monotonic()
        elapsed = round((now - before) * 1000)
        wall = (datetime.now() - start).total_seconds()
        if elapsed <= (interval + 2)*1000 and abs(wall-elapsed/1000) < 2:
            ledger.record(start, elapsed, observed, config["afk"]*1000, end_idle_ms=idle_ms())
        else:
            ledger.reset()
        if now >= flush_at:
            try:
                server.db.flush()
                server.error = ""
                failures = 0
            except sqlite3.Error:
                logging.exception("落盘失败")
                failures += 1
                server.error = "数据保存失败，正在重试，请检查磁盘空间和日志。"
                if failures >= 10:
                    raise
            flush_at = now + 30


def run(port, service):
    stop = Event()
    for sig in (signal.SIGINT, signal.SIGTERM):
        signal.signal(sig, lambda *_: stop.set())
    audio = Audio()
    token = secrets.token_urlsafe(32)
    db = Store(HOME/"activity.db")
    try:
        server = Server(port, db, audio, stop, token)
        (HOME/"session.key").write_text(token, encoding="ascii")
        sound = Thread(target=audio.run, args=(stop,), daemon=True)
        sound.start()
        listener = Thread(target=server.serve_forever, daemon=True)
        listener.start()
        try:
            if not service:
                Thread(target=open_dashboard, args=(port,), daemon=True).start()
            collect(server)
            # 采集线程已结算末段。必须先提交，再通知等待退出确认的页面。
            db.flush()
            server.saved = True
        finally:
            stop.set()
            server.save_finished.set()
            server.shutdown()
            server.server_close()
            sound.join(timeout=2)
    finally:
        db.close()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--service", action="store_true", help="后台静默运行")
    args = parser.parse_args()
    HOME.mkdir(parents=True, exist_ok=True)
    try:
        port = port_number()
        with instance("ActivityTracker." + user_sid()) as first:
            if first:
                logging.basicConfig(handlers=[RotatingFileHandler(
                    HOME/"activity.log", maxBytes=262144, backupCount=2, encoding="utf-8")],
                    format="%(asctime)s %(levelname)s %(message)s")
                run(port, args.service)
            elif not args.service:
                open_dashboard(port)
    except Exception as exc:
        logging.exception("启动或采集失败")
        if not args.service:
            notify(f"无法启动或继续采集。请检查端口及数据目录。\n{exc}\n{HOME}")
        raise SystemExit(1) from exc


if __name__ == "__main__":
    main()
