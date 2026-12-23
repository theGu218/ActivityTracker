using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ActivityTracker;

// 仅在隔离管道上运行正式看板，验证过程不连接真实托盘。
static partial class Program
{
    [STAThread]
    static void Main()
    {
        Environment.SetEnvironmentVariable("ACTIVITYTRACKER_CHECK", Guid.NewGuid().ToString("N"));
        Require(Bridge.CheckId != Guid.Empty, "验证实例必须隔离");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var output = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "verification", Guid.NewGuid().ToString("N")));
        var result = Path.Combine(output.FullName, "result.txt");
        app.Startup += async (_, _) =>
        {
            try
            {
                VerifyDensity();
                await VerifyDashboard(output.FullName);
                File.WriteAllText(result, "通过");
                app.Shutdown(0);
            }
            catch (Exception e)
            {
                File.WriteAllText(result, e.ToString());
                app.Shutdown(1);
            }
        };
        Environment.ExitCode = app.Run();
    }

    static void Require(bool ok, string step)
    {
        if (!ok) throw new Exception(step);
    }

    static void Click(Button button)
    {
        Require(button.IsEnabled && button.IsVisible, $"按钮不可用 {button.ToolTip}");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    static async Task Until(Func<bool> done, string step)
    {
        for (int i = 0; i < 250 && !done(); i++) await Task.Delay(20);
        Require(done(), step);
    }

    static void Capture(Dashboard view, string output, string file)
    {
        var root = view.Root;
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var stream = File.Create(Path.Combine(output, file + ".png"));
        encoder.Save(stream);
    }

    static void VerifyDensity()
    {
        for (int i = 0; i < 50; i++)
        {
            var d = DateOnly.FromDateTime(DateTime.Today).AddDays(-i); var s = Samples.Load(d, d);
            var a = new DateTimeOffset(d.ToDateTime(new TimeOnly(8, 0))).ToUnixTimeMilliseconds();
            foreach (var r in s.Rows.Concat(s.Companions))
            {
                var hours = HourlyUsage.Split(d, r.Spans);
                Require(hours.Length == 24 && hours.Sum() == r.Duration, "每小时合计应与单日总时长一致");
                for (int z = 0; z <= 4; z++)
                {
                    long sum = 0;
                    for (int k = 0; k < (1 << z); k++)
                    {
                        var size = 32400000L >> z;
                        var groups = Density.Cells(r.Spans, a + size * k, a + size * (k + 1), 60).ToArray();
                        Require(groups.All(c => c.Used > 0 && c.Used <= c.Until - c.At), "时间格越界");
                        sum += groups.Sum(c => c.Used);
                    }
                    Require(sum == r.Duration, $"时长不一致 {d} {r.App} {z} {sum} {r.Duration}");
                }
            }
        }
    }
}
