using System.Windows;

namespace ActivityTracker;

internal partial class Board
{
    private void DrawAnalytics()
    {
        Width = 1022;
        int count = Math.Max(2, Math.Max(listed.Length, model.Companions.Length));
        double bottom = 421 + 53 * count;
        Height = bottom + 62;
        Box(0, 0, 616, 328, Layer, look.Radius, Rule);
        Box(634, 0, 388, 328, Layer, look.Radius, Rule);
        DrawTrend();
        DrawCategories();
        Box(0, 346, 616, Height - 346, Layer, look.Radius, Rule);
        Box(634, 346, 388, Height - 346, Layer, look.Radius, Rule);
        T("应用排行", 25, 380, 17, Text, 650, CN);
        T("后台伴随", 660, 380, 17, Text, 650, CN);
        Right("独立计时", 994, 380, 13, Hint);
        if (listed.Length == 0) T(model.HiddenFocus > 0 ? "已隐藏应用的用时计入总计" : "此时间段暂无专注记录", 25, 432, 14, Hint);
        if (model.Companions.Length == 0) T("暂无后台音频或挂机记录", 660, 432, 14, Hint);
        double y = 432;
        foreach (var row in listed)
        {
            AppName(row, 65, y, 146);
            Box(220, y - 5, 210, 10, Soft, 5);
            var bar = Box(220, y - 5, Math.Max(2, 210.0 * row.Duration / model.Data.Focus), 10, ColorFor(row), 5);
            Tip(bar, $"{row.Category}   占专注时间的 {(double)row.Duration / model.Data.Focus:P1}");
            Right(Overview.Minutes(row.Duration), 588, y, 13, Text, 600, Digit);
            y += 53;
        }
        y = 432;
        foreach (var row in model.Companions)
        {
            AppName(row, 698, y, 104);
            T(row.Audio == true ? "音频" : "挂机", 813, y, 13, ColorFor(row), 600);
            Right(Overview.Minutes(row.Duration), 994, y, 13, Text, 600, Digit);
            y += 53;
        }
        Line(25, bottom, 588, bottom);
        Line(660, bottom, 994, bottom);
        T($"记录总时长  {Overview.Minutes(model.Data.Awake)}", 25, bottom + 30, 13, Hint);
        Right($"闲置  {Overview.Minutes(model.Data.Awake - model.Data.Focus)}", 588, bottom + 30, 13, Hint);
        T("后台时长不计入专注", 660, bottom + 30, 13, Hint);
        I("\uE946", 986, bottom + 30);
    }

    private void DrawTrend()
    {
        var last = model.Range.Last;
        var first = model.Single ? last.AddDays(-Math.Min(6, last.DayNumber)) : model.Range.First;
        int days = last.DayNumber - first.DayNumber + 1;
        int size = (days + 8) / 9;
        int count = (days + size - 1) / size;
        var totals = new long[count];
        var recorded = new bool[count];
        foreach (var point in model.Data.Trend)
        {
            if (point.Day < first || point.Day > last) continue;
            int index = (point.Day.DayNumber - first.DayNumber) / size;
            recorded[index] = true;
            totals[index] += point.Focus;
        }
        T(size == 1 ? "每日专注" : $"专注趋势 · 每 {size} 天一组", 25, 31, 17, Text, 650, CN);
        Right($"{first:yyyy.MM.dd} – {last:yyyy.MM.dd}", 588, 31, 13, Hint);
        T(Overview.Minutes(model.Data.Focus), 25, 77, 23, Text, 650, Digit);
        string average = model.Data.Trend.Length == 0 ? "—" : Overview.Minutes(totals.Sum() / model.Data.Trend.Length);
        Right($"有记录日均  {average}", 588, 77, 13, Hint);
        double step = 522.0 / count;
        double unit = totals.Max() >= 3600000 ? 3600000 : 60000;
        string suffix = unit == 60000 ? "分" : "h";
        double scale = Math.Max(1, Math.Ceiling(totals.Max() / unit / 3));
        for (int i = 0; i < 4; i++)
        {
            double y = 276 - i * 48;
            Right(i == 0 ? "0" : $"{i * scale} {suffix}", 56, y, 12, Hint);
            Line(66, y, 588, y, Rule, 1, i != 0);
        }
        for (int i = 0; i < count; i++)
        {
            var day = first.AddDays(i * size);
            var end = day.AddDays(Math.Min(size - 1, last.DayNumber - day.DayNumber));
            double x = 66 + step * (i + 0.5);
            double h = totals[i] / unit / scale * 48;
            string color = i == count - 1 ? Accent : "#88" + Accent[1..];
            if (h > 0) Box(x - 17, 276 - Math.Max(2, h), 34, Math.Max(2, h), color, 5);
            else Mid(recorded[i] ? "0" : "—", x, 263, 12, Hint);
            Mid(day.ToString(size > 60 ? "yy.MM" : "M/d"), x, 301, 13, i == count - 1 ? look.StrongColors[model.Data.Display.Hue] : Hint);
            string date = day == end ? $"{day:yyyy-MM-dd}" : $"{day:yyyy-MM-dd} – {end:yyyy-MM-dd}";
            string tip = date + (recorded[i] ? "   专注 " + Overview.Minutes(totals[i]) : "   无记录");
            if (day == end) Hit(x - step / 2, 120, step, 195, tip + "   点击查看当天", () => select(day));
            else Tip(Box(x - step / 2, 120, step, 195, "#00000000"), tip);
        }
    }

    private void DrawCategories()
    {
        T("专注分类", 660, 31, 17, Text, 650, CN);
        var items = model.Categories.Take(4).ToList();
        if (model.Categories.Length > 4)
            items[3] = new("其余分类", model.Categories.Skip(3).Sum(c => c.Duration));
        Arc(828, 153, 82, 0, 359.99, Soft, 23, false);
        double start = 0;
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            double share = (double)item.Duration / model.Data.Focus;
            double angle = share * 360;
            string tip = $"{item.Name}   {Overview.Minutes(item.Duration)}   {share:P1}";
            double gap = items.Count > 1 ? Math.Min(angle / 4, 1) : 0.005;
            Tip(Arc(828, 153, 82, start + gap, start + angle - gap, ColorFor(i), 23, false), tip);
            start += angle;
            double x = 663 + i % 2 * 175, y = 270 + i / 2 * 29;
            Dot(x, y, 5, ColorFor(i));
            var label = T(item.Name, x + 13, y, 14);
            label.Width = 84;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            Tip(label, tip);
            Right($"{share:P1}", x + 151, y, 14, Text, 600, Digit);
        }
        Mid(Overview.Minutes(model.Data.Focus), 828, 141, model.Focus.Length > 8 ? 12 : 14, Text, 650, Digit);
        Mid(items.Count == 0 ? "暂无专注记录" : "专注时长", 828, 173, 13, Hint);
    }
}
