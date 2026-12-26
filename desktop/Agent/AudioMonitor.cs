using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace ActivityTracker;

public sealed class AudioMonitor : IDisposable
{
    [DllImport("ole32")] private static extern int CoInitializeEx(nint reserved, uint flags);
    [DllImport("ole32")] private static extern void CoUninitialize();

    public record Reading(long Time, string[] Apps, string State);
    private sealed class Detector(AppRules rules)
    {
        internal readonly AudioFrame Frame = new(rules);
        internal volatile Reading Latest = new(Environment.TickCount64, [], "初始化中");
    }
    private volatile Detector detector = new(new AppRules(new(), []));

    // 旧采样即使稍后才返回，也只能更新旧实例，不会把声音归给新组。
    internal void Configure(AppRules rules) => detector = new(rules);
    private readonly ManualResetEvent stop = new(false);
    private readonly Thread thread;

    public AudioMonitor()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "Core Audio" };
        thread.Start();
    }

    public Reading Read()
    {
        var value = detector.Latest;
        long now = Environment.TickCount64;
        return now - value.Time < 5000 ? value : new(now, [], "检测中断");
    }

    private void Run()
    {
        while (!stop.WaitOne(0))
        {
            try
            {
                Marshal.ThrowExceptionForHR(CoInitializeEx(0, 0));
                try
                {
                    using var devices = new MMDeviceEnumerator();
                    while (!stop.WaitOne(0)) Poll(devices);
                }
                finally { CoUninitialize(); }
            }
            catch (Exception)
            {
                // COM 或设备初始化失败时不沿用旧结果，主采集线程仍可工作。
                detector.Latest = new(Environment.TickCount64, [], "重试中");
                if (stop.WaitOne(4000)) break;
            }
        }
    }

    private void Poll(MMDeviceEnumerator devices)
    {
        using var outputs = devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        var owned = new Stack<IDisposable>();
        var meters = new List<(string App, AudioEndpointVolume Output, AudioSessionControl Session)>();
        bool partial = false;
        try
        {
            int count = outputs.Count;
            for (int i = 0; i < count; i++)
            {
                try
                {
                    var device = outputs[i];
                    owned.Push(device);
                    var sessions = device.AudioSessionManager.Sessions;
                    int size = sessions.Count;
                    for (int j = 0; j < size; j++)
                    {
                        try
                        {
                            var session = sessions[j];
                            owned.Push(session);
                            if (session.State != AudioSessionState.AudioSessionStateActive) continue;
                            uint pid = session.GetProcessID;
                            if (pid != 0 && Foreground.ProcessGroup(pid) is string app)
                                meters.Add((app, device.AudioEndpointVolume, session));
                        }
                        catch (Exception) { partial = true; }
                    }
                }
                catch (Exception) { partial = true; }
            }

            // 每两秒重新发现输出设备和会话，期间只读状态、电平与静音标志。
            for (int i = 0; i < 8; i++)
            {
                var current = detector;
                foreach (var (app, output, session) in meters)
                {
                    try
                    {
                        if (output.Mute || output.MasterVolumeLevelScalar <= 0 ||
                            session.State != AudioSessionState.AudioSessionStateActive ||
                            session.SimpleAudioVolume.Mute || session.SimpleAudioVolume.Volume <= 0) continue;
                        float peak = session.AudioMeterInformation.MasterPeakValue;
                        current.Frame.Add(app, peak > .001f);
                    }
                    catch (Exception) { partial = true; }
                }
                long now = Environment.TickCount64;
                current.Latest = new(now, current.Frame.Finish(now),
                    partial ? "部分不可用" : count == 0 ? "无输出设备" : "正常");
                if (stop.WaitOne(250)) return;
            }
        }
        finally
        {
            foreach (var item in owned)
                try { item.Dispose(); } catch (COMException) { /* 设备已拔出 */ }
        }
    }

    public void Dispose()
    {
        stop.Set();
        if (thread.Join(1200)) stop.Dispose();
    }
}
