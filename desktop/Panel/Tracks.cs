using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

public partial class Dashboard
{
    void AddRow(Row row, int index, bool nested = false)
    {
        bool groupRow = row.Key.Length == 0;
        var color = groupRow ? Muted : (dark ? Pastel : Colors)[index % Colors.Length];
        var line = Columns(); line.Height = 53;
        var title = T(groupRow ? $"{row.App}  ·  {report.Brief.Length}" : row.App,
            nested ? 13 : 14, nested ? Muted : Ink, 550);
        title.MaxWidth = row.Audio.HasValue ? 107 : nested ? 123 : 143;
        title.ToolTip = groupRow ? "单次不足 30 秒且当天累计不足 3 分钟" : row.App;
        var name = Line();
        if (nested) name.Children.Add(Space(20));
        if (groupRow)
        {
            var arrow = T(briefExpanded ? "\uE70E" : "\uE70D", 14, Muted);
            arrow.FontFamily = Symbols;
            arrow.HorizontalAlignment = H.Center;
            var icon = Wrap(arrow, Soft, 7, new(0));
            icon.Width = icon.Height = 27;
            name.Children.Add(icon);
        }
        else name.Children.Add(AppBadges.Logo(row.Key));
        name.Children.Add(Space(12));
        name.Children.Add(title);
        if (row.Audio != null) name.Children.Add(T(row.Audio.Value ? "  音频" : "  挂机", 12, Muted));
        line.Children.Add(name);
        var total = T(Overview.Minutes(row.Duration), 14, Ink, 600);
        total.HorizontalAlignment = H.Right;
        At(line, total, 2);
        if (Time)
        {
            var track = new Grid { Height = 21, VerticalAlignment = V.Center };
            int n = Ticks;
            for (int i = 0; i < n; i++)
            {
                track.ColumnDefinitions.Add(new());
                At(track, new Border
                {
                    BorderBrush = B(Rule),
                    BorderThickness = new(1, 0, i == n - 1 ? 1 : 0, 0),
                    Background = B(dark ? "#202E41" : "#F4F7FA")
                }, i);
            }
            var cells = new Grid { Margin = new(0, 1, 0, 1) };
            for (int i = 0; i < Cells; i++) cells.ColumnDefinitions.Add(new());
            foreach (var c in Density.Cells(row.Spans, start, start + span, Cells))
            {
                double ratio = (double)c.Used / (c.Until - c.At);
                var fill = B(color).Clone(); fill.Opacity = Math.Clamp(.22 + .78 * ratio, 0, 1);
                var block = new Border { Background = fill, Margin = new(.5, 0, .5, 0), CornerRadius = new(2) };
                string when = Clock(c.At) == Clock(c.Until) ? Clock(c.At) : $"{Clock(c.At)} – {Clock(c.Until)}";
                block.ToolTip = $"{row.App}    {when}\n使用 {Overview.Minutes(c.Used)}  ·  {c.Parts.Length} 段";
                ToolTipService.SetInitialShowDelay(block, 100);
                int pos = (int)Math.Round((c.At - start) * (double)Cells / span);
                At(cells, block, pos);
            }
            track.Children.Add(cells); Grid.SetColumnSpan(cells, n);
            At(line, track, 1);
        }
        else
        {
            long maximum = row.Audio.HasValue ? report.Companions[0].Duration :
                Math.Max(report.Rows[0].Duration, report.SummaryRows[^1].Duration);
            double ratio = (double)row.Duration / maximum;
            var track = new Grid { Height = 10 };
            track.ColumnDefinitions.Add(new() { Width = new(ratio, GridUnitType.Star) });
            track.ColumnDefinitions.Add(new() { Width = new(1 - ratio, GridUnitType.Star) });
            track.Children.Add(new Border { CornerRadius = new(5), Background = B(color), MinWidth = 2 });
            At(line, Wrap(track, Soft, 5, new(0)), 1);
        }
        var button = groupRow
            ? Btn(line, "展开或收起其他短时使用", ToggleBrief)
            : Btn(line, row.App + " · 查看时段明细", () => ShowDetails(row, color));
        button.HorizontalContentAlignment = H.Stretch; button.Padding = new(22, 0, 12, 0);
        button.HorizontalAlignment = H.Stretch; button.ToolTip = null;
        Rows.Children.Add(new Border { BorderBrush = B(Rule), BorderThickness = new(0, 0, 0, 1), Child = button });
    }

    Action? fitDetails;

    void ShowDetails(Row row, string color, DateOnly? dateOfRow = null, Row? parent = null, bool failed = false)
    {
        fitDetails = null;
        Details.Children.Clear();
        var close = IconButton("\uE711", "关闭明细", () => Overlay.Visibility = Visibility.Collapsed);
        var head = new DockPanel();
        Right(head, close);
        Right(head, IconButton("\uE70F", "编辑名称和分类", () =>
        {
            Overlay.Visibility = Visibility.Collapsed;
            EditApp(row.Key);
        }));
        var name = T(row.App, 18, Ink, 600);
        name.MaxWidth = 267;
        name.ToolTip = row.App;
        head.Children.Add(Line(AppBadges.Logo(row.Key), Space(10), name));
        DockTop(Details, head);
        string dates = dateOfRow?.ToString("yyyy年M月d日") ?? (first == last ? $"{first:M月d日}" : $"{first:M月d日} – {last:M月d日}");
        var info = T($"{row.Category}    /    {(row.Audio == null ? "前台使用" : row.Audio.Value ? "后台音频" : "后台挂机")}    /    {dates}", 13, Muted);
        info.Margin = new(0, 12, 0, 20);
        DockTop(Details, info);
        Overlay.Visibility = Visibility.Visible;
        close.Focus();
        if (parent != null)
            DockTop(Details, Btn(T("‹  返回日期列表", 14, Accent), "返回日期列表", () => ShowDetails(parent, color)));
        if (failed)
        {
            DockTop(Details, T("未获取当天报表，请返回后重试", 14, Muted));
            return;
        }
        if (!report.Single && dateOfRow == null)
        {
            DockTop(Details, Wrap(Stack(T(Overview.Minutes(row.Duration), 24, Accent, 600),
                T("所选日期合计", 13, Muted)), Soft, 10, new(16)));
            DockTop(Details, Wrap(T("选择有记录的日期，查看该应用当天明细", 13, Muted), Paper, 0, new(0, 16, 0, 8)));
            SelectDetailDate(row, color);
            return;
        }
        var chart = ShowHourly(row, color, dateOfRow ?? first);
        if (row.Spans.Length == 0)
        {
            DockTop(Details, T("当天没有该应用的时段记录", 14, Muted));
            return;
        }
        var title = T($"查看原始时段（{row.Spans.Length} 段）", 14, Accent, 600);
        var list = new ScrollViewer
        {
            MaxHeight = 230, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FocusVisualStyle = null, Visibility = Visibility.Collapsed
        };
        fitDetails = () =>
        {
            bool open = list.Visibility == Visibility.Visible;
            bool compact = open && Root.ActualHeight < 690;
            chart.Title.Visibility = chart.Graph.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            title.Text = compact ? "返回每小时用时" : open ? "收起原始时段" : $"查看原始时段（{row.Spans.Length} 段）";
        };
        var toggle = Btn(title, "展开或收起原始时段", () =>
        {
            bool open = list.Visibility == Visibility.Collapsed;
            if (open) list.Content ??= RawSpans(row);
            list.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            fitDetails?.Invoke();
        });
        toggle.Background = B(Soft);
        toggle.HorizontalContentAlignment = H.Center;
        toggle.Padding = new(8, 10, 8, 10);
        DockTop(Details, toggle);
        Details.Children.Add(list);
    }

    StackPanel RawSpans(Row row)
    {
        var items = new StackPanel();
        foreach (var bar in row.Spans.OrderByDescending(s => s.Start))
        {
            var rowLine = new DockPanel();
            Right(rowLine, T(Overview.Duration(bar.Duration), 13, Ink, 600));
            string date = report.Single ? "" : DateTimeOffset.FromUnixTimeMilliseconds(bar.Start).ToLocalTime().ToString("MM/dd   ");
            rowLine.Children.Add(T($"{date}{Clock(bar.Start, true)} – {Clock(bar.Start + bar.Duration, true)}", 13, Muted));
            items.Children.Add(new Border { BorderThickness = new(0, 0, 0, 1), BorderBrush = B(Rule), Child = rowLine, Padding = new(0, 10, 10, 10) });
        }
        return items;
    }
}
