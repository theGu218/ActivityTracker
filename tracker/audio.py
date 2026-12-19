"""只采集输出电平与静音状态，COM 对象不跨线程传递。"""
import logging
import time

import psutil

from .rules import identify


class Gate:
    def __init__(self):
        self.windows = {}

    def update(self, now, loud, audible, aliases=None):
        aliases = aliases or {}
        audible = {identify(name, aliases) for name in audible}
        loud = {identify(name, aliases) for name in loud}
        self.windows = {k: pair for k, pair in self.windows.items()
                        if k in audible and now - pair[1] <= 1.5}
        for name in loud:
            first, _ = self.windows.get(name, (now, now))
            self.windows[name] = first, now
        return {k for k, (first, last) in self.windows.items() if last-first >= 5}


def sessions():
    from comtypes import CLSCTX_ALL
    from pycaw.utils import AudioUtilities
    from pycaw.api.audioclient import ISimpleAudioVolume
    from pycaw.api.audiopolicy import IAudioSessionControl2, IAudioSessionManager2
    from pycaw.api.endpointvolume import IAudioMeterInformation, IAudioEndpointVolume

    def activate(device, interface):
        return device.Activate(interface._iid_, CLSCTX_ALL, None).QueryInterface(interface)

    # 只查询活动输出端点的会话和音量，无需读取名称、驱动等全部设备属性。
    devices = AudioUtilities.GetDeviceEnumerator().EnumAudioEndpoints(0, 1)
    outputs = []
    failed = False
    for index in range(devices.GetCount()):
        try:
            device = devices.Item(index)
            manager = activate(device, IAudioSessionManager2)
            group = manager.GetSessionEnumerator()
            volume = activate(device, IAudioEndpointVolume)
            meters = []
            outputs.append((volume, meters))
            for i in range(group.GetCount()):
                try:
                    ctrl = group.GetSession(i)
                    pid = ctrl.QueryInterface(IAudioSessionControl2).GetProcessId()
                    if pid and ctrl.GetState() == 1:
                        meters.append((psutil.Process(pid).name().casefold(),
                                       ctrl.QueryInterface(ISimpleAudioVolume),
                                       ctrl.QueryInterface(IAudioMeterInformation)))
                except (psutil.Error, OSError):
                    continue
                except Exception:
                    failed = True
        except Exception:
            failed = True
    return outputs, ("部分可用" if failed else "正常") if outputs else "无可用输出"


def levels(outputs):
    audible, loud = set(), set()
    for volume, meters in outputs:
        try:
            if not meters or volume.GetMute() or volume.GetMasterVolumeLevelScalar() <= 0:
                continue
        except Exception:
            # 设备热拔插只影响当前端点，下轮枚举会移除它。
            continue
        for exe, session, meter in meters:
            try:
                if not session.GetMute() and session.GetMasterVolume() > 0:
                    peak = meter.GetPeakValue()
                    audible.add(exe)
                    if peak > .001:
                        loud.add(exe)
            except Exception:  # 会话可在两次读取之间释放
                continue
    return loud, audible


class Audio:
    def __init__(self):
        self.aliases = {}
        self.latest = (time.monotonic(), set(), "初始化中")

    def read(self):
        at, active, state = self.latest
        return (active, state) if time.monotonic() - at < 5 else (set(), "检测中断")

    def run(self, stop):
        import ctypes
        ole = ctypes.windll.ole32
        while not stop.is_set():
            initialized = False
            try:
                # 轮询模式与 comtypes 首次导入时的默认 STA 一致。
                initialized = ole.CoInitializeEx(None, 2) in (0, 1)
                if not initialized:
                    raise RuntimeError("COM 初始化失败")
                self.monitor(stop)
            except ImportError:
                self.latest = time.monotonic(), set(), "缺少音频依赖"
                return
            except Exception:
                logging.exception("音频检测失败，稍后重试")
                self.latest = time.monotonic(), set(), "重试中"
                stop.wait(4)
            finally:
                if initialized:
                    ole.CoUninitialize()

    def monitor(self, stop):
        gate = Gate()
        while not stop.is_set():
            outputs, state = sessions()
            for _ in range(8):
                now = time.monotonic()
                active = gate.update(now, *levels(outputs), aliases=self.aliases)
                self.latest = now, active, state
                if stop.wait(.25):
                    return
