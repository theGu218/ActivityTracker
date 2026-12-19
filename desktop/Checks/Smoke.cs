using System.Diagnostics;
using ActivityTracker;

static class Smoke
{
    public static async Task Run(string exe, bool ui)
    {
        Environment.SetEnvironmentVariable("ACTIVITYTRACKER_CHECK", Guid.NewGuid().ToString("N"));
        Process Launch(string flags) => Process.Start(new ProcessStartInfo(exe, flags)
            { UseShellExecute = false })!;
        using var agent = Launch("--service");
        try
        {
            var first = await Bridge.Send(ActionId.Read, 12000);
            using var second = Launch("--service");
            Require(second.WaitForExit(5000) && second.ExitCode == 0 && first.Agent == agent.Id &&
                    first.Window == 0 && !first.Paused, "静默启动，重复启动复用后台，无窗口");
            await Task.Delay(2200);
            var paused = await Bridge.Send(ActionId.Pause);
            await Task.Delay(1300);
            var still = await Bridge.Send(ActionId.Read);
            Require(paused.Paused && paused.Awake > first.Awake && paused.Awake == still.Awake,
                    "暂停后不再累计");
            await Bridge.Send(ActionId.Resume);
            await Task.Delay(1300);
            Require((await Bridge.Send(ActionId.Read)).Awake > still.Awake, "恢复后继续统计");
            agent.Refresh();
            Console.WriteLine($"后台工作集 {agent.WorkingSet64 / 1048576.0:F1} MiB，私有 {agent.PrivateMemorySize64 / 1048576.0:F1} MiB");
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
