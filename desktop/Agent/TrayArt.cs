using System.Runtime.InteropServices;

namespace ActivityTracker;

internal static class TrayArt
{
    [DllImport("user32")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] private static extern bool IsIconic(nint window);
    [DllImport("user32")] private static extern bool ShowWindowAsync(nint window, int command);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint window);

    public static void Activate(nint window)
    {
        if (window == 0) return;
        if (IsIconic(window)) ShowWindowAsync(window, 9);
        SetForegroundWindow(window);
    }

    public static Icon Make()
    {
        using var bitmap = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var teal = new SolidBrush(Color.FromArgb(0, 130, 113));
        g.FillEllipse(teal, 0, 0, 32, 32);
        using var pen = new Pen(Color.White, 3);
        g.DrawArc(pen, 6, 6, 20, 20, -45, 315);
        g.DrawLines(pen, new Point[] { new(16, 9), new(16, 16), new(22, 19) });
        var handle = bitmap.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }
}
