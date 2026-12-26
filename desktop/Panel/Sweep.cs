using System.Windows;

namespace ActivityTracker;

internal partial class Board
{
    private void DrawClock()
    {
        Width = 1060;
        const int x = 232, y = 223, radius = 144;
        bool timed = model.Single && model.ClockRows.Length > 0;
        var (first, last) = Bounds(model);
        for (int i = 0; i <= 48; i++)
        {
            double angle = 225 + i * 270.0 / 48;
            bool major = i % 12 == 0;
            var a = Pt(x, y, major ? 166 : 173, angle);
            var b = Pt(x, y, 179, angle);
            Line(a.X, a.Y, b.X, b.Y, major ? Hint : Rule, major ? 1.7 : 1.3);
            if (!major) continue;
            var p = Pt(x, y, 204, angle);
            string label = timed ? Clock(first + (last - first) * i / 48, last - first < 600000) : $"{i / 12 * 25}%";
            Mid(label, p.X, p.Y, 14, Hint, 500, Digit);
        }
        Arc(x, y, radius, 225, 495, Soft, 22, false);
        double cursor = 225;
        foreach (var row in model.ClockRows)
        {
            var color = ColorFor(row);
            if (timed)
            {
                foreach (var span in row.Spans)
                {
                    double start = 225 + 270.0 * (span.Start - first) / (last - first);
                    double end = start + 270.0 * span.Duration / (last - first);
                    Tip(Arc(x, y, radius, start, end, color, 22, false),
                        $"{row.App}    {Clock(span.Start, false)} – {Clock(span.Start + span.Duration, false)}");
                }
            }
            else if (model.Data.Awake > 0)
            {
                double end = cursor + 270.0 * row.Duration / model.Data.Awake;
                Tip(Arc(x, y, radius, cursor, end, color, 22, false),
                    $"{row.App}   {Overview.Minutes(row.Duration)}");
                cursor = end;
            }
        }
        Mid("专注时长", x, y - 63, 16, Hint, 500, CN);
        Mid(Overview.Minutes(model.Data.Focus), x, y - 9, model.Focus.Length > 8 ? 19 : 23, Text, 550, Digit);
        Mid(model.Data.Awake > 0 ? $"占记录时间的 {model.Ratio:P0}" : "暂无记录", x, y + 45, 14, look.StrongColors[model.Data.Display.Hue], 550);
        Mid($"记录  {Overview.Minutes(model.Data.Awake)}", x - 96, 416, 15, Text, 550);
        Line(x, 404, x, 428);
        Mid($"闲置  {Overview.Minutes(model.Data.Awake - model.Data.Focus)}", x + 96, 416, 15, Text, 550);
        Mid(timed ? "灰色区域含闲置和未记录时段" : "按记录总时长显示专注占比", x, 457, 13, Hint);
        double top = 30;
        ListApps("前台专注", Overview.Minutes(model.Data.Focus), listed, model.HiddenFocus > 0);
        Line(528, top - 12, 1050, top - 12);
        top += 24;
        ListApps("后台伴随", "单独计时", model.Companions);
        Height = Math.Max(488, top);
        Line(488, 20, 488, Height - 24);

        void ListApps(string title, string subtitle, Row[] rows, bool hasHidden = false)
        {
            T(title, 528, top, 19, Text, 650, CN);
            Right(subtitle, 1050, top, 15, Hint, 500);
            top += 59;
            if (rows.Length == 0)
            {
                T(hasHidden ? "已隐藏应用的用时计入总计" : "此时间段暂无记录", 528, top, 14, Hint);
                top += 68;
            }
            foreach (var row in rows)
            {
                var color = ColorFor(row);
                AppName(row, 568, top - 9, 300);
                string type = row.Audio switch { true => "音频", false => "挂机", _ => row.Category };
                var label = T(type, 568, top + 15, 13, Hint, 500);
                label.Width = 90;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                if (row.Spans.Length > 0)
                {
                    var span = row.Spans[0];
                    string info = row.Spans.Length == 1 ?
                        $"{Clock(span.Start, false)} – {Clock(span.Start + span.Duration, false)}" :
                        $"共 {row.Spans.Length} 段";
                    T(info, 667, top + 15, 13, Hint);
                }
                Right(Overview.Minutes(row.Duration), 1050, top - 10, 16, Text, 600, Digit);
                Box(844, top + 11, 206, 7, Soft, 3.5);
                long scale = row.Audio.HasValue ? model.Companions[0].Duration : model.Data.Awake;
                double ratio = Math.Clamp((double)row.Duration / Math.Max(1, scale), 0, 1);
                Tip(Box(844, top + 11, 206 * ratio, 7, color, 3.5),
                    row.Audio.HasValue ? $"相对最长伴随时长 {ratio:P1}" : $"占记录时间的 {ratio:P1}");
                top += 72;
            }
        }
    }
}
