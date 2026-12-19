import unittest
from unittest.mock import Mock, patch
import os
from pathlib import Path
from tempfile import TemporaryDirectory

from tracker.audio import Gate, levels, sessions


class SoundTests(unittest.TestCase):
    def test_alternating_audio_processes_share_one_confirmation(self):
        gate = Gate()
        for i in range(25):
            name = ("mumunxmain.exe", "mumuplayer.exe")[i // 12 % 2]
            active = gate.update(i / 4, {name}, {name})
        self.assertEqual(active, {"mumu"})
        self.assertEqual(gate.update(6.25, {"helper.exe"}, {"helper.exe"},
                                     {"helper.exe": "mumu"}), {"mumu"})

    def test_unplugged_output_does_not_hide_other_audio(self):
        disconnected = Mock()
        disconnected.GetMute.side_effect = OSError("模拟拔出耳机")
        volume = Mock()
        volume.GetMute.return_value = False
        volume.GetMasterVolumeLevelScalar.return_value = 0.4
        session = Mock()
        session.GetMute.return_value = False
        session.GetMasterVolume.return_value = 0.5
        meter = Mock()
        meter.GetPeakValue.return_value = 0.2
        meters = [("music.exe", session, meter)]
        self.assertEqual(levels([(disconnected, meters), (volume, meters)]),
                         ({"music.exe"}, {"music.exe"}))
        session.GetMute.return_value = True
        self.assertEqual(levels([(volume, meters)]), (set(), set()))
        session.GetMute.return_value = False
        volume.GetMute.return_value = True
        self.assertEqual(levels([(volume, meters)]), (set(), set()))
        volume.GetMute.return_value = False
        meter.GetPeakValue.side_effect = OSError("失效会话")
        self.assertEqual(levels([(volume, meters)]), (set(), set()))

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
    @patch("tracker.windows.locked", return_value=True)
    @patch("tracker.windows.psutil.process_iter")
    def test_mumu_services_cannot_trigger_standby_without_player(self, processes, _locked):
        from tracker.windows import sample
        helpers = ["MuMuNxService.exe", "MuMuRemoteService.exe", "MuMuUpdater.exe"]
        config = {"allowlist": ["mumu"], "aliases": {s.lower(): "mumu" for s in helpers}}
        processes.return_value = [Mock(info={"name": name}) for name in helpers]
        self.assertEqual(sample(config, set()).running, set())
        processes.return_value.extend(Mock(info={"name": exe}) for exe in
                                      ("MuMuNxMain.exe", "MuMuNxMain.exe", "MuMuPlayer.exe"))
        self.assertEqual(sample(config, set()).running, {"mumu"})

    def test_audio_inventory_avoids_device_property_store(self):
        from pycaw.utils import AudioUtilities
        with (patch.object(AudioUtilities, "GetAllDevices", side_effect=AssertionError("枚举了设备全部属性")),
              patch.object(AudioUtilities, "GetDeviceEnumerator") as enumerator):
            devices = enumerator.return_value.EnumAudioEndpoints.return_value
            devices.GetCount.return_value = 0
            self.assertEqual(sessions(), ([], "无可用输出"))
            enumerator.return_value.EnumAudioEndpoints.assert_called_once_with(0, 1)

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
