namespace ActivityTracker;

public record Bar(long Start, long Duration);
public record Row(string Key, string App, string Category, long Duration, Bar[] Spans, bool? Audio = null);
public record CategoryTotal(string Name, long Duration);

public sealed class Overview
{
    public Snapshot Data { get; }
    public Period Range { get; }
    public bool Single => Range.First == Range.Last;
    public string Focus => Duration(Data.Focus);
    public string Awake => Duration(Data.Awake);
    public string Idle => Duration(Math.Max(0, Data.Awake - Data.Focus));
    public string Audio => Duration(Companions.Where(x => x.Audio == true).Sum(x => x.Duration));
    public string StandbyTime => Duration(Companions.Where(x => x.Audio == false).Sum(x => x.Duration));
    public bool IsEmpty => Rows.Length + Companions.Length == 0;
    public Row[] Rows { get; }
    internal Row[] ClockRows { get; }
    internal long HiddenFocus { get; }
    internal Row[] Brief { get; }
    internal Row[] SummaryRows { get; }
    public Row[] Companions { get; }
    public CategoryTotal[] Categories { get; }
    internal CategoryTotal[] ChartCategories { get; }
    public double Ratio => Data.Awake == 0 ? 0 : Math.Clamp((double)Data.Focus / Data.Awake, 0, 1);

    public Overview(Snapshot snapshot)
    {
        Data = snapshot;
        var today = DateOnly.FromDateTime(DateTime.Today);
        Range = snapshot.Range ?? new(today, today);
        var hidden = (snapshot.Display.HiddenApps ?? []).ToHashSet();
        List<Row> focus = [], background = [];
        List<Bar> hiddenSpans = [];
        long hiddenFocus = 0;
        void Add(string key, long duration, Bar[] spans, bool? audio)
        {
            if (duration <= 0) return;
            if (hidden.Contains(key))
            {
                if (audio == null)
                {
                    hiddenFocus += duration;
                    hiddenSpans.AddRange(spans);
                }
                return;
            }
            var label = Describe(key, snapshot.Display);
            var row = new Row(key, label.Name, label.Category, duration, spans, audio);
            (audio.HasValue ? background : focus).Add(row);
        }
        foreach (var group in snapshot.Spans.GroupBy(s => s.App))
            Add(group.Key, group.Sum(s => s.Duration), group.Select(s => new Bar(s.Start,s.Duration)).ToArray(), null);
        foreach (var group in snapshot.Background.GroupBy(s => (s.App, s.Audio)))
            Add(group.Key.App, group.Sum(s => s.Duration), group.Select(s => new Bar(s.Start,s.Duration)).ToArray(), group.Key.Audio);
        foreach (var app in snapshot.Totals)
        {
            Add(app.Key, app.Focus, [], null);
            Add(app.Key, app.Audio, [], true);
            Add(app.Key, app.Standby, [], false);
        }
        Rows = focus.OrderByDescending(x => x.Duration).ToArray();
        var shortKeys = snapshot.Totals.Where(a => a.ShortOnly).Select(a => a.Key).ToHashSet();
        Brief = Rows.Where(r => r.Spans.Length > 0
            ? !UsageThreshold.Qualifies(r.Duration, r.Spans.Max(s => s.Duration))
            : shortKeys.Contains(r.Key)).ToArray();
        SummaryRows = Brief.Length == 0 ? Rows : [
            .. Rows.Except(Brief),
            new Row("", "其他短时使用", "其他", Brief.Sum(r => r.Duration),
                Brief.SelectMany(r => r.Spans).OrderBy(s => s.Start).ToArray())
        ];
        Companions = background.OrderByDescending(x => x.Duration).ToArray();
        // 表盘和分类合计包含隐藏时长，但不暴露各个隐藏应用的名称。
        HiddenFocus = hiddenFocus;
        ClockRows = HiddenFocus == 0 ? Rows : [.. Rows,
            new Row("", "已隐藏应用", "已隐藏应用", HiddenFocus,
                hiddenSpans.OrderBy(s => s.Start).ToArray())];
        Categories = ClockRows.GroupBy(x => x.Category).Select(g => new CategoryTotal(g.Key, g.Sum(x => x.Duration)))
            .OrderByDescending(x => x.Duration).ToArray();
        ChartCategories = Categories.Length <= 4 ? Categories :
            [.. Categories.Take(3), new("其余分类", Categories.Skip(3).Sum(c => c.Duration))];
    }

    internal int ChartCategoryIndex(string category) =>
        Math.Min(3, Array.FindIndex(Categories, c => c.Name == category));

    // 汇总仍用毫秒。只在展示应用时省略秒，实时数字和原始时段保留秒。
    internal static string Minutes(long ms)
    {
        if (ms <= 0) return "—";
        long minutes = ms / 60000;
        if (minutes == 0) return "＜1 分钟";
        if (minutes < 60) return $"{minutes} 分钟";
        return minutes % 60 == 0 ? $"{minutes / 60} 小时" : $"{minutes / 60} 小时 {minutes % 60} 分钟";
    }

    public static string Duration(long ms) => $"{ms / 3600000:00}:{ms / 60000 % 60:00}:{ms / 1000 % 60:00}";

    public static AppLabel Describe(string key, DisplayOptions options)
    {
        var label = options.Labels.GetValueOrDefault(key);
        string name = key switch
        {
            "code.exe" => "Visual Studio Code", "chrome.exe" => "Google Chrome",
            "msedge.exe" => "Microsoft Edge", "cloudmusic.exe" => "网易云音乐",
            "explorer.exe" => "文件资源管理器", "wechat" => "微信", "qq" => "QQ",
            "steam" => "Steam", "mumu" => "MuMu 模拟器", "notepad.exe" => "记事本",
            "activitytracker.panel.exe" => "ActivityTracker", "firefox.exe" => "Firefox",
            "pycharm64.exe" => "PyCharm", "qqmusic.exe" => "QQ 音乐",
            _ => AppBadges.FriendlyName(key) ?? (key.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? key[..^4] : key)
        };
        string category = key switch
        {
            "code.exe" or "devenv.exe" or "pycharm64.exe" or "idea64.exe" => "开发",
            "chrome.exe" or "msedge.exe" or "firefox.exe" or "brave.exe" => "浏览器",
            "wechat" or "qq" or "weixin.exe" or "kook.exe" => "社交",
            "cloudmusic.exe" or "qqmusic.exe" or "spotify.exe" or "vlc.exe" => "娱乐",
            "steam" or "mumu" or "genshinimpact.exe" or "taptap.exe" => "游戏",
            "notepad.exe" or "winword.exe" or "excel.exe" or "powerpnt.exe" or "wps.exe" => "办公",
            _ => "其他"
        };
        return new(string.IsNullOrWhiteSpace(label?.Name) ? name : label.Name,
            string.IsNullOrWhiteSpace(label?.Category) ? category : label.Category);
    }
}
