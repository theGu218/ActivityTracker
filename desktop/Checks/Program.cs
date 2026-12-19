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
