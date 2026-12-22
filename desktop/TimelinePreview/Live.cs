using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ActivityTracker;

partial class Review
{
    readonly DispatcherTimer timer = new();
    bool live, closed, ready = true;
    int request;
    string status = "";

    void Connect()
    {
        Title = "ActivityTracker  ·  只读时间轴";
        live = true;
        day = Today;
        period = 0;
        LoadData();
    }

    // 只使用现有报表命令。查询失败时保留同一日期的上次结果，不回退到示例。
    static async Task<Overview?> ReadAsync(Period range)
    {
        try
        {
            var snapshot = await Bridge.Send(ActionId.Report, 5000, range: range);
            return snapshot.Range == range && snapshot.SettingsError == null ? PreviewReport(snapshot) : null;
        }
        catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException
                                   or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    void OnTick(object? sender, EventArgs args)
    {
        if (WindowState == WindowState.Minimized || Overlay.IsVisible) return;
        if (last > Today || (last < Today && followToday))
        {
            day = Today;
            LoadData();
            return;
        }
        Refresh();
    }

    bool followToday;
    Task pending = Task.CompletedTask;
    void Refresh() => pending = RefreshAsync();

    async Task RefreshAsync()
    {
        timer.Stop();
        int current = ++request;
        var latest = await ReadAsync(new(first, last));
        if (closed || current != request) return;
        if (latest != null)
        {
            ready = true;
            report = latest;
            status = latest.Data.SaveFailed ? "只读 · 托盘保存失败" :
                latest.Data.Paused ? "只读 · 已暂停" : "只读 · 正在记录";
        }
        else
        {
            status = ready ? "连接中断 · 显示上次结果" : "未获取报表，请确认桌面版托盘已启动";
        }
        if (!Overlay.IsVisible) Render();
        timer.Interval = TimeSpan.FromSeconds(last == Today && period == 0 ? 5 : 15);
        timer.Start();
    }

    // 整点对齐，晚间、清晨或仅有后台活动时也覆盖完整记录。
    static (long Start, long Span) LiveBounds(Overview model)
    {
        const long hour = 3600000;
        long origin = new DateTimeOffset(model.Range.First.ToDateTime(TimeOnly.MinValue)).ToUnixTimeMilliseconds();
        var bars = model.Rows.Concat(model.Companions).SelectMany(row => row.Spans);
        long earliest = long.MaxValue, latest = long.MinValue;
        foreach (var bar in bars)
        {
            earliest = Math.Min(earliest, bar.Start);
            latest = Math.Max(latest, bar.Start + bar.Duration);
        }
        if (earliest == long.MaxValue) return (origin, 24 * hour);
        long start = origin + (long)Math.Floor((earliest - origin) / (double)hour) * hour;
        return (start, Math.Max(1, (latest - start + hour - 1) / hour) * hour);
    }

    // 周月报表只有合计。按需请求选中的一天，避免为每个应用加载整月时段。
    void SelectDetailDate(Row row, string color)
    {
        var items = new StackPanel();
        foreach (var point in report.Data.Trend.Where(p => p.Day >= first && p.Day <= last).OrderByDescending(p => p.Day))
        {
            string name = point.Day.ToString("yyyy.MM.dd  ddd");
            var button = Btn(T(name, 14, Ink), name, () => _ = ReadDetailAsync(row, color, point.Day, items));
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Padding = new(8, 10, 8, 10);
            items.Children.Add(button);
        }
        if (items.Children.Count == 0) items.Children.Add(T("暂无可查询的日期", 13, Muted));
        Details.Children.Add(new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }

    async Task ReadDetailAsync(Row row, string color, DateOnly date, StackPanel source)
    {
        source.IsEnabled = false;
        var daily = await ReadAsync(new(date, date));
        if (closed || !source.IsVisible) return;
        source.IsEnabled = true;
        var found = daily?.Rows.Concat(daily.Companions).FirstOrDefault(x => x.Key == row.Key && x.Audio == row.Audio);
        ShowDetails(found ?? row with { Duration = 0, Spans = [] }, color, date, row, daily == null);
    }
}
