namespace ActivityTracker;

// 一天内只有一个前台应用。用长时段、密集切换和长空档覆盖三种常见情况。
static class Samples
{
    static readonly string[] Keys = ["code.exe","msedge.exe","notepad.exe","wechat","explorer.exe",
        "slides.exe","mail.exe","terminal.exe","photos.exe","calc.exe","cloudmusic.exe","mumu"];
    static readonly AppLabel[] Labels = [
        new("Visual Studio Code","开发"), new("Microsoft Edge","浏览器"),new("记事本","办公"),
        new("微信","社交"),new("文件资源管理器","系统"),new("演示文稿","办公"),new("邮件","办公"),
        new("终端","开发"),new("照片","图像"),new("计算器","工具"),new("网易云音乐","娱乐"),new("MuMu 模拟器","游戏")];
    public static Overview Load(DateOnly first, DateOnly last)
    {
        var spans = new List<FocusSpan>();
        var bg = new List<BackgroundSpan>();
        long awake = 0;
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            var rand = new Random(day.DayNumber);
            long origin = new DateTimeOffset(day.ToDateTime(new(8, 0))).ToUnixTimeMilliseconds();
            long at = origin + rand.Next(9, 34) * 60000L;
            void Use(int id, int seconds)
            {
                spans.Add(new(Keys[id], at, seconds * 1000L, true));
                at += seconds * 1000L;
            }
            void Switch(int count, int a, int b)
            {
                for (int n = 0; n < count; n++)
                {
                    Use(a, rand.Next(15, 90)); Use(b, rand.Next(10, 55));
                    if (n % 3 == 0) Use(rand.Next(3, 10), rand.Next(6, 32));
                }
            }
            Use(4, 93); Use(6, 446); Use(1, 842); Switch(18, 0, 1); Use(0, rand.Next(1150, 2000));
            at += 540000; Use(3, 397); Use(1, 1154); Use(2, 847); Switch(9, 2, 3);
            Use(5, 1113); Use(4, 321); Use(1, 623); Use(8, 248); Use(6, 203);
            at = Math.Max(at + 2400000, origin + 5 * 3600000 + rand.Next(5, 30) * 60000);
            Use(1, rand.Next(690, 1100)); Use(0, rand.Next(1460, 2120)); Switch(15, 0, 7);
            Use(4, 207); Use(2, 672); Use(3, 499); at += rand.Next(700, 1000) * 1000;
            Use(9, 102); Use(5, 745); Use(2, 483); Switch(10, 1, 3); Use(0, 989); Use(6, 273);
            bg.Add(new(Keys[10], origin + 3600000, 7545000, true));
            bg.Add(new(Keys[10], origin + 19500000, 4512000, true));
            bg.Add(new(Keys[11], origin + 20600000, 6520000, false));
            awake += Math.Max(at, origin + 27120000) - origin;
        }
        var settings = new DisplayOptions { Labels = Keys.Zip(Labels).ToDictionary(x => x.First, x => x.Second) };
        return new Overview(new Snapshot(0, 0, false, false, awake, spans.Sum(x => x.Duration), spans.ToArray())
        {
            Range = new(first, last),
            Background = bg.ToArray(),
            Display = settings
        });
    }
}

record Cell(long At, long Until, long Used, Bar[] Parts);
static class Density
{
    // 按显示宽度划分时间格，跨格的部分分别相交，保留原始记录供明细使用。
    public static IEnumerable<Cell> Cells(Bar[] bars, long left, long right, int count)
    {
        var parts = new List<Bar>?[count];
        long span = right - left;
        long Edge(int i) => left + span * i / count;
        foreach (var b in bars)
        {
            long a = Math.Max(b.Start, left), z = Math.Min(b.Start + b.Duration, right);
            if (a >= z) continue;
            for (int i = (int)(((a - left + 1) * count - 1) / span); i < count && Edge(i) < z; i++)
                (parts[i] ??= []).Add(b);
        }
        for (int i = 0; i < count; i++)
        {
            if (parts[i] is not { } p) continue;
            var a = Edge(i); var z = Edge(i + 1);
            yield return new(a, z, p.Sum(b => Math.Min(z, b.Start + b.Duration) - Math.Max(a, b.Start)), p.ToArray());
        }
    }
}
