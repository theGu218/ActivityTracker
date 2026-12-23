using System.Windows;
using System.Windows.Controls;

namespace ActivityTracker;

static partial class Program
{
    static async Task VerifyDashboard(string output)
    {
        using var stop = new CancellationTokenSource();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var sample = Samples.Load(today, today).Data;
        var options = sample.Display with { Theme = 1 };
        bool paused = false;
        int counterReads = 0;
        var week = today.AddDays(-((int)today.DayOfWeek + 6) % 7);
        var month = new DateOnly(today.Year, today.Month, 1);
        Snapshot Respond(ActionId action, string[]? names, Period? range, DisplayOptions? display)
        {
            if (action != ActionId.Report && action != ActionId.Pause && action != ActionId.Resume &&
                action != ActionId.SetDisplay)
            {
                counterReads++;
                long advance = paused ? 0 : counterReads * 1000;
                return new Snapshot(1, 1, paused, false, sample.Awake + advance, sample.Focus + advance, []);
            }
            if (action == ActionId.SetDisplay) options = display!;
            if (action is ActionId.Pause or ActionId.Resume) paused = action == ActionId.Pause;
            if (range?.First == DateOnly.MinValue) range = new(today.AddDays(-40), today);
            var day = sample with { Display = options, Paused = paused, Range = range };
            if (range == null || range.First == today) return day;
            if (range.First == range.Last) return day with { Awake = 0, Focus = 0, Spans = [], Background = [] };
            return day with
            {
                Spans = [], Background = [], Trend = [new(today, day.Focus)],
                Totals = [new("code.exe", day.Focus, 0, 0)]
            };
        }
        var server = Bridge.Serve(Respond, stop.Token);
        var view = new Dashboard
        {
            ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -31000, Top = -31000
        };
        Button FirstRow() => (Button)((Border)view.Rows.Children[0]).Child;
        void Save(string file) => Capture(view, output, file);
        try
        {
            view.Show();
            await Until(() => view.Rows.Children.Count > 5, "主窗口加载时间轴");
            Save("today");
            var original = FirstRow();
            var number = (TextBlock)((StackPanel)((StackPanel)((Border)view.Stats.Children[0]).Child).Children[0]).Children[1];
            await Task.Delay(1450);
            Require(counterReads == 1 && original == FirstRow() &&
                number.Text == Overview.Duration(sample.Focus + 1000), "首秒更新顶部数字，列表未重绘");
            Require(view.SettingsButton.IsEnabled && view.Tabs.Children.Count >= 3, "设置和布局入口");
            double y = view.Axis.TranslatePoint(new(), view.Root).Y;
            view.Scroll.ScrollToBottom();
            Save("scrolled");
            var count = view.Rows.Children.Count;
            Button Group() => view.Rows.Children.OfType<Border>().Select(b => b.Child).OfType<Button>()
                .Single(b => System.Windows.Automation.AutomationProperties.GetName(b).Contains("其他短时使用"));
            Click(Group());
            Save("brief");
            Require(view.Rows.Children.Count == count + 2, "展开两项短时使用");
            Click(Group());
            Require(view.Rows.Children.Count == count, "收起短时应用");
            Require(view.Scroll.VerticalOffset > 0 && view.Axis.TranslatePoint(new(), view.Root).Y == y, "固定表头");
            view.Scroll.ScrollToTop();
            Click(FirstRow());
            Save("detail");
            Require(view.Overlay.IsVisible, "同窗口查看详情");
            var chart = view.Details.Children.OfType<Grid>().Single();
            var plot = chart.Children.OfType<Grid>().Single();
            Require(plot.Children.Count == 24 && plot.Children.OfType<Grid>().All(cell => cell.ToolTip != null),
                "全天 24 个时段均有可悬停的区域");
            Require(plot.Children.OfType<Grid>().First().ToolTip.ToString()!.Contains("00:00 – 01:00") &&
                plot.Children.OfType<Grid>().Last().ToolTip.ToString()!.Contains("23:00 – 24:00"), "覆盖首尾小时");
            var raw = view.Details.Children.OfType<ScrollViewer>().Single();
            var expand = view.Details.Children.OfType<Button>().Single();
            Require(!raw.IsVisible && raw.Content == null, "原始时段默认折叠且尚未创建");
            Click(expand);
            Save("expanded");
            Require(raw.IsVisible && raw.Content is StackPanel, "展开原始时段");
            Click(expand);
            Require(!raw.IsVisible, "收起原始时段");
            Click((Button)view.Overlay.Children[0]);
            Click(view.Toggle);
            await Until(() => view.Status.Text == "已暂停", "暂停");
            var pausedCard = view.Stats.Children[0];
            await Task.Delay(1200);
            Require(view.Status.Text == "已暂停" && view.Stats.Children[0] == pausedCard, "暂停后数字保持不变");
            Click(view.Toggle);
            await Until(() => view.Status.Text == "正在记录", "继续记录");
            Click(view.Previous);
            await Until(() => view.Headline.Text == "昨天" && view.Rows.Children.Count == 1, "空白日期");
            Click(view.Next);
            await Until(() => view.Headline.Text == "今天" && view.Rows.Children.Count > 5, "回到今天");
            Click(view.Week);
            await Until(() => view.Headline.Text == "本周", "周报");
            Require(view.DateTitle.Content.ToString()!.StartsWith(week.ToString("yyyy.MM.dd")), "周一起算");
            Click(view.Month);
            await Until(() => view.Headline.Text == "本月", "月报");
            Require(view.DateTitle.Content.ToString()!.StartsWith(month.ToString("yyyy.MM.dd")), "月初起算");
            Click(view.Previous);
            await Until(() => view.Headline.Text == "月概览", "上个月");
            Require(view.DateTitle.Content.ToString()!.StartsWith(month.AddMonths(-1).ToString("yyyy.MM.dd")), "跨月范围");
            Click(view.Next);
            await Until(() => view.Headline.Text == "本月", "返回本月");
            Click(view.All);
            await Until(() => view.Headline.Text == "累计", "累计");
            Click(FirstRow());
            view.UpdateLayout();
            var dates = (StackPanel)view.Details.Children.OfType<ScrollViewer>().Single().Content;
            Click((Button)dates.Children[0]);
            await Until(() => !dates.IsVisible, "加载指定日期");
            Save("daily");
            Click((Button)view.Overlay.Children[0]);
            Click(view.Today);
            await Until(() => view.Headline.Text == "今天", "切回单日");
            foreach (var i in new[] { 1, 2, 0 })
            {
                var previous = view.Host.Child;
                Click((Button)view.Tabs.Children[i]);
                await Until(() => previous != view.Host.Child && view.TimelinePanel.IsVisible == (i == 0), "切换布局");
                Save("layout-" + i);
            }
            Click(view.Theme);
            await Until(() => view.Theme.ToolTip.ToString()!.Contains("主题 · 深色"), "深色模式");
            Save("dark");
            view.Width = view.MinWidth;
            view.Height = view.MinHeight;
            await Task.Delay(100);
            Save("small");
            Click(FirstRow());
            Save("small-detail");
            Click(view.Details.Children.OfType<Button>().Single());
            Save("small-expanded");
            Require(view.Details.Children.OfType<ScrollViewer>().Single().ActualHeight >= 110, "小窗口至少可见两条完整时段");
            VerifyLabels();
        }
        finally
        {
            view.Close();
            stop.Cancel();
            await server;
        }
    }

    static void VerifyLabels()
    {
        var options = new DisplayOptions
        {
            Labels = new()
            {
                ["excel.exe"] = new("", "课程"),
                ["spotify.exe"] = new("我的音乐与播客播放器", "娱乐")
            }
        };
        Require(Overview.Describe("excel.exe", options) == new AppLabel("Excel", "课程"), "自定义分类");
        Require(Overview.Describe("spotify.exe", options).Name == "我的音乐与播客播放器", "自定义名称");
        Require(Overview.Describe("sample-app.exe", options).Name == "sample-app" &&
            AppBadges.Logo("sample-app.exe") is Border, "未知应用");
    }
}
