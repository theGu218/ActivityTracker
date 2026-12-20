using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

internal partial class Settings : Window
{
    int page, layout, theme;
    readonly Snapshot initial;
    bool saving;
    bool dark;
    int hue;
    static readonly string[] colors = ["#007D70", "#1D6BC2", "#5655C2", "#8A4DB2", "#BC466D", "#B2571D", "#68723A"];
    static readonly string[] pastels = ["#62D9C3", "#86BBFF", "#AAA8FF", "#D3A1FA", "#F09ABA", "#F4B277", "#B9CB78"];
    static readonly string[] swatches = ["松石绿", "湖水蓝", "靛青", "紫藤", "玫瑰红", "琥珀橙", "橄榄绿"];
    internal static string ColorFor(int hue, bool dark) => dark ? pastels[hue] : colors[hue];
    static readonly string[] looks = ["时间轴", "数据分析", "专注表盘"];
    string Bg => dark ? "#161C26" : "#F5F7FA";
    string Side => dark ? "#111720" : "#ECF1F6";
    string Paper => dark ? "#202937" : "#FFFFFF";
    string Edge => dark ? "#35404F" : "#DEE5EB";
    string rule => dark ? "#323E4E" : "#E9EDF1";
    string Ink => dark ? "#F0F4FA" : "#182637";
    string Hint => dark ? "#ACBBCC" : "#57697E";
    string accent => ColorFor(hue, dark);
    string onAccent => dark ? "#142131" : "#FFFFFF";
    string Tint => dark ? "#30" + accent[1..] : "#1B" + accent[1..];
    static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    static Thickness M(double left = 0, double top = 0, double right = 0, double bottom = 0) => new(left, top, right, bottom);
    static T Place<T>(T e, Thickness m) where T : FrameworkElement { e.Margin = m; return e; }
    TextBlock T(string s, double n = 14, string? fg = null, int weight = 400) => new()
    {
        Text = s,
        FontSize = n,
        FontWeight = FontWeight.FromOpenTypeWeight(weight),
        Foreground = B(fg ?? Ink),
        VerticalAlignment = V.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    new TextBlock Icon(string s, double n = 18, string? fg = null)
    {
        var t = T(s, n, fg); t.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"); return t;
    }
    static StackPanel Stack(params UIElement[] items)
    {
        var p = new StackPanel(); foreach (var e in items) p.Children.Add(e); return p;
    }
    static StackPanel Line(params UIElement[] items) { var p = Stack(items); p.Orientation = Orientation.Horizontal; p.VerticalAlignment = V.Center; return p; }
    static Grid Cols(string sizes, params UIElement[] items)
    {
        var g = new Grid(); int i = 0;
        foreach (var s in sizes.Split(' '))
        {
            g.ColumnDefinitions.Add(new() { Width = s == "*" ? new(1, GridUnitType.Star) : s == "a" ? GridLength.Auto : new(double.Parse(s)) });
            var e = items[i]; Grid.SetColumn(e, i++); g.Children.Add(e);
        }
        return g;
    }
    Border Pad(UIElement e, string? bg = null, double radius = 9, Thickness pad = default, string? edge = null, double stroke = 1) =>
        new()
        {
            Child = e,
            Background = B(bg ?? Paper),
            CornerRadius = new(radius),
            Padding = pad,
            BorderBrush = B(edge ?? "#00000000"),
            BorderThickness = new(edge == null ? 0 : stroke)
        };
    Button Btn(UIElement label, Action action, string help = "", string? bg = null, Thickness padding = default, string? edge = null)
    {
        var b = new Button
        {
            Content = label,
            Background = B(bg ?? "#00000000"),
            Padding = padding,
            BorderThickness = new(edge == null ? 0 : 1),
            BorderBrush = B(edge ?? "#00000000"),
            VerticalAlignment = V.Center
        };
        b.Click += (_, _) => action();
        if (help != "") { b.ToolTip = help; AutomationProperties.SetName(b, help); }
        return b;
    }
    Button Plain(string s, Action a, bool primary = false) => Btn(T(s, 14, primary ? onAccent : Ink, 500), a, "", primary ? accent : Paper, new(16, 7, 16, 7), primary ? null : Edge);
    FrameworkElement Group(params FrameworkElement[] rows)
    {
        var p = Stack(); int i = 0;
        foreach (var row in rows)
        {
            if (i++ > 0) p.Children.Add(new Border { Background = B(rule), Height = 1, Margin = M(58, 0, 20) });
            p.Children.Add(row);
        }
        return Pad(p, Paper, 10, default, Edge);
    }
    FrameworkElement Row(string glyph, string title, string desc, FrameworkElement control)
    {
        var icon = Icon(glyph, 20); icon.Width = 38;
        var info = Stack(T(title, 15, Ink, 500));
        if (desc != "")
        {
            var detail = Place(T(desc, 13, Hint), M(0, 4)); detail.TextWrapping = TextWrapping.Wrap;
            info.Children.Add(detail);
        }
        info.VerticalAlignment = V.Center;
        var g = Cols("38 * a", icon, Place(info, M(0, 0, 16)), control);
        g.Margin = M(20, 12, 20, 12); g.MinHeight = 48;
        return g;
    }
    FrameworkElement Header(string s, string sub = "")
    {
        var title = T(s, 16, Ink, 600);
        return Place(Cols("* a", title, T(sub, 13, Hint)), M(1, 23, 1, 11));
    }
    FrameworkElement Switch(bool enabled, Action<bool> set, string help)
    {
        var dot = new Ellipse
        {
            Width = 13,
            Height = 13,
            Fill = B(enabled ? onAccent : Hint),
            HorizontalAlignment = enabled ? H.Right : H.Left,
            VerticalAlignment = V.Center
        };
        var track = Pad(dot, enabled ? accent : Paper, 14, new Thickness(4), enabled ? accent : Hint);
        track.Width = 44; track.Height = 23;
        return Btn(Line(Place(T(enabled ? "开" : "关", 13, Hint), M(0, 0, 11)), track), () => { set(!enabled); ShowPage(); }, help, null, M(6, 4, 0, 4));
    }
    FrameworkElement Segment(string[] labels, int selected, Action<int> change, string[]? icons = null)
    {
        var bar = Line();
        for (int i = 0; i < labels.Length; i++)
        {
            int k = i; bool active = k == selected; var color = active ? accent : Hint;
            var line = Line();
            if (icons != null) line.Children.Add(Place(Icon(icons[i], 16, color), M(0, 0, 8)));
            line.Children.Add(T(labels[i], 14, color, active ? 600 : 400));
            var b = Btn(line, () => { change(k); ShowPage(); }, labels[i], active ? Paper : Bg, M(14, 6, 14, 6), active ? Edge : null);
            bar.Children.Add(b);
        }
        return Pad(bar, Bg, 8, new Thickness(3));
    }
    FrameworkElement Note(string s, string icon = "\uE946")
    {
        var text = T(s, 13, Hint); text.TextWrapping = TextWrapping.Wrap;
        var glyph = Icon(icon, 15, Hint); glyph.VerticalAlignment = V.Top;
        return Place(Cols("23 *", glyph, text), M(2, 17, 1, 5));
    }
    FrameworkElement Choice(string name, string[] labels, int selected, Action<int> set)
    {
        var label = T(labels[selected]); label.Width = 137;
        return Btn(Line(label, Icon("\uE70D", 12, Hint)), () =>
        {
            var list = Stack();
            for (int i = 0; i < labels.Length; i++)
            {
                int k = i;
                var b = Btn(Cols("* a", T(labels[i], 15), Icon(k == selected ? "\uE73E" : "", 15, accent)),
                    () => { set(k); ShowPage(); }, "", k == selected ? Tint : Paper, new Thickness(14, 10, 14, 10));
                b.HorizontalContentAlignment = H.Stretch; list.Children.Add(b);
            }
            Modal(name, list);
        }, name, Paper, M(13, 8, 13, 8), Edge);
    }
    TextBox Field(string value, string help)
    {
        var f = new TextBox
        {
            Text = value,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(3, 6, 3, 6),
            Background = B(Paper),
            Foreground = B(Ink),
            FontSize = 14,
            CaretBrush = B(accent),
            VerticalContentAlignment = V.Center
        };
        AutomationProperties.SetName(f, help); return f;
    }
    void Modal(string title, FrameworkElement body, string? accept = null, Action? submit = null, double width = 426)
    {
        Dismiss();
        var box = Stack(Place(Cols("* a", T(title, 20, Ink, 600), Btn(Icon("\uE711", 15), Dismiss, "关闭", null, new Thickness(6))), M(0, 0, 0, 18)), body);
        var last = Line(Plain(accept == null ? "关闭" : "取消", Dismiss));
        if (accept != null) last.Children.Add(Place(Plain(accept, () => submit!(), true), M(10)));
        last.HorizontalAlignment = H.Right; last.Margin = M(0, 22);
        box.Children.Add(last);
        var face = Pad(box, Paper, 13, new Thickness(24), Edge); face.Width = width; face.VerticalAlignment = V.Center;
        overlay = new Border { Background = B("#65071221"), Child = face };
        KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
        root.Children.Add(overlay);
        shell.IsEnabled = false;
        face.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
    void Dismiss()
    {
        if (overlay == null) return;
        root.Children.Remove(overlay); overlay = null;
        shell.IsEnabled = true;
    }
    void Info(string title, string text)
    {
        var message = T(text, 14, Hint); message.TextWrapping = TextWrapping.Wrap; message.LineHeight = 24;
        Modal(title, message);
    }
}
