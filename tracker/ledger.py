"""稳定采样区间的双账本结算。输入均为聚合后的应用标识。"""
from dataclasses import dataclass, field, replace
from datetime import datetime, timedelta


@dataclass(frozen=True)
class Sample:
    app: str = ""
    idle_ms: int = 0
    audio: set[str] = field(default_factory=set)
    running: set[str] = field(default_factory=set)  # 当前存活的挂机白名单应用
    locked: bool = False


class Ledger:
    def __init__(self, store):
        self.store = store
        self.reset()

    def reset(self):
        self.last = ""
        self.previous_end = None

    def record(self, start: datetime, ms: int, sample: Sample, afk_ms: int, *, end_idle_ms=None):
        if ms <= 0:
            return
        # 两轮之间也可能经历休眠或时钟跳变，不能沿用旧段的起点。
        if self.previous_end and abs(start - self.previous_end) >= timedelta(seconds=2):
            self.reset()
        self.previous_end = start + timedelta(milliseconds=ms)
        # 只在可能触及闲置阈值的区间核对最新输入时刻，不保存输入事件。
        if (sample.idle_ms + ms >= afk_ms and end_idle_ms is not None
                and 0 < end_idle_ms <= ms and not sample.locked):
            before_input = ms - end_idle_ms
            self._settle(start, before_input, sample, afk_ms)
            start += timedelta(milliseconds=before_input)
            sample = replace(sample, idle_ms=0)
            ms = end_idle_ms
        self._settle(start, ms, sample, afk_ms)

    def _settle(self, start, ms, sample, afk_ms):
        focus_ms = max(0, min(ms, afk_ms - sample.idle_ms))
        if sample.app in sample.audio:
            focus_ms = ms
        if sample.locked or not sample.app:
            focus_ms = 0
        while ms > 0:
            tomorrow = datetime.combine(start.date() + timedelta(days=1), datetime.min.time())
            until_midnight = max(1, round((tomorrow - start).total_seconds() * 1000))
            size = min(ms, until_midnight, focus_ms or ms)
            app = sample.app if focus_ms else ""
            audio = sample.audio - {app}
            standby = sample.running - audio - {app}
            self.store.add(start, size, app, audio, standby, app != self.last)
            self.last = app
            start += timedelta(milliseconds=size)
            ms -= size
            focus_ms = max(0, focus_ms - size)
