using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ActivityTracker;

public partial class Dashboard
{
    readonly StackPanel summary = new();

    void PlaceSummary()
    {
        double width = TimelinePanel.ActualWidth;
        bool beside = width >= 840;
        SideScroll.Visibility = beside && summary.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SideScroll.Width = Math.Clamp(width * .35, 280, 402);
        var target = beside ? Beside : Below;
        if (target.Child == summary) return;
        Beside.Child = Below.Child = null;
        target.Child = summary;
        Below.Margin = new(8, 8, 8, 10);
    }

    void RenderSummary()
    {
        summary.Children.Clear();
        var rankedApps = report.SummaryRows.Where(r => r.Key.Length != 0).Take(5).ToArray();
        if (rankedApps.Length > 0)
        {
            var list = Stack();
            var header = new DockPanel();
            Right(header, T("按时长", 12, Muted));
            header.Children.Add(T("应用排行", 16, Ink, 650));
            list.Children.Add(header);
            foreach (var row in rankedApps)
            {
                var line = new DockPanel();
                var logo = AppBadges.Logo(row.Key);
                logo.Margin = new(0, 0, 10, 0);
                line.Children.Add(logo);
                var title = new DockPanel();
                var duration = T(Overview.Minutes(row.Duration), 12, Muted);
                duration.FontFamily = new(look.Digits);
                duration.Margin = new(6, 0, 0, 0);
                Right(title, duration);
                title.Children.Add(T(row.App, 13, Ink, 500));
                var track = new Grid { Height = 5, Margin = new(0, 6, 0, 0) };
                double ratio = (double)row.Duration / rankedApps[0].Duration;
                track.ColumnDefinitions.Add(new() { Width = new(ratio, GridUnitType.Star) });
                track.ColumnDefinitions.Add(new() { Width = new(1 - ratio, GridUnitType.Star) });
                track.Children.Add(new Border { Background = B(look.Track), CornerRadius = new(3) });
                Grid.SetColumnSpan(track.Children[0], 2);
                track.Children.Add(new Border { Background = B(Accent), CornerRadius = new(3) });
                line.Children.Add(Stack(title, track));
                var open = Btn(line, row.App + " · 查看时段明细", () => ShowDetails(row, Accent));
                open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                open.Margin = new(0, 9, 0, 0);
                open.Padding = new(0, 2, 0, 2);
                list.Children.Add(open);
            }
            AddCard(list);
        }
        if (report.Categories.Length > 0 && report.Data.Focus > 0)
            AddCard(CategorySummary());
        PlaceSummary();

        void AddCard(StackPanel body)
        {
            summary.Children.Add(new Border
            {
                Style = (Style)FindResource("Card"),
                Padding = new(18, 16, 18, 17),
                Margin = new(0, summary.Children.Count == 0 ? 0 : 14, 0, 0),
                Child = body
            });
        }
    }

    StackPanel CategorySummary()
    {
        var list = report.Categories.Take(4).ToArray();
        if (report.Categories.Length > 4)
            list[3] = new("其余分类", report.Categories.Skip(3).Sum(c => c.Duration));
        var ring = new Grid { Width = 90, Height = 90, Margin = new(0, 0, 16, 0) };
        var legend = Stack();
        double position = 0;
        const double circumference = 78 * Math.PI / 12;
        for (int i = 0; i < list.Length; i++)
        {
            var item = list[i];
            double share = (double)item.Duration / report.Data.Focus;
            var brush = B(look.Category(i, hue));
            var tip = $"{item.Name}    {Overview.Minutes(item.Duration)}    {share:P1}";
            double arc = circumference * share;
            ring.Children.Add(new Ellipse
            {
                Stroke = brush, StrokeThickness = 12,
                StrokeDashArray = new DoubleCollection([list.Length == 1 ? circumference + 1 : arc - Math.Min(.18, arc / 4), circumference * 2]),
                RenderTransformOrigin = new(.5, .5), RenderTransform = new RotateTransform(position * 360 - 90),
                ToolTip = tip
            });
            position += share;
            var line = new DockPanel { Margin = new(0, 3, 0, 3), ToolTip = tip };
            line.Children.Add(new Ellipse { Fill = brush, Width = 9, Height = 9, Margin = new(0, 0, 7, 0) });
            var percent = T($"{share:P0}", 13, Muted);
            percent.FontFamily = new(look.Digits);
            Right(line, percent);
            line.Children.Add(T(item.Name, 13, Ink));
            legend.Children.Add(line);
        }
        var body = new DockPanel { Margin = new(0, 13, 0, 0) };
        body.Children.Add(ring);
        body.Children.Add(legend);
        return Stack(T("分类占比", 16, Ink, 650), body);
    }
}
