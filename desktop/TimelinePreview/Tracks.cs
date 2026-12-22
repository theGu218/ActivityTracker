using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

partial class Review
{
    FrameworkElement Logo(Row row, string color)
    {
        int index = AppArt.Index(row.Key);
        if (index >= 0) return AppArt.Create(index, 27);
        string glyph = row.Key switch
        {
            "notepad.exe" => "\uE70B",
            "wechat" => "\uE8F2",
            "explorer.exe" => "\uE8B7",
            "slides.exe" => "\uE7F4",
            "mail.exe" => "\uE715",
            "terminal.exe" => "\uE756",
            "photos.exe" => "\uEB9F",
            "calc.exe" => "\uE8EF",
            _ => "\uECAA"
        };
        var t = T(glyph, 16, color); t.HorizontalAlignment = H.Center; t.FontFamily = Symbols;
        var badge = Wrap(t, "#20" + color[1..], 7, new(0)); badge.Width = badge.Height = 27;
        return badge;
    }

    void AddRow(Row row, int index)
    {
        var color = (dark ? Pastel : Colors)[index % Colors.Length];
        var line = Columns(); line.Height = 53;
        var title = T(row.App, 14, Ink, 550); title.MaxWidth = row.Audio.HasValue ? 107 : 143;
        var name = Line(Logo(row, color), Space(12), title);
        if (row.Audio != null) name.Children.Add(T(row.Audio.Value ? "  音频" : "  挂机", 12, Muted));
        line.Children.Add(name);
        var total = T(Overview.Duration(row.Duration), 15, Ink, 600); total.HorizontalAlignment = H.Right;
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
                block.ToolTip = $"{row.App}    {Clock(c.At, true)} – {Clock(c.Until, true)}\n使用 {Overview.Duration(c.Used)}  ·  {c.Parts.Length} 段";
                ToolTipService.SetInitialShowDelay(block, 100);
                int pos = (int)Math.Round((c.At - start) * (double)Cells / span);
                At(cells, block, pos);
            }
            track.Children.Add(cells); Grid.SetColumnSpan(cells, n);
            At(line, track, 1);
        }
        else
        {
            var group = row.Audio.HasValue ? report.Companions : report.Rows;
            double ratio = (double)row.Duration / group[0].Duration;
            var track = new Grid { Height = 10 };
            track.ColumnDefinitions.Add(new() { Width = new(ratio, GridUnitType.Star) });
            track.ColumnDefinitions.Add(new() { Width = new(1 - ratio, GridUnitType.Star) });
            track.Children.Add(new Border { CornerRadius = new(5), Background = B(color), MinWidth = 2 });
            At(line, Wrap(track, Soft, 5, new(0)), 1);
        }
        var button = Btn(line, row.App + " · 查看时段明细", () => ShowDetails(row, color));
        button.HorizontalContentAlignment = H.Stretch; button.Padding = new(22, 0, 12, 0);
        button.HorizontalAlignment = H.Stretch; button.ToolTip = null;
        Rows.Children.Add(new Border { BorderBrush = B(Rule), BorderThickness = new(0, 0, 0, 1), Child = button });
    }

    void ShowDetails(Row row, string color, DateOnly? dateOfRow = null, Row? parent = null, bool failed = false)
    {
        Details.Children.Clear();
        var close = IconButton("\uE711", "关闭明细", () => Overlay.Visibility = Visibility.Collapsed);
        var head = new DockPanel();
        Right(head, close);
        var name = T(row.App, 18, Ink, 600);
        name.MaxWidth = 267;
        name.ToolTip = row.App;
        head.Children.Add(Line(Logo(row, color), Space(10), name));
        DockTop(Details, head);
        string dates = dateOfRow?.ToString("M月d日") ?? (first == last ? $"{first:M月d日}" : $"{first:M月d日} – {last:M月d日}");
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
        bool chooseDay = live && !report.Single && dateOfRow == null;
        string subtitle = chooseDay ? "所选日期合计" : $"共 {row.Spans.Length} 段";
        DockTop(Details, Wrap(Stack(T(Overview.Duration(row.Duration), 30, Accent, 600), T(subtitle, 13, Muted)), Soft, 10, new(16)));
        if (chooseDay)
        {
            DockTop(Details, Wrap(T("选择有记录的日期，查看该应用当天明细", 13, Muted), Paper, 0, new(0, 16, 0, 8)));
            SelectDetailDate(row, color);
            return;
        }
        var intro = T("使用明细", 15, Ink, 600); intro.Margin = new(0, 22, 0, 12); DockTop(Details, intro);
        var items = new StackPanel();
        if (row.Spans.Length == 0) items.Children.Add(T("当天没有该应用的时段记录", 14, Muted));
        foreach (var bar in row.Spans.OrderByDescending(s => s.Start))
        {
            var rowLine = new DockPanel();
            Right(rowLine, T(Overview.Duration(bar.Duration), 13, Ink, 600));
            string date = period == 0 ? "" : DateTimeOffset.FromUnixTimeMilliseconds(bar.Start).ToLocalTime().ToString("MM/dd   ");
            rowLine.Children.Add(T($"{date}{Clock(bar.Start, true)} – {Clock(bar.Start + bar.Duration, true)}", 13, Muted));
            items.Children.Add(new Border { BorderThickness = new(0, 0, 0, 1), BorderBrush = B(Rule), Child = rowLine, Padding = new(0, 10, 10, 10) });
        }
        Details.Children.Add(new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FocusVisualStyle = null });
    }
}
