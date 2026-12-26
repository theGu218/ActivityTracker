using System.IO;
using Microsoft.Data.Sqlite;

namespace ActivityTracker;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool silent = args.Contains("--service");
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var singleton = new Mutex(false, @"Global\" + Bridge.Name, out bool first);
        try
        {
            if (!first)
            {
                if (!silent) Bridge.Send(ActionId.Show, 8000).GetAwaiter().GetResult();
                return 0;
            }
            string file = ":memory:";
            if (Bridge.CheckId == Guid.Empty)
            {
                var folder = Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData), "ActivityTracker", "DesktopPreview");
                Directory.CreateDirectory(folder);
                file = Path.Combine(folder, "activity.db");
            }
            using var store = new History(file);
            using var tray = new Tray(store, silent);
            Application.Run(tray);
            return 0;
        }
        catch (InvalidDataException ex)
        {
            MessageBox.Show("未启动记录。" + ex.Message, "ActivityTracker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException
                                   or TimeoutException or OperationCanceledException)
        {
            if (!silent) MessageBox.Show("无法打开桌面版，请检查预览库和后台状态。", "ActivityTracker");
            return 1;
        }
    }
}
