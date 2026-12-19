using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ActivityTracker;

public record Bar(long Start, long Duration);
public record Row(string App, long Duration, Bar[] Spans, bool? Audio = null);

public sealed class Overview(Snapshot snapshot)
{
    public string Date => DateTime.Now.ToString("yyyy 年 M 月 d 日    dddd", CultureInfo.GetCultureInfo("zh-CN"));
    public string Focus => Duration(snapshot.Focus);
    public string Awake => Duration(snapshot.Awake);
    public string Idle => Duration(snapshot.Awake - snapshot.Focus);
    public string Count => $"音频检测 · {snapshot.AudioStatus}";
    public string Audio => Duration(snapshot.Background.Where(s => s.Audio).Sum(s => s.Duration));
    public string StandbyTime => Duration(snapshot.Background.Where(s => !s.Audio).Sum(s => s.Duration));
    public bool IsEmpty => Rows.Length + Companions.Length == 0;
    public Row[] Rows { get; } = snapshot.Spans.GroupBy(s => s.App)
        .Select(group => new Row(Label(group.Key), group.Sum(s => s.Duration),
            group.Select(s => new Bar(s.Start, s.Duration)).ToArray()))
        .OrderByDescending(r => r.Duration).ToArray();
    public Row[] Companions { get; } = snapshot.Background.GroupBy(s => (s.App, s.Audio))
        .Select(group => new Row(Label(group.Key.App), group.Sum(s => s.Duration),
            group.Select(s => new Bar(s.Start, s.Duration)).ToArray(), group.Key.Audio))
        .OrderByDescending(r => r.Duration).ToArray();

    public static string Duration(long ms) => $"{ms / 3600000:00}:{ms / 60000 % 60:00}:{ms / 1000 % 60:00}";

    private static string Label(string app) => app switch
    {
        "code.exe" => "Visual Studio Code", "chrome.exe" => "Google Chrome",
        "msedge.exe" => "Microsoft Edge", "cloudmusic.exe" => "网易云音乐",
        "explorer.exe" => "文件资源管理器", "wechat" => "微信", "qq" => "QQ",
        "steam" => "Steam", "mumu" => "MuMu 模拟器", "notepad.exe" => "记事本",
        "activitytracker.panel.exe" => "ActivityTracker",
        _ => app.EndsWith(".exe") ? app[..^4] : app
    };
}

public sealed class Timeline : Canvas
{
    private static readonly Brush[] Colors = [Brush("#008879"), Brush("#4C6DC4"), Brush("#9761B5"),
        Brush("#C37825"), Brush("#367B98"), Brush("#C0546E")];
    private static readonly Brush Track = Brush("#F0F4F5"), Muted = Brush("#536D76");
    private Overview? data;

    public Timeline() => SizeChanged += (_, _) => Draw();

    public void Update(Overview overview)
    {
        data = overview;
        Height = data.IsEmpty ? 0 : (Math.Max(1, data.Rows.Length) + Math.Max(1, data.Companions.Length)) * 42 + 110;
        Draw();
    }

    private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color)!;

    private void Put(UIElement item, double x, double y)
    {
        SetLeft(item, x);
        SetTop(item, y);
        Children.Add(item);
    }

    private void Draw()
    {
        Children.Clear();
        if (data == null || data.IsEmpty || ActualWidth < 390) return;
        const int left = 180;
        double width = ActualWidth - left - 96;
        var spans = data.Rows.Concat(data.Companions).SelectMany(r => r.Spans);
        long start = spans.Min(s => s.Start);
        long end = spans.Max(s => s.Start + s.Duration);
        long step = new long[] { 60_000, 300_000, 900_000, 1800_000, 3600_000, 7200_000, 14400_000, 21600_000 }
            .FirstOrDefault(x => (end - start) / (double)x <= Math.Max(3, width / 98), 28800_000);
        long origin = new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds();
        start = origin + (start - origin) / step * step;
        end = start + Math.Max(1, (end - start + step - 1) / step) * step;
        var scale = width / (end - start);
        for (long tick = start; tick <= end; tick += step)
        {
            Put(new TextBlock { Text = Time(tick, "HH:mm"), Foreground = Muted, FontSize = 12,
                Width = 46, TextAlignment = TextAlignment.Center }, left + (tick - start) * scale - 23, 3);
        }
        double y = 36;
        Section("前台专注", data.Rows, "暂无专注记录");
        Put(new Rectangle { Height = 1, Width = ActualWidth - 8, Fill = Track }, 0, y - 8);
        Section("后台伴随", data.Companions, "播放音乐或将应用加入挂机名单后，这里会显示后台时段。");

        void Section(string heading, Row[] rows, string hint)
        {
            Put(new TextBlock { Text = heading, FontWeight = FontWeights.SemiBold, Foreground = Muted,
                FontSize = 13 }, 0, y);
            y += 32;
            if (rows.Length == 0)
            {
                Put(new TextBlock { Text = hint, Foreground = Muted, FontSize = 13 }, 0, y);
                y += 42;
            }
            for (int i = 0; i < rows.Length; i++, y += 42) DrawRow(rows[i], i);
        }

        void DrawRow(Row row, int index)
        {
            var color = row.Audio switch
            {
                true => Brush("#4273C7"), false => Brush("#905BC3"), _ => Colors[index % Colors.Length]
            };
            string type = row.Audio switch { true => "音频", false => "挂机", _ => "专注" };
            Put(new Ellipse { Fill = color, Width = 9, Height = 9 }, 0, y + 6);
            if (row.Audio.HasValue)
                Put(new TextBlock { Text = type, Foreground = color, FontSize = 12 }, left - 45, y + 1);
            Put(new TextBlock { Text = row.App, Width = left - (row.Audio.HasValue ? 70 : 32), ToolTip = row.App,
                TextTrimming = TextTrimming.CharacterEllipsis }, 18, y);
            Put(new TextBlock { Text = Overview.Duration(row.Duration), FontWeight = FontWeights.SemiBold,
                Width = 78, TextAlignment = TextAlignment.Right }, left + width + 10, y);
            Put(new Rectangle { Width = width, Height = 18, RadiusX = 4, RadiusY = 4, Fill = Track }, left, y + 2);
            foreach (var span in row.Spans)
            {
                var bar = new Rectangle { Width = Math.Max(2, span.Duration * scale), Height = 18,
                    RadiusX = 4, RadiusY = 4, Fill = color,
                    ToolTip = $"{row.App} · {type}    {Time(span.Start)} – {Time(span.Start + span.Duration)}    {Overview.Duration(span.Duration)}" };
                Put(bar, left + (span.Start - start) * scale, y + 2);
            }
        }
    }

    private static string Time(long ms, string format = "HH:mm:ss") =>
        DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString(format);
}
