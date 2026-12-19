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

if (args.Length > 0) await Smoke.Run(Path.GetFullPath(args[0]), args.Contains("--ui"));
