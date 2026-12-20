using System.Windows;
using System.Windows.Media;

namespace ActivityTracker;

internal partial class Board
{
    public static (long Start, long End) Bounds(Overview report)
    {
        var bars = report.Rows.Concat(report.Companions).SelectMany(r => r.Spans).ToArray();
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

    private void DrawTimeline()
    {
        string[] labels = ["专注时长", "闲置时长", "记录总时长"];
        string[] times = [model.Focus, model.Idle, model.Awake];
        for (int i = 0; i < 3; i++)
        {
            int x = 8 + 228 * i;
            T(labels[i], x, 22, 14, Hint);
            var number = T(times[i], x - 1, 65, times[i].Length > 8 ? 27 : 35, i == 0 ? Accent : Text, 600, Digit);
            if (number.DesiredSize.Width > 202) number.FontSize *= 202 / number.DesiredSize.Width;
            if (i < 2) Line(x + 199, 19, x + 199, 82);
        }
        T("专注占比", 706, 22, 14, Hint);
        Right(model.Data.Awake > 0 ? $"{model.Ratio:P0}" : "—", 910, 20, 20, Accent, 650, Digit);
        for (int i = 0; i < 36; i++)
            Box(706 + i * 5.7, 46, 3.8, 37, i < Math.Round(36 * model.Ratio) ? Accent : Rule, 1.9);
        Line(8, 112, W - 10, 112);
        T(model.Single ? "活动时间轴" : "应用用时排行", 8, 150, 20, Text, 650, CN);
        Right(model.Single ? "悬停查看时段" : "按时长排序，选择单天可查看时间轴", W-10, 150, 13, Hint);
        const double left = 237, width = 556;
        var (first, last) = Bounds(model);
        long span = Math.Max(1000, (last - first) >> zoom);
        long start = Math.Clamp((center ?? (last - span / 2)) - span / 2, first, last - span);
        long end = start + span;
        if (model.Single && !model.IsEmpty)
        {
            int ticks = span % 3600000 == 0 && span <= 21600000 ? (int)(span / 3600000) : 4;
            for (int i = 0; i <= ticks; i++)
            {
                double x = left + width * i / ticks;
                Mid(Clock(start + span * i / ticks, span < 600000), x, 204, 13, Hint, 500);
                Line(x, 223, x, 335 + 48 * (model.Rows.Length + model.Companions.Length), Rule, 1, true);
            }
        }
        Right("时长", W-10, 204, 13, Hint);
        double y = 204;
        Section("前台专注", model.Rows, "此时间段暂无专注记录");
        Line(8, y - 17, W - 10, y - 17);
        y += 15;
        Section("后台伴随", model.Companions, "后台播放音乐或将应用加入挂机名单后，时段会显示在这里。");
        Height = y + 62;
        Box(8, y, W - 18, 46, Wash, 8);
        I("\uE946", 30, y + 23);
        T("后台可与专注同时发生，单独计时", 51, y + 23, 13, Hint);
        Right($"音频  {model.Audio}      挂机  {model.StandbyTime}", W - 30, y + 23, 14, Text, 550);

        void Section(string title, Row[] rows, string empty)
        {
            T(title, 8, y, 15, Text, 650, CN);
            y += 44;
            if (rows.Length == 0)
            {
                T(empty, 8, y, 14, Hint);
                y += 48;
            }
            foreach (var row in rows)
            {
                AppName(row, 46, y, row.Audio.HasValue ? 113 : 167);
                string color = ColorFor(row);
                if (row.Audio.HasValue)
                    Mid(row.Audio.Value ? "音频" : "挂机", 184, y, 12, color, 600);
                Right(Overview.Duration(row.Duration), W-10, y, 15, Text, 600, Digit);
                Box(left, y-11, width, 22, Soft, 5);
                if (!model.Single)
                {
                    long scale = row.Audio.HasValue ? model.Companions[0].Duration : model.Data.Awake;
                    double ratio = Math.Clamp((double)row.Duration / Math.Max(1, scale), 0, 1);
                    Tip(Box(left,y-11,Math.Max(2,width*ratio),22,color,5),
                        row.Audio.HasValue ? $"相对最长伴随时长 {ratio:P1}" : $"占记录时间的 {ratio:P1}");
                }
                else
                {
                    foreach (var bar in row.Spans)
                    {
                        long a = Math.Max(start, bar.Start), b = Math.Min(end, bar.Start + bar.Duration);
                        if (b <= a) continue;
                        double x = Math.Min(width-2, width*(a-start)/span);
                        double size = Math.Min(width-x, Math.Max(2, width*(b-a)/span));
                        Tip(Box(left+x, y-11, size, 22, color, 4),
                            $"{row.App}    {Clock(bar.Start)} – {Clock(bar.Start+bar.Duration)}    {Overview.Duration(bar.Duration)}");
                    }
                }
                y += 48;
            }
        }
    }
}
