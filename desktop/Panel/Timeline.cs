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

record Cell(long At, long Until, long Used, Bar[] Parts);
static class Density
{
    // 按显示宽度划分时间格，跨格的部分分别相交，保留原始记录供明细使用。
    public static IEnumerable<Cell> Cells(Bar[] bars, long left, long right, int count)
    {
        var parts = new List<Bar>?[count];
        long span = right - left;
        long Edge(int i) => left + span * i / count;
        foreach (var b in bars)
        {
            long a = Math.Max(b.Start, left), z = Math.Min(b.Start + b.Duration, right);
            if (a >= z) continue;
            for (int i = (int)(((a - left + 1) * count - 1) / span); i < count && Edge(i) < z; i++)
                (parts[i] ??= []).Add(b);
        }
        for (int i = 0; i < count; i++)
        {
            if (parts[i] is not { } p) continue;
            var a = Edge(i); var z = Edge(i + 1);
            yield return new(a, z, p.Sum(b => Math.Min(z, b.Start + b.Duration) - Math.Max(a, b.Start)), p.ToArray());
        }
    }
}
