using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

internal static class HourlyUsage
{
    internal const long Hour = 3_600_000;

    // 每次只处理当前应用的一种记录。按本地整点拆开，结束时刻不计入下一格。
    internal static long[] Split(DateOnly day, Bar[] spans)
    {
        var totals = new long[24];
        foreach (var bar in spans)
        {
            long at = bar.Start, end = at + bar.Duration;
            while (at < end)
            {
                var local = DateTimeOffset.FromUnixTimeMilliseconds(at).LocalDateTime;
                long untilHour = Hour - (long)local.TimeOfDay.TotalMilliseconds % Hour;
                long part = Math.Min(end - at, untilHour);
                if (DateOnly.FromDateTime(local) == day) totals[local.Hour] += part;
                at += part;
            }
        }
        return totals;
    }
}

public partial class Dashboard
{
    (DockPanel Title, Grid Graph) ShowHourly(Row row, string color, DateOnly date)
    {
        var hours = HourlyUsage.Split(date, row.Spans);
        int peak = Array.IndexOf(hours, hours.Max());
        static string Range(int hour) => $"{hour:00}:00 – {hour + 1:00}:00";

        var summary = new DockPanel();
        var total = Stack(T("当天使用", 13, Muted), T(Overview.Duration(row.Duration), 28, Accent, 650));
        var busiest = Stack(T("使用最久的时段", 13, Muted),
            T(hours[peak] > 0 ? Range(peak) : "暂无记录", 18, Ink, 600));
        busiest.Width = 155;
        Right(summary, busiest);
        summary.Children.Add(total);
        DockTop(Details, Wrap(summary, Soft, 12, new(18, 14, 14, 14)));

        var title = new DockPanel { Margin = new(0, 22, 0, 14) };
        var readout = T("悬停查看每小时用时", 13, Muted);
        Right(title, readout);
        title.Children.Add(T("每小时用时（分钟）", 15, Ink, 600));
        DockTop(Details, title);

        const int height = 156, gutter = 28;
        var graph = new Grid { Height = height + 42, Margin = new(0, 0, 9, 12) };
        for (int i = 0; i <= 4; i++)
        {
            int top = 10 + i * height / 4;
            graph.Children.Add(new Border
            {
                VerticalAlignment = V.Top, Height = 1, Background = B(Rule),
                Margin = new(gutter, top, 0, 0)
            });
            var label = T((60 - i * 15).ToString(), 12, Muted);
            label.VerticalAlignment = V.Top;
            label.Margin = new(0, top - 9, 0, 0);
            graph.Children.Add(label);
        }
        var plot = new Grid { Margin = new(gutter, 10, 0, 32) };
        graph.Children.Add(plot);
        for (int i = 0; i < 24; i++)
        {
            plot.ColumnDefinitions.Add(new());
            string detail = $"{Range(i)}    {Overview.Duration(hours[i])}";
            var hit = new Grid { Background = Brushes.Transparent, ToolTip = detail };
            AutomationProperties.SetName(hit, detail);
            ToolTipService.SetInitialShowDelay(hit, 150);
            if (hours[i] > 0)
            {
                hit.Children.Add(new Border
                {
                    Height = Math.Clamp(height * (double)hours[i] / HourlyUsage.Hour, 2, height),
                    Margin = new(2, 0, 2, 0), CornerRadius = new(3, 3, 0, 0),
                    VerticalAlignment = V.Bottom, Background = B(color),
                    Opacity = hours[i] == hours[peak] ? 1 : .68
                });
            }
            hit.MouseEnter += (_, _) => { hit.Background = B("#18" + color[1..]); readout.Text = detail; };
            hit.MouseLeave += (_, _) => { hit.Background = Brushes.Transparent; readout.Text = "悬停查看每小时用时"; };
            hit.Children.Add(new Border
            {
                HorizontalAlignment = H.Left, VerticalAlignment = V.Bottom,
                Background = B(Rule), Height = i % 3 == 0 ? 6 : 3, Width = 1
            });
            At(plot, hit, i);
        }
        var axis = new Canvas { Margin = new(gutter, height + 17, 0, 0) };
        graph.Children.Add(axis);
        for (int i = 0; i <= 24; i += 3)
        {
            int hour = i;
            var label = T($"{hour:00}", 12, Muted);
            axis.Children.Add(label);
            axis.SizeChanged += (_, _) => Canvas.SetLeft(label, axis.ActualWidth * hour / 24 - 7);
        }
        DockTop(Details, graph);
        return (title, graph);
    }
}
