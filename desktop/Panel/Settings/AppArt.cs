using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

using ShapePath = System.Windows.Shapes.Path;

namespace ActivityTracker;

internal static class AppArt
{
    internal static int Index(string key) => key switch
    {
        "code.exe" => 0,
        "msedge.exe" => 1,
        "cloudmusic.exe" => 2,
        "mumu" => 3,
        _ => -1
    };

    internal static Canvas Create(int index, double size)
    {
        var c = new Canvas
        {
            Width = 32,
            Height = 32,
            LayoutTransform = new ScaleTransform(size / 32, size / 32),
            HorizontalAlignment = H.Left,
            VerticalAlignment = V.Center
        };
        static Brush Ink(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        void Draw(string path, string color) => c.Children.Add(new ShapePath { Data = Geometry.Parse(path), Fill = Ink(color) });
        switch (index)
        {
            case 0:
                Draw("M 2,9 L 6,6 23,20 23,28 Z", "#1476BC");
                Draw("M 2,23 L 6,26 27,9 22,2 Z", "#008AE4");
                Draw("M 22,2 L 30,5 30,27 22,30 Z", "#23ACF5");
                Draw("M 6,6 L 2,9 2,23 6,26 6,21 4,20 4,12 6,11 Z", "#1376B8");
                break;
            case 1:
                Draw("M 1,16 C 1,-3 29,-5 31,14 C 31,20 24,21 21,17 C 24,10 9,8 8,19 L 2,21Z", "#12B3CB");
                Draw("M 1,16 C 3,5 19,3 22,15 C 19,11 12,12 12,17 C 12,26 26,25 30,21 C 21,39 -1,31 1,16 Z", "#147BD7");
                Draw("M 12,16 C 10,23 22,26 30,21 C 27,30 12,34 8,23 C 7,20 8,17 12,16 Z", "#1553A5");
                Draw("M 2,10 C 7,-2 27,-2 30,11 C 27,6 23,7 20,10 C 15,5 8,5 2,10Z", "#15C68F"); break;
            case 2:
                c.Children.Add(new Ellipse { Width = 32, Height = 32, Fill = Ink("#ED3B45") });
                Draw("M 19,4 Q 14,5 14,10 L 14,14 C 7,17 12,24 17,20 Q 19,18 17,15 C 23,15 24,23 16,24 C 5,24 5,11 12,10 L 12,8 C 2,9 1,26 16,27 C 29,26 28,11 17,12 Q 15,7 20,7Z M 15,16 Q 17,19 14,19 Q 12,18 15,16 Z", "#FFFFFF"); break;
            case 3:
                c.Children.Add(new Rectangle { Width = 32, Height = 32, RadiusX = 8, RadiusY = 8, Fill = Ink("#376DFA") });
                Draw("M 5,23 L 5,9 Q 6,6 9,9 L 16,16 23,9 Q 26,6 27,9 L 27,23 23,23 23,15 16,22 9,15 9,23Z", "#FFFFFF");
                Draw("M 11,8 L 16,13 21,8Z", "#68EDE0"); break;
        }
        return c;
    }
}
