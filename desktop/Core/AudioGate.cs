namespace ActivityTracker;

// 音量峰值按应用归组后再确认，避免短消息提示或单一会话切换误计。
public sealed class AudioGate
{
    private readonly Dictionary<string, (long First, long Last)> windows = [];

    public string[] Update(long now, IReadOnlyCollection<string> loud, IReadOnlyCollection<string> audible)
    {
        foreach (var (app, pair) in windows)
            if (!audible.Contains(app) || now - pair.Last > 1500) windows.Remove(app);
        foreach (string app in loud)
            if (audible.Contains(app))
                windows[app] = (windows.TryGetValue(app, out var previous) ? previous.First : now, now);
        return windows.Where(x => x.Value.Last - x.Value.First >= 5000).Select(x => x.Key).ToArray();
    }
}
