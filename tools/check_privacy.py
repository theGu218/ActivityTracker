"""在推送前及 CI 中拦截常见的本机数据文件。不要把文件内容写入日志。"""
from fnmatch import fnmatchcase
from pathlib import PurePosixPath
import subprocess

PRIVATE = ("*.db", "*.db-*", "*.sqlite", "*.sqlite-*", "*.sqlite3", "*.sqlite3-*",
           "*.log", "*.log.*", ".env*", "bootstrap.ini", "session.key",
           "usage_stats.json", "software_map.json")


def private_name(path):
    name = PurePosixPath(path.replace("\\", "/")).name.casefold()
    return any(fnmatchcase(name, pattern) for pattern in PRIVATE)


def check(paths):
    count = sum(private_name(name) for name in paths)
    if count:
        raise SystemExit(f"检测到 {count} 个不应公开的运行文件。请在本地检查文件列表。")


if __name__ == "__main__":
    files = subprocess.check_output(["git", "ls-files", "-z"]).decode("utf-8").split("\0")
    check(files)
    print("已跟踪文件名检查通过")
