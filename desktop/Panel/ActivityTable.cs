using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Automation;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

public partial class Dashboard
{
    static readonly FontFamily Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    int zoom, offset;
    bool ranked;
    Overview report => model!;
    DateOnly first => report.Range.First;
    DateOnly last => report.Range.Last;
    long start, span;
    const double NameWidth = 145;
    bool Time => report.Single && !ranked;
    Look look => Look.For(model?.Data.Display.Style ?? 0, dark);
    int hue => model?.Data.Display.Hue ?? 0;
    string Ink => look.Ink;
    string Muted => look.Muted;
    string Accent => look.Accents[hue];
    string Strong => look.StrongColors[hue];
    string Rule => look.Line;
    string Paper => look.Card;
    string Soft => look.Chip;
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
            var b = Btn(T(names[i], 13, i == choice ? Strong : Muted, i == choice ? 650 : 500), names[i], () => set(k));
            b.Padding = new Thickness(10, 4, 10, 5);
            if (i == choice) b.Background = B(Paper);
            host.Children.Add(b);
        }
        return Wrap(host, Soft, 9, new(3));
    }
    void InitializeTimeline()
    {
        Icon = new DrawingImage(new DrawingGroup
        {
            Children ={
            new GeometryDrawing(B("#087D70"),null,new RectangleGeometry(new Rect(0,0,32,32),8,8)),
            new GeometryDrawing(null,new Pen(Brushes.White,2.4),new EllipseGeometry(new Point(16,16),10,10)),
            new GeometryDrawing(null,new Pen(Brushes.White,2.4),Geometry.Parse("M16,9 L16,16 22,16"))
        }
        });
        Root.SizeChanged += (_, _) => fitDetails?.Invoke();
        Overlay.IsVisibleChanged += (_, _) =>
        {
            KeyboardNavigation.SetTabNavigation(OverviewPage, Overlay.IsVisible ? KeyboardNavigationMode.None : KeyboardNavigationMode.Continue);
            if (!Overlay.IsVisible)
            {
                fitDetails = null;
                Details.Children.Clear();
            }
        };
        Rows.SizeChanged += (_, _) => AlignHeader();
    }

    readonly List<TextBlock> values = [];
    Ellipse ratioRing = null!;
    const double RingLength = 46 * Math.PI / 6;

    void UpdateCounters(Snapshot current)
    {
        double ratio = current.Awake <= 0 ? 0 : Math.Clamp((double)current.Focus / current.Awake, 0, 1);
        values[0].Text = Overview.Duration(current.Focus);
        values[1].Text = Overview.Duration(Math.Max(0, current.Awake - current.Focus));
        values[2].Text = Overview.Duration(current.Awake);
        values[3].Text = current.Awake > 0 ? ratio.ToString("P0") : "—";
        ratioRing.StrokeDashArray = new DoubleCollection([RingLength * ratio, RingLength * 2]);
    }

    void RenderTimeline()
    {
        Stats.Children.Clear();
        values.Clear();
        Stat("前台使用", report.Focus, Accent, "\uE7F4");
        Stat("闲置时间", report.Idle, Ink, "\uE916");
        Stat("记录总时长", report.Awake, Ink, "\uE823");
        Stat("使用占比", report.Data.Awake > 0 ? report.Ratio.ToString("P0") : "—", Ink, null);
        Table();
    }
    void Stat(string name, string value, string color, string? icon)
    {
        var label = T(name, 13, Muted, 500);
        var number = T(value, value.Length > 8 ? 24 : 28, color, 600);
        values.Add(number);
        number.FontFamily = new("Segoe UI Variable Display, Segoe UI");
        number.Margin = new(0, 4, 0, 0);
        var row = Line();
        if (icon == null)
        {
            var ring = new Grid { Height = 52, Width = 52 };
            ring.Children.Add(new Ellipse { Stroke = B(Soft), StrokeThickness = 6 });
            ring.Children.Add(ratioRing = new Ellipse
            {
                Stroke = B(Accent),
                StrokeThickness = 6,
                StrokeDashArray = new DoubleCollection([RingLength * report.Ratio, RingLength * 2]),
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
        if (Axis.Children.Count == 1 && Rows.ActualWidth > 24 && Axis.Children[0] is Grid g)
        {
            g.HorizontalAlignment = HorizontalAlignment.Left;
            g.Width = Rows.ActualWidth - 24;
        }
    }
    void Dismiss(object sender, RoutedEventArgs e) => Overlay.Visibility = Visibility.Collapsed;
    static string Clock(long ms, bool seconds = false) => DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString(seconds ? "HH:mm:ss" : "HH:mm");

    void Table()
    {
        foreach (Panel p in new Panel[] { Actions, Axis, Rows, Key }) p.Children.Clear();
        Actions.Children.Add(T("应用活动", 18, Ink, 650));
        if (report.IsEmpty)
        {
            var message = report.HiddenFocus > 0 ? "这段时间只使用了已隐藏的应用，用时已计入上方总计" : "这段时间暂无应用记录";
            Rows.Children.Add(Wrap(T(message, 15, Muted), Paper, 0, new(22, 30, 0, 30)));
            return;
        }
        if (report.Single)
        {
            Right(Actions, Segment(["时间轴", "按时长"], ranked ? 1 : 0, i => { ranked = i == 1; Table(); }));
            if (Time)
            {
                var (origin, length) = LiveBounds(report);
                span = length >> zoom;
                start = origin + offset * span / 2;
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
        var axis = Columns(); axis.Margin = new(16, 0, 8, 0);
        axis.Children.Add(T($"前台应用   {report.Rows.Length}", 13, Muted, 600));
        var labels = new Canvas { ClipToBounds = false };
        if (Time)
        {
            labels.SizeChanged += (_, _) =>
            {
                labels.Children.Clear();
                double width = labels.ActualWidth;
                if (width < 40) return;
                bool precise = span < 3600000 && span % 60000 != 0;
                int count = Math.Clamp((int)(width / (precise ? 76 : 56)), 1, 4);
                long minutes = span / 60000;
                if (minutes >= 60 && minutes % 60 == 0)
                    while (count > 2 && minutes / 60 % count != 0) count--;
                for (int i = 0; i <= count; i++)
                {
                    long at = start + span * i / count;
                    string label = Clock(at, precise);
                    if (i == count && label is "00:00" or "00:00:00") label = precise ? "24:00:00" : "24:00";
                    var text = T(label, 12, Muted, 500);
                    text.FontFamily = new(look.Digits);
                    text.Measure(new Size(100, 32));
                    double x = width * i / count - text.DesiredSize.Width / 2;
                    Canvas.SetLeft(text, Math.Clamp(x, 0, Math.Max(0, width - text.DesiredSize.Width)));
                    Canvas.SetTop(text, (labels.ActualHeight - text.DesiredSize.Height) / 2);
                    labels.Children.Add(text);
                }
            };
            At(axis, labels, 1);
        }
        else At(axis, T("组内时长对比", 12, Muted), 1);
        var duration = T("总时长 ↓", 13, Muted, 600); duration.HorizontalAlignment = H.Right;
        At(axis, duration, 2); Axis.Children.Add(axis); AlignHeader();
        for (int i = 0; i < report.SummaryRows.Length; i++) AddRow(report.SummaryRows[i]);
        if (briefExpanded)
            for (int i = 0; i < report.Brief.Length; i++)
                AddRow(report.Brief[i], true);
        if (report.Rows.Length == 0)
            Rows.Children.Add(Wrap(T(report.HiddenFocus > 0 ? "前台应用已隐藏，用时已计入上方总计" : "没有前台使用记录", 14, Muted), Paper, 0, new(22, 18, 0, 18)));
        if (report.Companions.Length > 0) Rows.Children.Add(new Border
        {
            Background = (Brush)Resources["Subtle"],
            Padding = new(22, 10, 0, 10),
            Child = T("后台伴随    ·    单独计时，不计入前台使用", 13, Muted, 600)
        });
        foreach (var r in report.Companions) AddRow(r);
        Key.Children.Add(T(!report.Single ? "点击应用，选择日期查看每小时用时" : "点击应用查看每小时用时", 12, Muted));
        Right(Key, T(Time ? "悬停查看时段" : "同组用时最长的应用为满格", 12, Muted));
    }
    static Grid Columns()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new() { Width = new GridLength(NameWidth) });
        g.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new() { Width = new GridLength(111) });
        return g;
    }
    static void At(Grid g, UIElement e, int col) { Grid.SetColumn(e, col); g.Children.Add(e); }
}
