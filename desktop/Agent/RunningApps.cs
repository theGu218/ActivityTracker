using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ActivityTracker;

public static class RunningApps
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public uint Size, Usage, Pid;
        public nuint Heap;
        public uint Module, Threads, Parent;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe;
    }

    [DllImport("kernel32")] private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32")] private static extern bool Process32FirstW(SafeFileHandle handle, ref Entry entry);
    [DllImport("kernel32")] private static extern bool Process32NextW(SafeFileHandle handle, ref Entry entry);
    [DllImport("kernel32")] private static extern bool ProcessIdToSessionId(uint pid, out uint session);

    public static string[] Read(string[] allowed) => Standby.Match(Candidates(allowed), allowed);

    private static IEnumerable<string> Candidates(string[] allowed)
    {
        if (!ProcessIdToSessionId((uint)Environment.ProcessId, out uint own)) yield break;
        using var handle = CreateToolhelp32Snapshot(2, 0); // TH32CS_SNAPPROCESS
        var entry = new Entry { Size = (uint)Marshal.SizeOf<Entry>() };
        if (handle.IsInvalid || !Process32FirstW(handle, ref entry)) yield break;
        do
        {
            if (allowed.Contains(Standby.Group(entry.Exe)) &&
                ProcessIdToSessionId(entry.Pid, out uint session) && session == own) yield return entry.Exe;
        } while (Process32NextW(handle, ref entry));
    }
}
