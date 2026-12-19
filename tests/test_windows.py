import unittest
import os
from pathlib import Path
from tempfile import TemporaryDirectory

from tracker.audio import Gate


class SoundTests(unittest.TestCase):
    def test_ignore_ping_and_stop_on_mute(self):
        g = Gate()
        self.assertFalse(g.update(0, {"qq"}, {"qq"}))
        self.assertFalse(g.update(3, set(), {"qq"}))
        for i in range(20):
            self.assertFalse(g.update(4+i/4, {"music"}, {"music"}))
        self.assertEqual(g.update(9, {"music"}, {"music"}), {"music"})
        self.assertEqual(g.update(10, set(), {"music"}), {"music"})
        self.assertFalse(g.update(10.1, set(), set()))


@unittest.skipUnless(os.name == "nt", "仅限 Windows")
class WindowsTests(unittest.TestCase):
    def test_mutex_and_shortcut(self):
        from tracker.windows import instance, startup
        from win32com.shell import shell
        import pythoncom
        pythoncom.CoInitialize()
        self.addCleanup(pythoncom.CoUninitialize)
        with TemporaryDirectory() as tmp:
            name = "ActivityTracker.Test." + str(os.getpid())
            with instance(name) as first, instance(name) as other:
                self.assertTrue(first)
                self.assertFalse(other)
            path = Path(tmp)/"test.lnk"
            startup(True, path)
            link = pythoncom.CoCreateInstance(shell.CLSID_ShellLink, None,
                                              pythoncom.CLSCTX_INPROC_SERVER, shell.IID_IShellLink)
            link.QueryInterface(pythoncom.IID_IPersistFile).Load(str(path))
            self.assertIn("--service", link.GetArguments())
            self.assertTrue(link.GetPath(0)[0].lower().endswith("pythonw.exe"))
            startup(False, path)
            self.assertFalse(path.exists())
