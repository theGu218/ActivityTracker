using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ActivityTracker;

public static class Foreground
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Size, Time; }

    [DllImport("user32")] private static extern bool GetLastInputInfo(ref Input info);
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32")] private static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("kernel32")] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle handle, uint flags,
        [Out] char[] path, ref int size);

    public static string? Group(string exe) => exe.ToLowerInvariant() switch
    {
        "" or "lockapp.exe" or "logonui.exe" => null,
        "mumunxmain.exe" or "mumuplayer.exe" or "nemuplayer.exe" or "mumuplayerglobal.exe" => "mumu",
        "steam.exe" or "steamwebhelper.exe" => "steam",
        "wechat.exe" or "weixin.exe" or "wechatappex.exe" => "wechat",
        "qq.exe" or "qqnt.exe" => "qq",
        var name => name
    };

    public static Sample Read()
    {
        var info = new Input { Size = (uint)Marshal.SizeOf<Input>() };
        if (!GetLastInputInfo(ref info)) return new(null, uint.MaxValue);
        long idle = unchecked((uint)Environment.TickCount - info.Time);
        return new(ActiveApp(), idle);
    }

    private static string? ActiveApp()
    {
        var desktop = OpenInputDesktop(0, false, 0x0100);
        if (desktop == 0) return null;
        CloseDesktop(desktop);
        var window = GetForegroundWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out uint pid) == 0) return null;
        return ProcessGroup(pid);
    }

    internal static string? ProcessGroup(uint pid)
    {
        using var handle = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (handle.IsInvalid) return null;
        char[] path = new char[1024];
        int length = path.Length;
        if (!QueryFullProcessImageName(handle, 0, path, ref length)) return null;
        return Group(Path.GetFileName(path.AsSpan(0, length)).ToString());
    }
}
