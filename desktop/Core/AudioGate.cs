namespace ActivityTracker;

// 每轮把所有未静音会话归组，再判断整个应用的发声是否连续。
internal sealed class AudioFrame(AppRules rules)
{
    private readonly AudioGate gate = new();
    private readonly HashSet<string> loud = [], audible = [];

    internal void Add(string app, bool aboveThreshold)
    {
        if (rules.AudioKey(app) is not string key) return;
        audible.Add(key);
        if (aboveThreshold) loud.Add(key);
    }

    internal string[] Finish(long now)
    {
        var apps = gate.Update(now, loud, audible);
        loud.Clear();
        audible.Clear();
        return apps;
    }
}

// 音量峰值按应用归组后再确认，避免短消息提示或单一会话切换误计。
public sealed class AudioGate
{
    private readonly Dictionary<string, (long First, long Last)> windows = [];

    public string[] Update(long now, IReadOnlyCollection<string> loud, IReadOnlyCollection<string> audible)
    {
        if (audible.Count == 0 || (windows.Count == 0 && loud.Count == 0))
        {
            windows.Clear();
            return [];
        }
        foreach (var (app, pair) in windows)
            if (!audible.Contains(app) || now - pair.Last > 1500) windows.Remove(app);
        foreach (string app in loud)
            if (audible.Contains(app))
                windows[app] = (windows.TryGetValue(app, out var previous) ? previous.First : now, now);
        return windows.Where(x => x.Value.Last - x.Value.First >= 5000).Select(x => x.Key).ToArray();
    }
}
