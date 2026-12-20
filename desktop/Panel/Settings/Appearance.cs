using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

partial class Settings
{
    FrameworkElement Personal()
    {
        var cards = new FrameworkElement[3];
        string[] details = ["查看一天中的应用切换", "对比趋势和分类占比", "聚焦专注时长与占比"];
        for (int i = 0; i < 3; i++)
        {
            int k = i; bool active = layout == k;
            var image = new Viewbox { Child = Mini(i), Stretch = Stretch.Uniform };
            var mark = Pad(active ? Icon("\uE73E", 12, onAccent) : new Grid(), active ? accent : Paper, 13, new Thickness(4), active ? accent : Hint);
            mark.Width = mark.Height = 22;
            var label = Place(Cols("* a", T(looks[i], 16, Ink, 600), mark), M(7, 13, 6, 5));
            var card = Pad(Stack(Pad(image, Bg, 6, new Thickness(0), Edge), label, Place(T(details[i], 13, Hint), M(7, 0, 0, 7))),
                Paper, 11, new Thickness(active ? 9 : 10), active ? accent : Edge, active ? 2 : 1);
            var btn = Btn(card, () => { layout = k; ShowPage(); }, looks[i]);
            btn.HorizontalContentAlignment = H.Stretch;
            cards[i] = btn;
        }
        var palette = Line();
        for (int i = 0; i < colors.Length; i++)
        {
            int k = i;
            var shell = Pad(new Grid(), i == hue ? accent : "#00000000", 21, new Thickness(2));
            var swatch = Pad(i == hue ? Icon("\uE73E", 14, onAccent) : new Grid(), dark ? pastels[i] : colors[i], 18, new Thickness(6), Paper, 2);
            swatch.Width = swatch.Height = 34; shell.Child = swatch;
            var button = Btn(shell, () => { hue = k; ShowPage(); }, swatches[i]); button.Margin = M(8);
            palette.Children.Add(button);
        }
        return Stack(Header("看板布局", "切换布局会保留当前日期范围"),
            Cols("* 14 * 14 *", cards[0], new Grid(), cards[1], new Grid(), cards[2]),
            Header("外观"),
            Group(Row("\uE793", "颜色模式", "看板和设置中心使用相同的模式",
                Segment(["跟随系统", "浅色", "深色"], theme, n => theme = n, ["\uE7F4", "\uE706", "\uE708"])),
                Row("\uE790", "强调色", swatches[hue], palette)),
            Header("预览"),
            Group(Row("\uE823", "今日专注", "示例数据，切换布局和颜色即可预览",
                Line(Place(T("03:00:00", 23, accent, 600), M(0, 0, 20)),
                Plain("查看" + looks[layout], PreviewLayout, true)))));
    }
    void PreviewLayout()
    {
        var art = new Viewbox { Child = Mini(layout), MaxHeight = 350 };
        Modal(looks[layout] + "布局预览", Stack(Pad(art, Bg, 8, default, Edge), Note("示意数据仅用于预览配色和版式。")), width: 654);
    }
    Canvas Mini(int n)
    {
        var c = new Canvas { Width = 250, Height = 147, Background = B(n == 1 ? Bg : Paper), ClipToBounds = true };
        void Put(UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }
        void R(double x, double y, double w, double h, string color, double r = 0)
        {
            Put(new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = B(color) }, x, y);
        }
        void Text(string s, double x, double y, double fs, string fg, int w = 600) { var t = T(s, fs, fg, w); t.FontFamily = new("Segoe UI"); Put(t, x, y); }
        void Arc(double x, double y, double radius, double a, double b, string ink, double weight)
        {
            Point P(double deg) => new(x + radius * Math.Sin(deg * Math.PI / 180), y - radius * Math.Cos(deg * Math.PI / 180));
            var f = new PathFigure { StartPoint = P(a) };
            f.Segments.Add(new ArcSegment(P(b), new Size(radius, radius), 0, b - a > 180, SweepDirection.Clockwise, true));
            Put(new System.Windows.Shapes.Path { Data = new PathGeometry([f]), Stroke = B(ink), StrokeThickness = weight }, 0, 0);
        }
        string blue = dark ? "#81ABFF" : "#5A85DC", purple = dark ? "#BF9AFA" : "#9362CF", faint = dark ? "#435268" : "#CCD6E0";
        string alt = dark ? "#FFBD78" : "#DF9135";
        if (n < 2)
        {
            double w = n == 0 ? 43 : 18;
            R(0, 0, w, 147, n == 0 ? Side : "#232B49");
            R(5, 7, 8, 8, accent, 3); Arc(9, 11, 2.5, 0, 359, onAccent, 0.9);
            if (n == 0) R(16, 10, 22, 2.5, Ink, 1);
            for (int j = 0; j < 5; j++)
            {
                int y = 27 + 13 * j;
                if (j == n) R(3, y - 3, w - 6, 10, accent, 2);
                R(7, y, 4, 4, j == n ? onAccent : faint, 1);
                if (n == 0) R(15, y + 1, 16 + (j % 2) * 5, 2.5, j == n ? onAccent : Hint, 1);
            }
            R(w + 8, 10, 29, 4, Ink, 2);
            R(194, 10, 4, 4, accent, 2); R(201, 11, 15, 2, faint); R(220, 8, 22, 7, Side, 2);
        }
        if (n == 0)
        {
            string[] times = ["03:00", "01:00", "04:00"];
            for (int i = 0; i < 3; i++)
            {
                R(53 + i * 47, 26, 16, 2.4, faint, 1);
                Text(times[i], 53 + i * 47, 30, 9.5, i == 0 ? accent : Ink);
            }
            for (int j = 0; j < 15; j++) R(197 + j * 3, 29, 1.7, 10, j < 11 ? accent : Edge, 1);
            R(53, 49, 186, 1, rule); R(53, 57, 22, 3, Ink);
            for (int j = 0; j < 5; j++) R(99 + j * 29, 58, 9, 2, faint);
            for (int i = 0; i < 4; i++)
            {
                double y = 68 + i * 13 + (i > 1 ? 12 : 0);
                string col = new[] { accent, blue, blue, purple }[i]; R(54, y, 6, 6, col, 2); R(63, y + 2, i % 2 == 0 ? 29 : 20, 2, Hint, 1);
                R(103, y, 115, 6, Side, 2); R(103 + new[] { 0, 57, 0, 28 }[i], y, new[] { 57, 29, 115, 87 }[i], 6, col, 2);
                R(225, y + 2, 14, 2, Ink, 1);
            }
            R(53, 95, 186, 1, rule); R(54, 134, 185, 6, Bg, 2);
        }
        if (n == 1)
        {
            foreach (int y in new[] { 23, 95 })
            {
                R(26, y, 126, y == 23 ? 66 : 45, Paper, 4); R(157, y, 85, y == 23 ? 66 : 45, Paper, 4);
                R(32, y + 6, 22, 3, Ink, 1); R(164, y + 6, 21, 3, Ink, 1);
            }
            Text("03:00", 32, 36, 8, Ink);
            for (int i = 0; i < 3; i++) R(35, 51 + 13 * i, 108, 0.7, Edge);
            for (int j = 0; j < 7; j++)
            {
                int h = new[] { 19, 28, 13, 30, 23, 8, 18 }[j];
                R(39 + j * 15, 77 - h, 8, h, j == 6 ? accent : "#68" + accent[1..], 2);
            }
            Arc(199, 55, 17, 1, 238, accent, 6); Arc(199, 55, 17, 242, 359, blue, 6); Text("3 h", 193, 50, 8, Ink);
            for (int i = 0; i < 2; i++)
            {
                int y = 112 + i * 12;
                R(33, y, 6, 6, i == 0 ? accent : blue, 2); R(43, y + 2, 28, 2, Hint, 1); R(78, y + 1, 37 - i * 18, 4, i == 0 ? accent : blue, 2);
                R(132, y + 2, 11, 2, Hint); R(164, y, 6, 6, i == 0 ? blue : purple, 2); R(175, y + 2, 28, 2, Hint, 1); R(222, y + 2, 13, 2, Hint);
            }
        }
        if (n == 2)
        {
            for (int j = 0; j < 4; j++) R(48 + 38 * j, 10, 28, 4, j == 2 ? accent : faint, 2);
            R(12, 24, 226, 1, rule); R(12, 34, 30, 4, Ink, 2); R(207, 34, 31, 4, Side, 2);
            Arc(61, 91, 33, 225, 359, accent, 6); Arc(61, 91, 33, 361, 426, alt, 6); Arc(61, 91, 33, 428, 495, Edge, 6);
            for (int i = 0; i <= 24; i++) Arc(61, 91, 41, 225 + i * 11.25, 226.4 + i * 11.25, Hint, i % 6 == 0 ? 4 : 1.7);
            Text("03:00", 44, 80, 14, Ink); Text("75%", 55, 99, 6, accent);
            R(33, 135, 56, 2.5, faint, 1); R(119, 48, 1, 86, rule);
            for (int i = 0; i < 4; i++)
            {
                int y = 57 + i * 19 + (i > 1 ? 10 : 0); string color = new[] { accent, alt, blue, purple }[i];
                R(131, y, 8, 8, color, 2); R(143, y + 1, 27, 2.4, Ink, 1); R(143, y + 6, 17, 1.9, faint);
                R(219, y, 16, 2, Ink); R(189, y + 6, 46, 2.5, Edge, 1); R(189, y + 6, new[] { 23, 12, 46, 35 }[i], 2.5, color, 1);
            }
            R(131, 92, 104, 1, rule);
        }
        return c;
    }
}
