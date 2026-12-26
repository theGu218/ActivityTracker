using ActivityTracker;

static void Check(bool ok, string scenario)
{
    if (!ok) throw new Exception(scenario);
    Console.WriteLine($"通过  {scenario}");
}

var noon = new DateTime(2026, 6, 1, 12, 0, 0);
var ledger = new FocusClock();
ledger.Observe(noon, 0, new("code.exe", 179_500));
ledger.Observe(noon.AddSeconds(1), 1000, new("code.exe", 180_500));
var day = ledger.Today;
Check(day.Awake == 1000 && day.Focus == 500 && day.Spans.Single().App == "code.exe",
      "达到闲置阈值时只计入前半秒");

var midnight = noon.AddHours(12);
long origin = new DateTimeOffset(noon.Date).ToUnixTimeMilliseconds();
const long minute = 60000, hour = 60 * minute;
var selected = DateOnly.FromDateTime(noon);
var hourly = HourlyUsage.Split(selected, [
    new(origin - 500, 1000), new(origin + 10 * hour + 50 * minute, 20 * minute),
    new(origin + 11 * hour + 15 * minute, 135 * minute), new(origin + 24 * hour - 250, 750)]);
Check(hourly.Length == 24 && hourly[0] == 500 && hourly[23] == 250 &&
      hourly[10] == 10 * minute && hourly[11] == 55 * minute && hourly[12] == hour &&
      hourly[13] == 30 * minute && hourly.Sum() == 155 * minute + 750,
      "分时统计按整点拆段，合并同小时记录并排除跨日部分");
Check(HourlyUsage.Split(selected, []).All(v => v == 0) &&
      HourlyUsage.Split(selected, [new(origin, 24 * hour)]).All(v => v == hour),
      "空白日和连续全天都保留 24 格，整点不重复计入");
ledger.Observe(midnight.AddMilliseconds(-500), 9000, new("code.exe", 0));
ledger.Observe(midnight.AddMilliseconds(500), 10000, new("code.exe", 1000));
Check(ledger.Today.Focus == 500 && !ledger.Today.Spans.Single().NewUse,
      "跨午夜拆分时长，休眠间隙不补计，连续使用不重复增加次数");

var resume = new FocusClock();
resume.Observe(noon, 0, new("code.exe", 179_000));
resume.Observe(noon.AddSeconds(2), 2000, new("code.exe", 500));
Check(resume.Today.Focus == 1500 && resume.Today.Spans.Count == 2,
      "同一采样区间内先闲置再输入，恢复后重新计时");

var path = Path.Combine(Path.GetTempPath(), $"at-{Guid.NewGuid():N}.db");
using (var store = new History(path))
{
    var saved = new FocusClock(store.Read);
    saved.Recorded += store.Add;
    for (int i = 0; i < 4; i++)
    {
        saved.Observe(noon.AddSeconds(i), 1000 * i, new(i < 2 ? "code.exe" : "chrome.exe", 0));
        if (i == 1) store.Flush();
    }
}
using (var store = new History(path))
{
    var saved = store.Read(DateOnly.FromDateTime(noon));
    Check(saved.Awake == 3000 && saved.Focus == 3000 && saved.Spans.Count == 2 &&
          saved.Spans[0].Duration == 2000 && saved.Spans[1].App == "chrome.exe",
          "跨批次连续计时，关闭后重开独立数据库仍能还原时间段");
}

Check(Foreground.Group("MuMuNxMain.exe") == "mumu" &&
      Foreground.Group("MuMuPlayer.exe") == "mumu" &&
      Foreground.Group("SteamWebHelper.exe") == "steam" &&
      Foreground.Group("LockApp.exe") == null,
      "同组前台进程统一标识，锁屏界面排除");
var current = Foreground.Read();
Check(current.IdleMs >= 0 && (current.App == null || !current.App.Contains('\\')),
      "真实 Windows 采样只返回应用标识和闲置毫秒");

var four = new FocusClock();
for (int second = 0; second <= 14400; second++)
{
    string app = second < 7200 ? "code.exe" : "msedge.exe";
    long idle = second < 10800 ? 0 : 180000 + (second - 10800L) * 1000;
    four.Observe(noon.AddSeconds(second), second * 1000L,
        new(app, idle, ["cloudmusic.exe"], second >= 3600 ? ["mumu", "mumu", "cloudmusic.exe"] : []));
}
Check(four.Today.Awake == 14400000 && four.Today.Focus == 10800000 &&
      four.Today.Background.Count == 2 &&
      four.Today.Background.Single(s => s.App == "cloudmusic.exe" && s.Audio).Duration == 14400000 &&
      four.Today.Background.Single(s => s.App == "mumu" && !s.Audio).Duration == 10800000,
      "四小时内专注三小时，音乐四小时与挂机三小时独立计入，重复来源只计一次");

var switcher = new FocusClock();
switcher.Observe(noon, 0, new("mumu", 179500, [], ["mumu"]));
switcher.Observe(noon.AddSeconds(1), 1000, new("mumu", 180500, ["mumu"], ["mumu"]));
switcher.Observe(noon.AddSeconds(2), 2000, new(null, 181500, ["mumu"], ["mumu"]));
switcher.Observe(noon.AddSeconds(3), 3000, default);
Check(switcher.Today.Focus == 1500 && switcher.Today.Background.Count == 2 &&
      switcher.Today.Background[0] is { Audio: false, Duration: 500 } &&
      switcher.Today.Background[1] is { Audio: true, Duration: 1000 },
      "前台挂机越过闲置阈值转入副账本，发声豁免回前台，锁屏后只计音频");

var music = new Sample("code.exe", 0, ["cloudmusic.exe"], ["mumu"]);
var restart = new FocusClock();
restart.Observe(noon, 0, music);
restart.Observe(noon.AddSeconds(1), 1000, music);
restart.Observe(noon.AddSeconds(2), 2000, new("code.exe", 0));
restart.Observe(noon.AddSeconds(3), 3000, music);
restart.Observe(noon.AddSeconds(4), 4000, music);
restart.Reset();
restart.Observe(noon.AddSeconds(8), 8000, music);
restart.Observe(noon.AddSeconds(9), 9000, music);
Check(restart.Today.Background.Count == 6 &&
    restart.Today.Background.Sum(s => s.Duration) == 8000,
    "反复切换伴随、停止和恢复后不接续旧时段");
using (var store = new History(path))
{
    var timeline = new FocusClock(store.Read);
    timeline.Recorded += store.Add;
    timeline.Accompanied += store.AddBackground;
    timeline.Observe(midnight.AddSeconds(-2), 0, music);
    timeline.Observe(midnight.AddSeconds(-1), 1000, music);
    store.Flush();
    timeline.Observe(midnight.AddSeconds(1), 3000, music);
    Check(store.Read(DateOnly.FromDateTime(noon)).Background.Count == 2, "未落盘时连续伴随仍是同一时段");
}
using (var store = new History(path))
{
    var before = store.Read(DateOnly.FromDateTime(noon));
    var after = store.Read(DateOnly.FromDateTime(midnight));
    Check(before.Focus == 5000 && before.Background.Count == 2 && after.Background.Count == 2 &&
          before.Background.All(x => x.Duration == 2000) && after.Background.All(x => x.Duration == 1000),
          "后台时间段跨日拆分，分批落盘并重开后不重复、不丢原专注");
}

var gate = new AudioGate();
for (int ms = 0; ms < 5000; ms += 250)
    CheckSilent(gate.Update(ms, ["music"], ["music"]));
Check(gate.Update(5000, ["music"], ["music"]).SequenceEqual(["music"]) &&
      gate.Update(6250, [], ["music"]).Length == 1 &&
      gate.Update(6500, [], []).Length == 0 &&
      gate.Update(6750, ["music"], ["music"]).Length == 0,
      "持续五秒后确认播放，短暂无声保留，静音立即清空");
static void CheckSilent(string[] apps)
{
    if (apps.Length != 0) throw new Exception("短促提示音被计入");
}

using (var audio = new AudioMonitor())
{
    for (int i = 0; i < 50 && audio.Read().State == "初始化中"; i++) await Task.Delay(100);
    var state = audio.Read();
    Check(state.State is "正常" or "无输出设备" or "部分不可用" or "重试中" &&
          state.Apps.All(app => !app.Contains('\\')), "音频线程可读或明确降级，返回应用组");
    Console.WriteLine("音频检测状态  " + state.State);
}

Check(Standby.Normalize(["MuMuPlayer.exe", "mumu", "MuMuNxMain.exe", "Steam.exe", "CloudMusic.exe"])
          .SequenceEqual(["cloudmusic.exe", "mumu", "steam"]) &&
      Standby.Match(["MuMuNxService.exe", "MuMuUpdater.exe", "steamwebhelper.exe", "qq.exe"], ["mumu","steam"]).Length == 0 &&
      Standby.Match(["MuMuPlayer.exe", "MuMuNxMain.exe", "qq.exe"], ["mumu"]).SequenceEqual(["mumu"]) &&
      Standby.Match(["wechat.exe", "qq.exe"], []).Length == 0, "挂机仅匹配白名单，合并多开并排除辅助进程");
foreach (string invalid in new[] { @"D:\Games\test.exe", "..", "open.exe --test", "MuMuUpdater.exe" })
{
    try { Standby.Normalize([invalid]); throw new Exception("错误接受无效名单"); }
    catch (ArgumentException) { }
}

using (var store = new History(path))
{
    store.SaveAllowlist(["MuMuPlayer.exe","Checks.exe"]);
}
using (var store = new History(path))
{
    var list = store.LoadAllowlist();
    Check(list.SequenceEqual(["checks.exe","mumu"]) &&
          RunningApps.Read(list).Contains("checks.exe"), "重开恢复挂机名单，并识别当前会话中的真实测试进程");
}

var report = new Overview(new Snapshot(0,0,false,false,four.Today.Awake,four.Today.Focus,
    four.Today.Spans.ToArray()) { Background = four.Today.Background.ToArray() });
Check(report.Focus == "03:00:00" && report.Idle == "01:00:00" && report.Awake == "04:00:00" &&
      report.Audio == "04:00:00" && report.StandbyTime == "03:00:00" &&
      report.Rows.Length == 2 && report.Companions.Length == 2 &&
      Overview.Duration(90000000) == "25:00:00", "看板主副分开，多应用并行累计超过一天也不回绕");

Check(AllowlistEditor.Parse("MuMuPlayer.exe\r\n\n MuMuNxMain.exe \nnotepad.exe")
          .SequenceEqual(["mumu","notepad.exe"]) && AllowlistEditor.Parse("  ").Length == 0,
      "看板名单编辑器按行去重，并可清空");

// 首次访问 Bridge 时就必须与后续测试子进程使用相同的独立管道。
Environment.SetEnvironmentVariable("ACTIVITYTRACKER_CHECK", Guid.NewGuid().ToString("N"));
SettingsChecks.Run();
ActivityChecks.Run();

if (args.Length > 0) await Smoke.Run(Path.GetFullPath(args[0]), args.Contains("--ui"));
