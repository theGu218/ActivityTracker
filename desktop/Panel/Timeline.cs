namespace ActivityTracker;

internal partial class Board
{
    public static (long Start, long End) Bounds(Overview report)
    {
        var bars = report.ClockRows.Concat(report.Companions).SelectMany(r => r.Spans).ToArray();
        if (bars.Length == 0) return (0, 60000);
        long first = bars.Min(x => x.Start);
        long last = bars.Max(x => x.Start + x.Duration);
        long step = new long[] { 60000, 300000, 900000, 1800000, 3600000, 7200000 }
            .FirstOrDefault(s => last - first <= s * 6, 14400000);
        long origin = new DateTimeOffset(report.Range.First.ToDateTime(TimeOnly.MinValue)).ToUnixTimeMilliseconds();
        long left = origin + (first - origin) / step * step;
        long right = left + Math.Max(1, (last - left + step - 1) / step) * step;
        return (left, right);
    }

    private static string Clock(long timestamp, bool seconds = true) =>
        DateTimeOffset.FromUnixTimeMilliseconds(timestamp).ToLocalTime().ToString(seconds ? "HH:mm:ss" : "HH:mm");
}

internal readonly record struct TimeRun(long Start, long End, long Used, int Count)
{
    // 最小宽度也会放大短暂访问，用明暗区分实际使用和为了可见而补出的宽度。
    internal double Opacity(double msPerPixel) =>
        .3 + .7 * Math.Min(1, Used / Math.Max(End - Start, 2 * msPerPixel));
}

internal static class TimelineRuns
{
    // 同一行时段按起点排列。只在屏幕上合并过窄的空隙，Used 不包含空隙。
    internal static IEnumerable<TimeRun> Visible(Bar[] sorted, long left, long right, double width)
    {
        if (width <= 0 || right <= left) yield break;
        double gap = Math.Min(60000, (right - left) * 3.0 / width);
        TimeRun current = default;
        foreach (var bar in sorted)
        {
            long start = Math.Max(left, bar.Start), end = Math.Min(right, bar.Start + bar.Duration);
            if (end <= start) continue;
            if (current.Count > 0 && start - current.End < gap)
                current = new(current.Start, Math.Max(current.End, end), current.Used + end - start, current.Count + 1);
            else
            {
                if (current.Count > 0) yield return current;
                current = new(start, end, end - start, 1);
            }
        }
        if (current.Count > 0) yield return current;
    }
}
