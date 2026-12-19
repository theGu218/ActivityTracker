"""从已验证的 PyInstaller 目录生成可校验的 Windows 试用包。"""
import argparse
import hashlib
import re
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

from tools.check_privacy import check
from tracker import VERSION


def notes(log, version, tag):
    if not re.fullmatch(r"\d+\.\d+\.\d+(?:-(?:alpha|beta|rc)\.\d+)?", version):
        raise ValueError("版本号格式错误")
    if tag and tag != "v" + version:
        raise ValueError("标签与应用版本不一致")
    header = re.search(r"^## (\S+).*$", log, re.MULTILINE)
    if not header or header[1] != version:
        raise ValueError("更新日志首条版本与应用不一致")
    text = log[header.end():].split("\n## ", 1)[0].strip()
    if not text:
        raise ValueError("缺少本次版本说明")
    return text


def bundle(root, archive):
    paths = sorted(p.relative_to(root) for p in root.rglob("*") if p.is_file())
    check(p.as_posix() for p in paths)
    required = {"ActivityTracker.exe", "_internal/web/index.html", "_internal/web/style.css",
                "_internal/web/app.js", "_internal/changelog.md", "_internal/sqlite3.dll"}
    if not required <= {p.as_posix() for p in paths if (root/p).stat().st_size}:
        raise ValueError("程序文件或静态资源不完整")
    with ZipFile(archive, "x", ZIP_DEFLATED) as package:
        for p in paths:
            package.write(root/p, "ActivityTracker/" + p.as_posix())
    with ZipFile(archive) as package:
        if package.testzip() is not None or len(package.namelist()) != len(paths):
            raise ValueError("ZIP 校验失败")
    with archive.open("rb") as stream:
        sha = hashlib.file_digest(stream, "sha256").hexdigest()
    archive.with_suffix(".zip.sha256").write_text(f"{sha}  {archive.name}\n", encoding="ascii")
    print(f"{archive.name}  {len(paths)} 个文件  SHA256 {sha}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", type=Path, default=Path("dist/ActivityTracker"))
    parser.add_argument("--out", type=Path, default=Path("dist/packages"))
    parser.add_argument("--tag", default="")
    parser.add_argument("--commit", default="")
    args = parser.parse_args()
    if args.commit and not re.fullmatch("[a-f0-9]{7,40}", args.commit):
        parser.error("提交号无效")
    log = Path("changelog.md").read_text(encoding="utf-8")
    description = notes(log, VERSION, args.tag)
    if f"**{VERSION}**" not in Path("README.md").read_text(encoding="utf-8"):
        parser.error("README 版本不匹配")
    if (args.root/"_internal/changelog.md").read_text(encoding="utf-8") != log:
        parser.error("内置更新日志过期")
    args.out.mkdir(parents=True, exist_ok=True)
    suffix = "-" + args.commit[:8] if args.commit and not args.tag else ""
    bundle(args.root, args.out/f"ActivityTracker-{VERSION}{suffix}-windows-x64.zip")
    (args.out/"notes.md").write_text(description + "\n", encoding="utf-8")
