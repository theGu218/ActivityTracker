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
        CheckChartCategories();
        CheckLegacySettings();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var yesterday = today.AddDays(-1);
        using var store = new History(":memory:");
        var display = store.LoadDisplay();
        var rules = new AppRules(display, []);
        var start = DateTime.Today.AddHours(9);
        var clock = new FocusClock();
        bool ticking = true;
        for (int i = 0; i <= 5; i++)
        {
            clock.Observe(start.AddSeconds(i), i * 1000, rules.Apply(new("activitytracker.panel.exe", 0)));
            ticking &= clock.Today.Focus == i * 1000 && clock.Today.Awake == i * 1000;
        }
        Check(ticking,
            "看板在前台时，前台和总计每秒递增");
        var explorer = new FocusClock();
        for (int i = 0; i <= 5; i++)
            explorer.Observe(start.AddSeconds(i), i * 1000, rules.Apply(new("explorer.exe", 179000 + i * 1000)));
        Check(explorer.Today.Focus == 1000 && explorer.Today.Awake == 5000,
            "系统工具按正常闲置阈值计时");
        var manual = new AppRules(display with { Excluded = ["other.exe"] }, []);
        Check(manual.Apply(new("other.exe", 0, ["other.exe"], ["other.exe"])) is
            { Excluded: true, Audio.Length: 0, Standby.Length: 0 }, "手动排除仍然不计入两本账");
        var input = new Snapshot(0, 0, false, false, 0, 0, []) { Display = display };
        store.Add(yesterday, 40000, new("explorer.exe", 0, 40000, true));
        store.Add(yesterday, 15000, new("other.exe", 40000, 10000, true));
        store.Flush();
        store.Add(today, 8000, new("searchhost.exe", 0, 8000, true));
        store.Add(today, 20000, new("other.exe", 8000, 20000, true));
        var day = store.Read(today);
        var single = store.Report(input, new(today, today), day);
        var both = store.Report(input, new(yesterday, today), day);
        var daily = new Overview(single);
        var combined = new Overview(both);
        Check(single.Focus == 28000 && single.Awake == 28000 && daily.Rows.Single().Key == "other.exe" &&
            daily.Brief.Single().Key == "other.exe" && both.Focus == 78000 && both.Awake == 83000 &&
            combined.Rows.Single().Key == "other.exe" && both.Trend.Sum(x => x.Focus) == both.Focus &&
            combined.Categories.Sum(x => x.Duration) == both.Focus,
            "系统时段计入单日、多日、分类和趋势，不出现在排行或短时分组");
    }

    static void CheckChartCategories()
    {
        var sample = new Snapshot(0, 0, false, false, 180000, 180000, [])
        {
            Display = new() { HiddenApps = ["explorer.exe"] },
            Totals = [new("code.exe", 60000, 0, 0), new("chrome.exe", 50000, 0, 0),
                new("qq", 40000, 0, 0), new("explorer.exe", 30000, 0, 0)]
        };
        var four = new Overview(sample);
        Check(four.ChartCategories.Length == 4 && four.ChartCategories[3].Name == "已隐藏应用",
            "恰好四类不折叠，隐藏用时保留");
        var five = new Overview(sample with { Awake = 190000, Focus = 190000,
            Totals = [.. sample.Totals, new AppTotal("notepad.exe", 10000, 0, 0) { ShortOnly = true }] });
        Check(five.ChartCategories.Length == 4 && five.ChartCategories[3] == new CategoryTotal("其余分类", 40000) &&
            five.ChartCategories.Sum(c => c.Duration) == five.Data.Focus &&
            five.ChartCategoryIndex("办公") == 3 && five.ChartCategoryIndex("已隐藏应用") == 3,
            "两张分类图合并第四类及以后，颜色一致并计入短时用时");
    }

    static void CheckLegacySettings()
    {
        using var store = new History(":memory:");
        var old = new DisplayOptions { AppliedSystemDefaults = true,
            Excluded = ["activitytracker.panel.exe", "explorer.exe", "private.exe"] };
        store.SaveDisplay(old);
        var converted = store.LoadDisplay();
        Check(converted.HiddenApps?.Contains("activitytracker.panel.exe") == true &&
            !converted.HiddenApps.Contains("searchhost.exe") && converted.Excluded.SequenceEqual(["private.exe"]),
            "旧版内置排除转隐藏，保留已恢复显示的项目和手动排除");
        var manual = converted with { HiddenApps = [], Excluded = ["activitytracker.panel.exe", "private.exe"] };
        store.SavePreferences(manual, []);
        var reloaded = store.LoadDisplay();
        Check(reloaded.HiddenApps is { Length: 0 } &&
            new AppRules(reloaded, []).Apply(new("activitytracker.panel.exe", 0)).Excluded &&
            !(reloaded with { HiddenApps = ["private.exe"] }).Valid(),
            "用户重新手动排除看板后重开仍生效，不允许隐藏与排除重叠");
        store.SaveDisplay(new DisplayOptions { Excluded = ["explorer.exe"] });
        var legacy = store.LoadDisplay();
        Check(legacy.Excluded.Contains("explorer.exe") && !legacy.HiddenApps!.Contains("explorer.exe"),
            "无自动排除标记的旧设置保留手动排除");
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
