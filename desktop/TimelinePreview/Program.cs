using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace ActivityTracker;

partial class Review
{
    [STAThread]
    static void Main(string[] args)
    {
        var app = new Application();
        bool verify = args.Contains("--verify");
        if (verify) Environment.SetEnvironmentVariable("ACTIVITYTRACKER_CHECK", Guid.NewGuid().ToString("N"));
        // 截图始终只使用示例，不能把真实报表写入验证目录。
        var view = new Review(!verify && args.Contains("--live"));
        if (!verify) { app.Run(view); return; }
        var output = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "verification", Guid.NewGuid().ToString("N")));
        var result = Path.Combine(output.FullName, "result.txt");
        view.ShowInTaskbar = false; view.ShowActivated = false; view.WindowStartupLocation = WindowStartupLocation.Manual;
        view.Left = -31000; view.Top = -31000;
        view.Loaded += async (_, _) =>
        {
            await System.Windows.Threading.Dispatcher.Yield();
            try
            {
                view.Verify(output.FullName);
                await view.VerifyLiveAsync(output.FullName);
                File.WriteAllText(result, "通过");
            }
            catch (Exception e) { File.WriteAllText(result, e.ToString()); Environment.ExitCode = 1; }
            finally { view.Close(); }
        };
        app.Run(view);
    }

    static void Require(bool ok, string step)
    {
        if (!ok) throw new Exception(step);
    }

    void SaveImage(string output, string file)
    {
        Root.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)Root.ActualWidth, (int)Root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(Root);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var stream = File.Create(Path.Combine(output, file + ".png")); encoder.Save(stream);
    }

    void Verify(string output)
    {
        void Capture(string file) => SaveImage(output, file);
        for (int i = 0; i < 50; i++)
        {
            var d = Today.AddDays(-i); var s = Samples.Load(d, d);
            var a = new DateTimeOffset(d.ToDateTime(new TimeOnly(8, 0))).ToUnixTimeMilliseconds();
            foreach (var r in s.Rows.Concat(s.Companions))
            {
                for (int z = 0; z <= 4; z++)
                {
                    long sum = 0;
                    for (int k = 0; k < (1 << z); k++)
                    {
                        var size = 32400000L >> z;
                        var groups = Density.Cells(r.Spans, a + size * k, a + size * (k + 1), CellCount(z)).ToArray();
                        Require(groups.All(c => c.Used > 0 && c.Used <= c.Until - c.At), "时间格越界");
                        sum += groups.Sum(c => c.Used);
                    }
                    Require(sum == r.Duration, $"时长不一致 {d} {r.App} {z} {sum} {r.Duration}");
                }
            }
        }
        Capture("today");
        var origin = Axis.TranslatePoint(new(), Root).Y;
        Scroll.ScrollToBottom(); Capture("scrolled"); Require(Scroll.VerticalOffset > 0 && Axis.TranslatePoint(new(), Root).Y == origin, "固定表头");
        Scroll.ScrollToTop(); SetZoom(2); Capture("zoom"); SetZoom(0);
        ShowDetails(report.Rows[0], Colors[0]); Capture("detail"); Overlay.Visibility = Visibility.Collapsed;
        Theme(); Capture("dark");
        ranked = true; Table(); Capture("ranked");
        period = 1; LoadData(); Move(-1); Require(first.DayOfWeek == DayOfWeek.Monday && last.DayNumber - first.DayNumber == 6, "周");
        period = 2; LoadData(); Move(-1); Require(first.Day == 1 && last.AddDays(1).Day == 1, "月");
        Width = 880; Height = 610; period = 0; ranked = false; LoadData(); Capture("small");
    }
}
