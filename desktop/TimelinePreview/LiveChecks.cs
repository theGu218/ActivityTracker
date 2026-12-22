using System.Windows;
using System.Windows.Controls;

namespace ActivityTracker;

partial class Review
{
    // 在独立的管道中模拟与现有托盘相同的单日和多日报表，不连接用户实例。
    async Task VerifyLiveAsync(string output)
    {
        Require(Bridge.CheckId != Guid.Empty, "验证实例必须隔离");
        using var stop = new CancellationTokenSource();
        var calls = new List<ActionId>();
        var today = Today;
        const string customName = "我的音乐与播客播放器（课程练习）";
        long origin = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue)).ToUnixTimeMilliseconds();
        var daily = new Snapshot(1, 0, true, false, 120000, 60000,
            [new("excel.exe", origin + 30000, 60000, true)])
        {
            Range = new(today, today),
            Background = [new("spotify.exe", origin + 86_340_000, 60000, true)],
            Display = new()
            {
                Labels = new()
                {
                    ["excel.exe"] = new("", "课程"),
                    ["spotify.exe"] = new(customName, "娱乐")
                }
            }
        };
        foreach (string key in Badges.Keys)
            Require(Logo(key) is not null, "创建应用图标 " + key);
        var unknown = PreviewReport(daily with { Spans = [new("sample-app.exe", origin, 60000, true)] });
        Require(unknown.Rows.Single().App == "sample-app" && Logo("sample-app.exe") is Border,
            "未知应用保留原名和通用图标");
        bool error = false;
        Snapshot Respond(ActionId action, string[]? names, Period? range, DisplayOptions? display)
        {
            calls.Add(action);
            if (error || range == null) return daily with { SettingsError = "模拟中断" };
            if (range == daily.Range) return daily;
            if (range.First == range.Last) return new Snapshot(1, 0, false, false, 0, 0, []) { Range = range };
            return daily with
            {
                Range = range, Spans = [], Background = [],
                Trend = [new(range.Last, 60000)],
                Totals = [new("excel.exe", 60000, 0, 0), new("spotify.exe", 0, 60000, 0)]
            };
        }
        var server = Bridge.Serve(Respond, stop.Token);
        try
        {
            Width = 1160; Height = 830; dark = false;
            Connect();
            await pending;
            Require(ready && report.Data.Paused && report.Focus == "00:01:00", "读取暂停中的报表");
            Require(report.Rows.Single() is { Key: "excel.exe", App: "Excel", Category: "课程" },
                "只改分类时仍显示应用名称");
            Require(report.Companions.Single().App == customName, "后台应用保留自定义名称");
            Require(start == origin && span == 86400000, "清晨与深夜跨全天");
            Require(Density.Cells(report.Companions.Single().Spans, start, start + span, Cells).Sum(c => c.Used) == 60000,
                "末格覆盖最后一分钟");
            SaveImage(output, "live-isolated");
            SetZoom(2);
            error = true;
            await RefreshAsync();
            Require(status.Contains("上次结果") && zoom == 2 && report.Data.Focus == 60000, "同日保留上次报表");
            Move(-1);
            await pending;
            Require(!ready && report.IsEmpty, "换日后不显示旧数据");
            error = false;
            await RefreshAsync();
            Require(ready && report.IsEmpty, "空白日期");
            Move(-1);
            var older = pending;
            day = today;
            LoadData();
            await Task.WhenAll(older, pending);
            Require(ready && report.Range == daily.Range && zoom == 0, "快速切换日期只呈现最后一次查询");

            period = 2;
            day = today.AddDays(-today.Day);
            LoadData();
            await pending;
            Require(ready && !report.Single && report.Rows.Single().Spans.Length == 0, "多日只取汇总");
            var row = report.Rows.Single();
            Require(row.App == "Excel", "多日排行显示相同名称");
            ShowDetails(row, Accent);
            Root.UpdateLayout();
            var source = (StackPanel)Details.Children.OfType<ScrollViewer>().Single().Content;
            Require(source.Children.Count == 1, "有记录日期列表");
            await ReadDetailAsync(row, Accent, last, source);
            Require(source.IsVisible == false, "显示选中日期的明细");
            Require(calls.Count >= 8 && calls.All(x => x == ActionId.Report), "只能请求报表");
        }
        finally
        {
            timer.Stop();
            stop.Cancel();
            await server;
        }
    }
}
