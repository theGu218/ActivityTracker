using ActivityTracker;

internal static class SettingsChecks
{
    private static void Require(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("通过  " + name);
    }

    public static void Run()
    {
        var options = new DisplayOptions
        {
            Layout = 2, Style = 1, Hue = 6, Interval = 5, IdleMinutes = 1, ExemptAudio = false,
            Aliases = new() { ["player.exe"] = "game.exe" }, Excluded = ["wechat"],
            Labels = new() { ["game.exe"] = new("=1+2", "游戏") }
        };
        Require(System.Text.Json.JsonSerializer.Deserialize<DisplayOptions>("{}")?.Style == 0 &&
            !(options with { Style = 2 }).Valid() && !(options with { Style = -1 }).Valid(),
            "旧设置默认暖纸，拒绝未知风格");
        var rules = new AppRules(options, ["game.exe"]);
        CheckGroupedAudio(rules);
        using (var isolated = new History(":memory:"))
        {
            isolated.SaveDisplay(options with { Style = 7, KeepDays = 30 });
            var recovered = isolated.LoadDisplay();
            Require(recovered is { Style: 0, Theme: 0, Hue: 6, Layout: 2, KeepDays: 30, Interval: 5 } &&
                new AppRules(recovered, []).Apply(new("wechat", 0)).Excluded &&
                recovered.Aliases["player.exe"] == "game.exe", "外观编号异常时仍保留排除、分组和保留期限");
            isolated.SaveDisplay(options with { KeepDays = -1 });
            try { isolated.LoadDisplay(); throw new Exception("隐私设置异常时不应静默恢复默认值"); }
            catch (InvalidDataException) { }
        }
        Require(options.Valid() && !(options with { Aliases = new() { ["game.exe"] = "game.exe" } }).Valid(),
            "禁止递归进程组");
        var clock = new FocusClock();
        clock.Configure(options);
        var time = DateTime.Today.AddHours(12);
        var privateSample = rules.Apply(new("wechat", 0, ["wechat", "player.exe"], ["game.exe"]));
        var music = rules.Apply(new("player.exe", 59000, ["game.exe"], ["game.exe"]));
        clock.Observe(time, 0, privateSample);
        clock.Observe(time.AddSeconds(5), 5000, music);
        Require(clock.Today.Awake == 0 && clock.Today.Focus == 0 &&
            clock.Today.Background.Single() is { App: "game.exe", Duration: 5000, Audio: true },
            "排除应用既不计专注也不计闲置，其他后台应用分组合并");
        clock.Observe(time.AddSeconds(10), 10000, music with { IdleMs = 64000 });
        Require(clock.Today.Awake == 5000 && clock.Today.Focus == 1000 &&
            clock.Today.Spans.Single().App == "game.exe", "五秒采样中越过一分钟阈值，关闭发声豁免");
        clock.Observe(time.AddMinutes(9), 540000, default);
        Require(clock.Today.Awake == 5000, "慢采样仍跳过休眠间隔");

        string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"at-settings-{Guid.NewGuid():N}")).FullName;
        var source = Path.Combine(dir, "test.db");
        var backup = Path.Combine(dir, "backup.db");
        var csv = Path.Combine(dir, "test.csv");
        var today = DateOnly.FromDateTime(time);
        var old = today.AddDays(-30);
        var retained = today.AddDays(-29);
        using (var history = new History(source))
        {
            foreach (var date in new[] { old, retained })
            {
                history.Add(date, 1000, new("game.exe", 10, 1000, true));
                history.AddBackground(date, new("music.exe", 10, 900, true));
            }
            var impact = history.Inspect(30, today);
            Require(impact.Count == 1 && impact.First == old && history.Read(old).Focus == 1000,
                "查看影响不删除数据，保留天数包含今天");
            var shorter = options with { KeepDays = 30 };
            try { history.SavePreferences(shorter, []); throw new Exception("未确认即删除"); }
            catch (ArgumentException) { }
            Require(history.Read(old).Focus == 1000 && history.LoadDisplay().KeepDays == 0, "未确认拒绝缩短期限");
            history.SavePreferences(options, ["game.exe"]);
            Require(history.LoadDisplay() is { Style: 1, Hue: 6 }, "墨夜与强调色保存后独立恢复");
            Archive.Write(source, backup, null, options);
            Archive.Write(source, csv, DateOnly.MinValue, options);
            try { Archive.Write(source, backup, null, options); throw new Exception("覆盖已有备份"); }
            catch (IOException) { }
            history.Add(old.AddDays(-1), 1000, null);
            try { history.SavePreferences(shorter with { Confirmation = impact }, []); throw new Exception("接受过期确认"); }
            catch (ArgumentException) { }
            history.SavePreferences(shorter with { Confirmation = history.Inspect(30, today) }, ["game.exe"]);
            Require(history.Read(old).Awake == 0 && history.Read(old).Background.Count == 0 &&
                    history.Read(retained).Focus == 1000 && history.LoadDisplay().Confirmation == null,
                "确认后只清理过期记录，不持久化确认凭据");
            history.Maintain(30, today.AddDays(1));
            Require(history.Catalog().Length == 0 && history.LoadDisplay().Hue == 6, "次日按期清理，保留偏好");
        }
        using (var copy = new History(backup))
            Require(copy.Read(old).Focus == 1000 && copy.Read(old).Background.Count == 1 &&
                copy.LoadAllowlist().Single() == "game.exe" && copy.LoadDisplay().Interval == 5,
                "备份可独立打开并保留主副账本和设置");
        Require(File.ReadAllText(csv).Contains("'=1+2") && File.ReadAllLines(csv).Length == 5,
            "导出 CSV 数据行数正确并转义公式");

        var link = new StartupLink(dir);
        link.Apply(true, true);
        Require(link.Read() == new StartupLink.State(true, true), "隔离目录创建静默启动快捷方式");
        var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        object shortcut = ((dynamic)shell).CreateShortcut(Path.Combine(dir, "ActivityTracker.Desktop.lnk"));
        try
        {
            ((dynamic)shortcut).TargetPath = Path.Combine(dir, "old-version.exe");
            ((dynamic)shortcut).Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.ReleaseComObject(shortcut);
            System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
        }
        Require(link.Read() is { Enabled: false, Stale: true, Hidden: true }, "不能将目标已失效的快捷方式显示为正常启用");
        link.Apply(true, true);
        Require(link.Read() == new StartupLink.State(true, true), "修复后仍然静默启动");
        link.Apply(true, false);
        Require(link.Read() == new StartupLink.State(true, false), "快捷方式可切换到展示看板");
        link.Apply(false, false);
        Require(!link.Read().Enabled, "仅移除测试目录中的专用快捷方式");
    }

    private static void CheckGroupedAudio(AppRules rules)
    {
        var frame = new AudioFrame(rules);
        var clock = new FocusClock();
        var start = DateTime.Today.AddHours(8);
        for (int ms = 0; ms <= 30000; ms += 250)
        {
            var app = ms % 6000 < 3000 ? "player.exe" : "game.exe";
            frame.Add(app, true);
            frame.Add("wechat", true);
            var audio = frame.Finish(ms);
            if (ms % 1000 == 0)
                clock.Observe(start.AddMilliseconds(ms), ms, rules.Apply(new("code.exe", 0, audio)));
        }
        Require(clock.Today.Background.SingleOrDefault() is { App: "game.exe", Audio: true, Duration: 25000 },
            "同组进程每三秒接力播放半分钟只扣一次五秒确认期，排除应用无记录");
        Require(frame.Finish(30250).Length == 0, "自定义组全部静音立即停止");
        var separate = new AudioFrame(new AppRules(new(), []));
        for (int ms = 0; ms < 12000; ms += 250)
        {
            separate.Add(ms % 6000 < 3000 ? "player.exe" : "game.exe", true);
            if (separate.Finish(ms).Length != 0) throw new Exception("未分组的声音不能接力");
        }
    }
}
