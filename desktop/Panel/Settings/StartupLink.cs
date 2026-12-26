using System.IO;
using System.Runtime.InteropServices;

namespace ActivityTracker;

// 仅在用户修改登录选项并点击保存后写入。拒绝覆盖不属于此程序的快捷方式。
internal sealed class StartupLink
{
    private const string Marker = "ActivityTracker Desktop Preview";
    private readonly string path;
    private readonly string exe;
    private readonly bool isolated;

    internal StartupLink(string? testDirectory = null)
    {
        isolated = testDirectory == null && Bridge.CheckId != Guid.Empty;
        var folder = testDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        path = folder.Length == 0 ? "" : Path.Combine(folder, "ActivityTracker.Desktop.lnk");
        exe = testDirectory != null ? Environment.ProcessPath! : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "ActivityTracker.exe"));
    }

    internal readonly record struct State(bool Enabled, bool Hidden, bool Stale = false);

    internal State Read()
    {
        if (isolated || !File.Exists(path)) return new(false, true);
        return Use<State>(link =>
        {
            if ((string)link.Description != Marker) throw new IOException("启动文件同名，请自行确认。");
            string target = link.TargetPath;
            bool valid = string.Equals(target, exe, StringComparison.OrdinalIgnoreCase) && File.Exists(exe);
            return new(valid, (string)link.Arguments == "--service", !valid);
        });
    }

    internal void Apply(bool enabled, bool hidden)
    {
        if (isolated || path.Length == 0) throw new IOException("启动目录不可用。");
        var current = Read();
        if (!enabled)
        {
            if (current.Enabled || current.Stale) File.Delete(path);
            return;
        }
        if (!File.Exists(exe)) throw new IOException("请从完整解压的桌面目录启动。");
        Use<bool>(link =>
        {
            link.TargetPath = exe;
            link.Arguments = hidden ? "--service" : "";
            link.WorkingDirectory = Path.GetDirectoryName(exe);
            link.Description = Marker;
            link.Save();
            return true;
        });
    }

    private T Use<T>(Func<dynamic, T> run)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new IOException("系统不支持创建快捷方式。");
        object shell = Activator.CreateInstance(type)!;
        try
        {
            object shortcut = ((dynamic)shell).CreateShortcut(path);
            try { return run(shortcut); }
            finally { Marshal.ReleaseComObject(shortcut); }
        }
        finally { Marshal.ReleaseComObject(shell); }
    }
}
