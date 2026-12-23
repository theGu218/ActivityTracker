using ActivityTracker;

internal static class ActivityChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("通过  " + message);
    }

    internal static void Run()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var yesterday = today.AddDays(-1);
        using var store = new History(":memory:");
        var display = store.LoadDisplay();
        var rules = new AppRules(display, []);
        Check(rules.Apply(new("explorer.exe", 0)).Excluded &&
            rules.Apply(new("activitytracker.panel.exe", 0)).Excluded &&
            !rules.Apply(new("other.exe", 0)).Excluded, "默认排除系统程序和自身，普通应用不受影响");
        var input = new Snapshot(0, 0, false, false, 0, 0, []) { Display = display };
        store.Add(yesterday, 40000, new("explorer.exe", 0, 40000, true));
        store.Add(yesterday, 15000, new("other.exe", 40000, 10000, true));
        store.Flush();
        store.Add(today, 8000, new("searchhost.exe", 0, 8000, true));
        store.Add(today, 20000, new("other.exe", 8000, 20000, true));
        var day = store.Read(today);
        var single = store.Report(input, new(today, today), day);
        var both = store.Report(input, new(yesterday, today), day);
        Check(single.Focus == 20000 && single.Awake == 20000 && single.Spans.Single().App == "other.exe" &&
            both.Focus == 30000 && both.Awake == 35000 && both.Totals.Single().Key == "other.exe" &&
            both.Trend.Sum(x => x.Focus) == both.Focus, "已存和待保存的系统时段同步扣除，趋势与汇总一致");
        store.SaveDisplay(display with { Excluded = display.Excluded.Where(k => k != "explorer.exe").ToArray() });
        var restored = store.LoadDisplay();
        Check(!restored.Excluded.Contains("explorer.exe") && store.Read(yesterday).Focus == 50000 &&
            store.Report(input with { Display = restored }, new(yesterday, yesterday), day).Focus == 50000,
            "恢复统计的选择能保存，历史原始记录仍在");
    }
}
