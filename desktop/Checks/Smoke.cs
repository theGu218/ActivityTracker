using System.Diagnostics;
using ActivityTracker;

static class Smoke
{
    public static async Task Run(string exe, bool ui)
    {
        Require(Bridge.CheckId != Guid.Empty, "隔离实例使用独立管道和内存数据库");
        Process Launch(string flags) => Process.Start(new ProcessStartInfo(exe, flags)
            { UseShellExecute = false })!;
        using var agent = Launch("--service");
        void Memory(string phase)
        {
            agent.Refresh();
            Console.WriteLine($"{phase} · 后台工作集 {agent.WorkingSet64 / 1048576.0:F1} MiB，" +
                $"私有 {agent.PrivateMemorySize64 / 1048576.0:F1} MiB，峰值工作集 {agent.PeakWorkingSet64 / 1048576.0:F1} MiB");
        }
        try
        {
            var first = await Bridge.Send(ActionId.Read, 12000);
            Memory("仅托盘");
            Require(first.Display.HiddenApps?.Contains("explorer.exe") == true &&
                    first.Display.HiddenApps.Contains("activitytracker.panel.exe") &&
                    !first.Display.Excluded.Contains("activitytracker.panel.exe"),
                "新托盘默认对资源管理器和看板计时但隐藏，配置通过管道传递");
            var changed = await Bridge.Send(ActionId.SetDisplay, display: first.Display with { Style = 1, Theme = 2 });
            Require(changed.SettingsError == null && (await Bridge.Send(ActionId.Read)).Display is { Style: 1, Theme: 2 },
                "墨夜深色设置通过托盘保存并读回");
            using var second = Launch("--service");
            Require(second.WaitForExit(5000) && second.ExitCode == 0 && first.Agent == agent.Id &&
                    first.Window == 0 && !first.Paused, "静默启动，重复启动复用后台，无窗口");
            await Task.Delay(2200);
            var paused = await Bridge.Send(ActionId.Pause);
            await Task.Delay(1300);
            var still = await Bridge.Send(ActionId.Read);
            Require(paused.Paused && paused.Awake > first.Awake && paused.Awake == still.Awake,
                    "暂停后不再累计");
            var counters = await Bridge.Send(Bridge.ReadCounters);
            Require(counters.Paused && counters.Awake == still.Awake && counters.Focus == still.Focus &&
                counters.Spans.Length == 0 && counters.Background.Length == 0, "秒级读数和暂停总计一致，不传时段");
            await Bridge.Send(ActionId.Resume);
            await Task.Delay(1300);
            Require((await Bridge.Send(ActionId.Read)).Awake > still.Awake, "恢复后继续统计");
            var configured = await Bridge.Send(ActionId.SetAllowlist, allowed: ["Checks.exe"]);
            Require(configured.Allowed.SequenceEqual(["checks.exe"]), "通过管道更新挂机名单");
            await Task.Delay(3300);
            var live = await Bridge.Send(ActionId.Read);
            Require(live.Background.Any(s => s.App == "checks.exe" && !s.Audio && s.Duration > 0),
                    "后台采集真实测试进程并通过快照返回独立时段");
            var cleared = await Bridge.Send(ActionId.SetAllowlist, allowed: []);
            Require(cleared.Allowed.Length == 0, "清空名单无需重启");
            if (ui)
            {
                using var open = Launch("");
                Require(open.WaitForExit(8000) && open.ExitCode == 0, "重复双击唤起桌面看板");
                var shown = await Bridge.Send(ActionId.Read);
                Require(shown.Window > 0 && shown.Agent == agent.Id, "窗口独立运行");
                using var panel = Process.GetProcessById(shown.Window);
                _ = panel.SafeHandle; // 退出前保留句柄，之后才能读取退出码。
                for (int i = 0; i < 100 && panel.MainWindowHandle == 0; i++)
                {
                    await Task.Delay(100);
                    panel.Refresh();
                }
                var again = await Bridge.Send(ActionId.Show);
                Require(again.Window == panel.Id && panel.MainWindowHandle != 0, "重复打开复用同一个窗口");
                await Task.Delay(2200);
                Memory("看板打开");
                Require(panel.CloseMainWindow() && panel.WaitForExit(6000) && panel.ExitCode == 0,
                        "关闭窗口后界面进程正常释放");
                var closed = await Bridge.Send(ActionId.Read);
                await Task.Delay(2300);
                Require(closed.Window == 0 && (await Bridge.Send(ActionId.Read)).Awake > closed.Awake,
                        "关闭看板后后台继续记录");
            }
            Memory(ui ? "看板关闭后" : "测试结束");
            Require(agent.WorkingSet64 < 80 * 1048576L, "后台工作集低于 80 MiB");
        }
        finally
        {
            if (!agent.HasExited)
            {
                try { await Bridge.Send(ActionId.Exit); }
                finally { if (!agent.WaitForExit(6000)) agent.Kill(true); }
            }
        }
        Require(agent.ExitCode == 0, "正常退出");
    }

    private static void Require(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("通过  " + name);
    }
}
