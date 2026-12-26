using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace ActivityTracker;

public sealed partial class History
{
    // 只按完整标识匹配。首次加载旧设置时保留用户明确配置的分组和挂机规则。
    private static readonly string[] SystemApps =
    [
        "explorer.exe", "shellhost.exe", "shellexperiencehost.exe", "searchhost.exe",
        "searchapp.exe", "startmenuexperiencehost.exe", "textinputhost.exe",
        "asmonitorcontrol.exe", "screentest.exe", "photolaunch.exe", "tuckdock.exe",
        "activitytracker.exe", "activitytracker.panel.exe", "timelinepreview.exe"
    ];

    private DisplayOptions ApplyDefaults(DisplayOptions options)
    {
        if (options.HiddenApps != null) return options;
        var configured = LoadAllowlist().Concat(options.Aliases.Keys).Concat(options.Aliases.Values).ToHashSet();
        // 旧版已将内置名单并入 Excluded。以前已恢复显示的项目继续显示。
        // 更早版本未应用过默认项，已有排除均为用户指定，不能改成隐藏。
        var candidates = SystemApps.Except(configured);
        var hidden = options.AppliedSystemDefaults
            ? candidates.Intersect(options.Excluded).ToArray()
            : candidates.Except(options.Excluded).ToArray();
        return options with
        {
            HiddenApps = hidden,
            Excluded = options.Excluded.Except(hidden).ToArray()
        };
    }

    public DisplayOptions LoadDisplay()
    {
        using var cmd = Command("SELECT value FROM settings WHERE key='display'");
        if (cmd.ExecuteScalar() is string text)
        {
            try
            {
                var saved = JsonSerializer.Deserialize<DisplayOptions>(text);
                if (saved?.Valid() == true) return ApplyDefaults(saved);
            }
            catch (JsonException) { /* 异常配置回到默认布局，不影响计时 */ }
        }
        return ApplyDefaults(new());
    }

    public string[] Catalog()
    {
        using var cmd = Command("SELECT DISTINCT app FROM usage ORDER BY app");
        using var reader = cmd.ExecuteReader();
        var keys = new HashSet<string>();
        while (reader.Read()) keys.Add(reader.GetString(0));
        foreach (var day in pending.Values)
        {
            foreach (var span in day.Spans) keys.Add(span.App);
            foreach (var span in day.Background) keys.Add(span.App);
        }
        return keys.ToArray();
    }

    public void SavePreferences(DisplayOptions display, string[] allowed)
    {
        Flush();
        using var tx = db.BeginTransaction();
        if (display.Shortens(LoadDisplay().KeepDays))
        {
            var cutoff = DateOnly.FromDateTime(DateTime.Today).AddDays(1 - display.KeepDays);
            if (display.Confirmation != ReadImpact(cutoff))
                throw new ArgumentException("清理范围已变化，请重新确认。");
            Prune(cutoff);
        }
        SaveDisplay(display with { StandbyKeys = null, Confirmation = null });
        SaveAllowlist(allowed);
        tx.Commit();
    }

    public void SaveDisplay(DisplayOptions display) => Execute("""
        INSERT INTO settings(key,value) VALUES('display',@p0)
        ON CONFLICT(key) DO UPDATE SET value=excluded.value
        """, JsonSerializer.Serialize(display));

    // 单天提供精确时段，多天只回传按应用和按天的汇总，避免将全部历史加载进后台。
    public Snapshot Report(Snapshot snapshot, Period range, Day today)
    {
        if (range.First == DateOnly.MinValue)
        {
            using var first = Command("SELECT MIN(day) FROM daily");
            var start = first.ExecuteScalar() is string day ? DateOnly.ParseExact(day, "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture) : range.Last;
            foreach (var date in pending.Keys) if (date < start) start = date;
            range = new(start, range.Last);
        }

        // 隐藏是显示偏好。所有已记录的前台时段均计入总计、趋势和占比。
        bool single = range.First == range.Last;
        var from = single && range.Last.DayNumber >= 6 ? range.Last.AddDays(-6) : range.First;
        Dictionary<DateOnly, long> points = [];
        long awake = 0;
        using var series = Command("""
            SELECT d.day, d.awake, COALESCE(SUM(u.focus),0)
            FROM daily d LEFT JOIN usage u ON d.day=u.day
            WHERE d.day BETWEEN @p0 AND @p1 GROUP BY d.day ORDER BY d.day
            """, from, range.Last);
        using (var reader = series.ExecuteReader())
            while (reader.Read())
            {
                var date = DateOnly.ParseExact(reader.GetString(0), "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture);
                points[date] = reader.GetInt64(2);
                if (date >= range.First) awake += reader.GetInt64(1);
            }
        foreach (var (date, delta) in pending)
        {
            if (date < from || date > range.Last) continue;
            points[date] = points.GetValueOrDefault(date) + delta.Focus;
            if (date >= range.First) awake += delta.Awake;
        }
        var trend = points.OrderBy(p => p.Key).Select(p => new DailyFocus(p.Key, p.Value)).ToArray();
        if (single)
        {
            var day = today.Date == range.First ? today : Read(range.First);
            return snapshot with { Range = range, Trend = trend, Awake = day.Awake, Focus = day.Focus,
                Spans = day.Spans.ToArray(), Background = day.Background.ToArray() };
        }

        // 多日总量用于排行，资格按每一天判断。未落盘的尾段可能和库中上一段连续。
        HashSet<string> qualified = [];
        using var continuous = Command("""
            SELECT DISTINCT app FROM segments WHERE day BETWEEN @p0 AND @p1 AND duration >= @p2
            """, range.First, range.Last, UsageThreshold.Continuous);
        using (var reader = continuous.ExecuteReader())
            while (reader.Read()) qualified.Add(reader.GetString(0));
        Dictionary<string, AppTotal> apps = [];
        using var totals = Command("""
            SELECT app,SUM(focus),SUM(audio),SUM(standby),MAX(focus) FROM usage
            WHERE day BETWEEN @p0 AND @p1 GROUP BY app
            """, range.First, range.Last);
        using (var reader = totals.ExecuteReader())
            while (reader.Read())
            {
                var app = reader.GetString(0);
                if (reader.GetInt64(4) >= UsageThreshold.Daily) qualified.Add(app);
                Add(app, reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3));
            }
        void Add(string app, long focus, long audio, long standby)
        {
            var row = apps.GetValueOrDefault(app) ?? new(app, 0, 0, 0);
            apps[app] = new(app, row.Focus + focus, row.Audio + audio, row.Standby + standby);
        }
        foreach (var (date, delta) in pending)
        {
            if (date < range.First || date > range.Last) continue;
            if (delta.Spans.Count > 0)
            {
                var day = date == today.Date ? today : Read(date);
                foreach (var group in day.Spans.GroupBy(s => s.App))
                    if (UsageThreshold.Qualifies(group.Sum(s => s.Duration), group.Max(s => s.Duration)))
                        qualified.Add(group.Key);
            }
            foreach (var span in delta.Spans) Add(span.App, span.Duration, 0, 0);
            foreach (var span in delta.Background)
                Add(span.App, 0, span.Audio ? span.Duration : 0, span.Audio ? 0 : span.Duration);
        }
        return snapshot with { Range = range, Trend = trend, Awake = awake,
            Focus = apps.Values.Sum(x => x.Focus), Spans = [], Background = [],
            Totals = apps.Values.Select(x => x with { ShortOnly = x.Focus > 0 && !qualified.Contains(x.Key) }).ToArray() };
    }
}
