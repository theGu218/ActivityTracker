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
        Check(Overview.Minutes(0) == "—" && Overview.Minutes(1) == "＜1 分钟" &&
            Overview.Minutes(59999) == "＜1 分钟" && Overview.Minutes(60000) == "1 分钟" &&
            Overview.Minutes(3_025_000) == "50 分钟" && Overview.Minutes(545000) == "9 分钟" &&
            Overview.Minutes(5143000) == "1 小时 25 分钟" && Overview.Minutes(90000000) == "25 小时",
            "分钟显示不四舍五入，小时不回绕，零和不足一分钟分开");
        CheckThresholds();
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

    static void CheckThresholds()
    {
        var date = DateOnly.FromDateTime(DateTime.Today);
        long start = new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds();
        var spans = Enumerable.Range(0, 10).Select(i => new FocusSpan("qq", start + i * 60000, 20000, true)).ToArray();
        Snapshot Input(FocusSpan[] items) => new(0, 0, false, false, items.Sum(s => s.Duration),
            items.Sum(s => s.Duration), items) { Range = new(date, date) };
        var before = new Overview(Input(spans[..8]));
        var after = new Overview(Input(spans[..9]));
        var ten = new Overview(Input(spans));
        Check(before.Brief.Single().Duration == 160000 && before.Data.Focus == 160000 &&
            after.Brief.Length == 0 && after.Rows.Single().Spans.Length == 9 &&
            ten.Rows.Single().Duration == 200000 && ten.Rows.Single().Spans.Last().Start == spans.Last().Start,
            "第九次 20 秒达到门槛，前八段原位显示，第十次继续累计");
        var boundary = new Overview(Input([new("a.exe", start, 29999, true),
            new("b.exe", start + 30000, 30000, true), new("b.exe", start + 80000, 1, true)]));
        Check(boundary.Brief.Single().Key == "a.exe" && boundary.Rows.Single(r => r.Key == "b.exe").Duration == 30001,
            "单段按毫秒判断，恰好 30 秒达标且保留短段");

        using var store = new History(":memory:");
        var prior = date.AddDays(-1);
        foreach (var s in spans[..5]) store.Add(prior, s.Duration, s with { Start = s.Start - 86400000 });
        foreach (var s in spans[..5]) store.Add(date, s.Duration, s);
        store.Add(date, 15000, new("test.exe", start + 600000, 15000, true));
        store.Flush();
        store.Add(date, 15000, new("test.exe", start + 615000, 15000, false));
        var range = new Period(prior, date);
        Overview Both() => new(store.Report(Input([]), range, store.Read(date)));
        Check(Both().Brief.Single().Key == "qq", "不同日期不拼门槛，落盘前后同一次使用合并判断");
        var json = System.Text.Json.JsonSerializer.Serialize(Both().Data);
        var decoded = System.Text.Json.JsonSerializer.Deserialize<Snapshot>(json)!;
        Check(new Overview(decoded).Brief.Single().Key == "qq", "短时标记随多日报表传递");
        store.Flush();
        Check(Both().Brief.Single().Key == "qq", "多日报表落盘后结果相同");
    }
}
