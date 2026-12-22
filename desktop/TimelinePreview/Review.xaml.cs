using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Automation;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

partial class Review : Window
{
    static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    static readonly string[] Colors = ["#188C80", "#527BE5", "#9864D9", "#E19A33", "#DD6D6F", "#5188AB", "#4CA498", "#AA66A4", "#6172BA", "#867660"];
    static readonly string[] Pastel = ["#4FD1BF", "#88AAFF", "#BD93FF", "#F3BC6F", "#F59398", "#79B6DB", "#72C5B1", "#D995DB", "#A0ACFF", "#DED091"];
    static readonly FontFamily Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    DateOnly day = Today;
    int period, zoom, offset;
    bool ranked, dark;
    Overview report = null!;
    DateOnly first, last;
    long start, span;
    static int CellCount(int level) => level < 2 ? 54 : 45;
    int Cells => live ? 60 : CellCount(zoom);
    int Ticks => live ? 6 : zoom == 0 ? 9 : 6;
    bool Time => period == 0 && !ranked;
    string Ink => dark ? "#ECF1FA" : "#17273B";
    string Muted => dark ? "#A5B4C8" : "#586C84";
    string Accent => dark ? "#61D9C4" : "#00796A";
    string Rule => dark ? "#2D3C51" : "#E6ECF2";
    string Paper => dark ? "#192435" : "#FFFFFF";
    string Soft => dark ? "#243349" : "#EDF2F7";
    static SolidColorBrush B(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); brush.Freeze(); return brush;
    }
    static TextBlock T(string text, double size, string color, int weight = 400) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = B(color),
        FontWeight = FontWeight.FromOpenTypeWeight(weight),
        VerticalAlignment = V.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    static StackPanel Line(params UIElement[] list)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = V.Center };
        foreach (var x in list) p.Children.Add(x); return p;
    }
    static StackPanel Stack(params UIElement[] list)
    {
        var p = new StackPanel { VerticalAlignment = V.Center };
        foreach (var x in list) p.Children.Add(x); return p;
    }
    static UIElement Space(int width) => new Border { Width = width };
    static Border Wrap(UIElement child, string color, double r, Thickness pad) => new()
    {
        Child = child,
        CornerRadius = new(r),
        Padding = pad,
        Background = B(color),
        VerticalAlignment = V.Center
    };
    static void Right(DockPanel p, UIElement el) { DockPanel.SetDock(el, Dock.Right); p.Children.Add(el); }
    static void DockTop(DockPanel p, UIElement el) { DockPanel.SetDock(el, Dock.Top); p.Children.Add(el); }
    static Button Btn(UIElement label, string help, Action onClick)
    {
        var b = new Button { Content = label, ToolTip = help, VerticalAlignment = V.Center };
        AutomationProperties.SetName(b, help);
        b.Click += (_, _) => onClick();
        return b;
    }
    Button IconButton(string glyph, string help, Action click, bool enabled = true)
    {
        var t = T(glyph, 15, Ink); t.FontFamily = Symbols;
        var b = Btn(t, help, click); b.Width = 32; b.Height = 32; b.Padding = new(0); b.IsEnabled = enabled; return b;
    }
    Border Segment(string[] names, int choice, Action<int> set)
    {
        var host = Line();
        for (int i = 0; i < names.Length; i++)
        {
            var k = i;
            var b = Btn(T(names[i], 13, i == choice ? Accent : Muted, i == choice ? 650 : 500), names[i], () => set(k));
            b.Padding = new Thickness(15, 5, 15, 6);
            if (i == choice) b.Background = B(Paper);
            host.Children.Add(b);
        }
        return Wrap(host, Soft, 9, new(3));
    }
    public Review(bool connect = false)
    {
        InitializeComponent();
        Icon = new DrawingImage(new DrawingGroup
        {
            Children ={
            new GeometryDrawing(B("#087D70"),null,new RectangleGeometry(new Rect(0,0,32,32),8,8)),
            new GeometryDrawing(null,new Pen(Brushes.White,2.4),new EllipseGeometry(new Point(16,16),10,10)),
            new GeometryDrawing(null,new Pen(Brushes.White,2.4),Geometry.Parse("M16,9 L16,16 22,16"))
        }
        });
        Overlay.IsVisibleChanged += (_, _) => KeyboardNavigation.SetTabNavigation(OverviewPage, Overlay.IsVisible ? KeyboardNavigationMode.None : KeyboardNavigationMode.Continue);
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Overlay.Visibility = Visibility.Collapsed; };
        Rows.SizeChanged += (_, _) => AlignHeader();
        timer.Tick += OnTick;
        Closed += (_, _) => { closed = true; timer.Stop(); };
        // 等待窗口加载完成再异步查询，确保回到界面线程更新控件。
        if (connect) Loaded += (_, _) => Connect();
        else LoadData();
    }
    void LoadData()
    {
        first = period switch { 1 => day.AddDays(-((int)day.DayOfWeek + 6) % 7), 2 => new(day.Year, day.Month, 1), _ => day };
        last = period switch { 1 => first.AddDays(6), 2 => first.AddMonths(1).AddDays(-1), _ => first };
        if (last > Today) last = Today;
        followToday = last == Today;
        zoom = offset = 0;
        Scroll.ScrollToTop();
        if (!live)
        {
            report = Samples.Load(first, last);
            Render();
            return;
        }
        report = new Overview(new Snapshot(0, 0, false, false, 0, 0, []) { Range = new(first, last) });
        status = "正在读取托盘数据…";
        ready = false;
        Render();
        Refresh();
    }
    void Move(int d)
    {
        day = period switch { 1 => first.AddDays(d * 7), 2 => first.AddMonths(d), _ => day.AddDays(d) };
        if (day > Today) day = Today;
        LoadData();
    }
    void Theme() { dark = !dark; Render(); }
    void Render()
    {
        Resources["Ink"] = B(Ink); Resources["Muted"] = B(Muted); Resources["Paper"] = B(Paper); Resources["Rule"] = B(Rule);
        Resources["Back"] = B(dark ? "#101A29" : "#F4F7FB");
        Resources["Subtle"] = B(dark ? "#1F2D41" : "#F8FAFD");
        Resources["Hover"] = B(dark ? "#15D5E8FF" : "#0D25456B");
        foreach (Panel p in new Panel[] { Tools, Dates, Periods, Stats, Actions, Axis, Rows, Key }) p.Children.Clear();
        if (live)
        {
            Tools.Children.Add(T(status, 13, Muted));
            Tools.Children.Add(Space(10));
            Tools.Children.Add(IconButton("\uE72C", "刷新托盘报表", Refresh));
        }
        else
        {
            Tools.Children.Add(T("示例数据", 12, Muted));
            Tools.Children.Add(Space(10));
            Tools.Children.Add(Btn(T("连接托盘", 13, Accent, 600), "只读查看本机记录", Connect));
        }
        Tools.Children.Add(Space(16));
        Tools.Children.Add(IconButton(dark ? "\uE706" : "\uE708", dark ? "切换到浅色" : "切换到深色", Theme));
        string heading = period switch { 1 => last == Today ? "本周" : "周概览", 2 => last == Today ? "本月" : "月概览", _ => day == Today ? "今天" : day == Today.AddDays(-1) ? "昨天" : "每日概览" };
        Dates.Children.Add(T(heading, 26, Ink, 700)); Dates.Children.Add(Space(16));
        string date = period == 0 ? $"{day:yyyy年M月d日}  周" + "日一二三四五六"[(int)day.DayOfWeek] : $"{first:yyyy.MM.dd}  –  {last:yyyy.MM.dd}";
        Dates.Children.Add(T(date, 14, Muted, 500)); Dates.Children.Add(Space(10));
        Dates.Children.Add(IconButton("\uE76B", "上一段", () => Move(-1)));
        Dates.Children.Add(IconButton("\uE76C", "下一段", () => Move(1), last < Today));
        if (last < Today) Dates.Children.Add(Btn(T("回到今天", 13, Accent, 600), "回到今天", () => { day = Today; period = 0; LoadData(); }));
        Periods.Children.Add(Segment(["日", "周", "月"], period, i => { period = i; LoadData(); }));
        Stat("前台使用", ready ? report.Focus : "—", Accent, "\uE7F4");
        Stat("闲置时间", ready ? report.Idle : "—", Ink, "\uE916");
        Stat("记录总时长", ready ? report.Awake : "—", Ink, "\uE823");
        Stat("使用占比", report.Data.Awake > 0 ? report.Ratio.ToString("P0") : "—", Ink, null);
        Table();
    }
    void Stat(string name, string value, string color, string? icon)
    {
        var label = T(name, 13, Muted, 500);
        var number = T(value, value.Length > 8 ? 24 : 28, color, 600);
        number.FontFamily = new("Segoe UI Variable Display, Segoe UI");
        number.Margin = new(0, 4, 0, 0);
        var row = Line();
        if (icon == null)
        {
            var ring = new Grid { Height = 52, Width = 52 };
            ring.Children.Add(new Ellipse { Stroke = B(Soft), StrokeThickness = 6 });
            var length = 46 * Math.PI / 6;
            ring.Children.Add(new Ellipse
            {
                Stroke = B(Accent),
                StrokeThickness = 6,
                StrokeDashArray = new DoubleCollection([length * report.Ratio, length * 2]),
                RenderTransformOrigin = new(.5, .5),
                RenderTransform = new RotateTransform(-90)
            });
            row.Children.Add(ring); row.Children.Add(Space(15));
        }
        UIElement title = label;
        if (icon != null) { var t = T(icon, 14, Muted); t.FontFamily = Symbols; title = Line(t, Space(7), label); }
        row.Children.Add(Stack(title, number));
        Stats.Children.Add(new Border
        {
            BorderThickness = new(Stats.Children.Count > 0 ? 1 : 0, 0, 0, 0),
            BorderBrush = B(Rule),
            Padding = new(22, 0, 4, 0),
            Child = row
        });
    }
    void SetZoom(int level)
    {
        var old = zoom;
        zoom = Math.Clamp(level, 0, 4);
        offset = Math.Clamp((int)Math.Round((offset + 1) * Math.Pow(2, zoom - old)) - 1, 0, 2 * ((1 << zoom) - 1));
        Table();
    }
    void AlignHeader()
    {
        if (Axis.Children.Count == 1 && Rows.ActualWidth > 34 && Axis.Children[0] is Grid g)
        {
            g.HorizontalAlignment = HorizontalAlignment.Left;
            g.Width = Rows.ActualWidth - 34;
        }
    }
    void Dismiss(object sender, RoutedEventArgs e) => Overlay.Visibility = Visibility.Collapsed;
    static string Clock(long ms, bool seconds = false) => DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString(seconds ? "HH:mm:ss" : "HH:mm");

    void Table()
    {
        foreach (Panel p in new Panel[] { Actions, Axis, Rows, Key }) p.Children.Clear();
        var (origin, length) = live ? LiveBounds(report) :
            (new DateTimeOffset(first.ToDateTime(new TimeOnly(8, 0))).ToUnixTimeMilliseconds(), 9 * 3600000L);
        span = length >> zoom;
        start = origin + offset * span / 2;
        Actions.Children.Add(T("应用活动", 18, Ink, 650));
        if (report.IsEmpty)
        {
            var message = ready ? "这段时间暂无应用记录" : status;
            Rows.Children.Add(Wrap(T(message, 15, Muted), Paper, 0, new(22, 30, 0, 30)));
            return;
        }
        if (period == 0)
        {
            Right(Actions, Segment(["时间轴", "按时长"], ranked ? 1 : 0, i => { ranked = i == 1; Table(); }));
            if (Time)
            {
                var line = Line();
                if (zoom > 0) line.Children.Add(IconButton("\uE76B", "向前半屏", () => { offset--; Table(); }, offset > 0));
                line.Children.Add(IconButton("\uE921", "缩小", () => SetZoom(zoom - 1), zoom > 0));
                line.Children.Add(Btn(T($"{1 << zoom}×", 13, Muted, 600), "显示全天范围", () => SetZoom(0)));
                line.Children.Add(IconButton("\uE710", "放大", () => SetZoom(zoom + 1), zoom < 4));
                if (zoom > 0) line.Children.Add(IconButton("\uE76C", "向后半屏", () => { offset++; Table(); }, offset < 2 * ((1 << zoom) - 1)));
                line.Children.Add(Space(13));
                Right(Actions, line);
            }
        }
        else Right(Actions, T("按使用时长排序", 13, Muted));
        var axis = Columns(); axis.Margin = new(22, 0, 12, 0);
        axis.Children.Add(T($"前台应用   {report.Rows.Length}", 13, Muted, 600));
        var labels = new Canvas { ClipToBounds = false };
        if (Time)
        {
            int n = Ticks;
            for (int i = 0; i <= n; i++)
            {
                string label = Clock(start + span * i / n, zoom > 0);
                if (i == n && label is "00:00" or "00:00:00") label = zoom > 0 ? "24:00:00" : "24:00";
                var text = T(label, 12, Muted, 500);
                var pos = i;
                void Align() { Canvas.SetLeft(text, labels.ActualWidth * pos / n - text.ActualWidth / 2); Canvas.SetTop(text, (labels.ActualHeight - text.ActualHeight) / 2); }
                labels.Children.Add(text); labels.SizeChanged += (_, _) => Align(); text.SizeChanged += (_, _) => Align();
            }
            At(axis, labels, 1);
        }
        else At(axis, T("组内时长对比", 12, Muted), 1);
        var duration = T("总时长 ↓", 13, Muted, 600); duration.HorizontalAlignment = H.Right;
        At(axis, duration, 2); Axis.Children.Add(axis); AlignHeader();
        for (int i = 0; i < report.Rows.Length; i++) AddRow(report.Rows[i], i);
        if (report.Rows.Length == 0)
            Rows.Children.Add(Wrap(T("没有前台使用记录", 14, Muted), Paper, 0, new(22, 18, 0, 18)));
        if (report.Companions.Length > 0) Rows.Children.Add(new Border
        {
            Background = (Brush)Resources["Subtle"],
            Padding = new(22, 10, 0, 10),
            Child = T("后台伴随    ·    单独计时，不计入前台使用", 13, Muted, 600)
        });
        foreach (var r in report.Companions) AddRow(r, r.Audio == true ? 1 : 2);
        Key.Children.Add(T(live && !report.Single ? "点击应用，选择日期查看明细" : "点击应用查看时段明细", 12, Muted));
        if (Time)
        {
            double step = span / (Cells * 1000.0);
            string unit = step % 60 == 0 ? $"{step / 60} 分钟" : $"{step:0.##} 秒";
            var k = Line(T("每格 " + unit, 12, Muted), Space(16), T("少", 12, Muted));
            for (int i = 1; i <= 5; i++)
            {
                var chip = Wrap(Space(14), Accent, 3, new(0)); chip.Height = 12; chip.Opacity = i * .2;
                chip.Margin = new(3, 0, 0, 0); k.Children.Add(chip);
            }
            k.Children.Add(Space(4)); k.Children.Add(T("多", 12, Muted)); Right(Key, k);
        }
        else Right(Key, T("同组用时最长的应用为满格", 12, Muted));
    }
    static Grid Columns()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new() { Width = new GridLength(208) });
        g.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new() { Width = new GridLength(126) });
        return g;
    }
    static void At(Grid g, UIElement e, int col) { Grid.SetColumn(e, col); g.Children.Add(e); }
}
