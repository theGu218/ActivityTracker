import hashlib
import tempfile
import unittest
from pathlib import Path
from zipfile import ZipFile

from tools.package import bundle, notes
from tracker import VERSION


class PackageTests(unittest.TestCase):
    def test_repository_release_notes_match_python_version(self):
        log = (Path(__file__).resolve().parents[1] / "changelog.md").read_text(encoding="utf-8")
        self.assertTrue(notes(log, VERSION, ""))

    def test_exact_section_and_tag(self):
        log = "## 1.2.0-alpha.2 · 试用\n\n重点\n\n## 1.2.0-alpha.1\n旧版"
        self.assertEqual(notes(log, "1.2.0-alpha.2", "v1.2.0-alpha.2"), "重点")
        with self.assertRaises(ValueError):
            notes(log, "1.2.0-alpha.2", "v1.2.0")
        with self.assertRaises(ValueError):
            notes(log, "1.2.0", "")

    def test_archive_checksum_and_privacy(self):
        with tempfile.TemporaryDirectory() as folder:
            out = Path(folder)
            root = out/"ActivityTracker"
            root.mkdir()
            with self.assertRaises(ValueError):
                bundle(root, out/"test.zip")
            for path in ["ActivityTracker.exe", "_internal/web/index.html",
                         "_internal/web/app.js", "_internal/web/style.css",
                         "_internal/changelog.md", "_internal/sqlite3.dll"]:
                (root/path).parent.mkdir(parents=True, exist_ok=True)
                (root/path).write_bytes(b"test")
            target = out/"test.zip"
            bundle(root, target)
            with ZipFile(target) as z:
                self.assertIn("ActivityTracker/ActivityTracker.exe", z.namelist())
            self.assertEqual((out/"test.zip.sha256").read_text().split()[0],
                             hashlib.sha256(target.read_bytes()).hexdigest())
            (root/"session.key").touch()
            with self.assertRaises(SystemExit):
                bundle(root, out/"private.zip")
