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
                VerifyTimeline();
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

    static void Capture(FrameworkElement root, string output, string file)
    {
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var stream = File.Create(Path.Combine(output, file + ".png"));
        encoder.Save(stream);
    }

    static void VerifyTimeline()
    {
        Bar[] switches = [new(0, 1000), new(1200, 800), new(5000, 100)];
        var joined = TimelineRuns.Visible(switches, 100, 100000, 400).ToArray();
        Require(joined.Length == 2 && joined[0] == new TimeRun(100, 2000, 1700, 2),
            "紧邻时段合并显示，裁剪边界且不计空隙");
        Require(TimelineRuns.Visible(switches, 0, 1800, 400).Count() == 2, "放大后分开显示");
        var visits = Enumerable.Range(0, 10).Select(i => new Bar(i * 240000, 20000)).ToArray();
        var sparse = TimelineRuns.Visible(visits, 0, 9 * 3600000, 350).ToArray();
        Require(sparse.Length == 10 && sparse.All(r => r.Used == 20000 && r.End - r.Start == r.Used),
            "每四分钟打开二十秒，不能连成三十六分钟的色条");
        Require(sparse[0].Opacity(90000) < .5 && sparse[0].Opacity(1000) == 1 &&
            joined[0].Opacity(250) is > .5 and < 1, "零散访问较浅，连续使用保持实色");
        Require(TimelineRuns.Visible([new(0, 1000), new(61000, 1000)], 0, 86400000, 200).Count() == 2,
            "间隔满一分钟始终分开");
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
                        var groups = TimelineRuns.Visible(r.Spans.OrderBy(x => x.Start).ToArray(),
                            a + size * k, a + size * (k + 1), 320).ToArray();
                        Require(groups.All(c => c.Used > 0 && c.Used <= c.End - c.Start), "色条越界");
                        sum += groups.Sum(c => c.Used);
                    }
                    Require(sum == r.Duration, $"时长不一致 {d} {r.App} {z} {sum} {r.Duration}");
                }
            }
        }
    }
}
