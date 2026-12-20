namespace ActivityTracker;

public static class Standby
{
    public static string? Group(string exe) => exe.ToLowerInvariant() switch
    {
        "" or "lockapp.exe" or "logonui.exe" => null,
        "mumunxmain.exe" or "mumuplayer.exe" or "nemuplayer.exe" or "mumuplayerglobal.exe" => "mumu",
        "steam.exe" or "steamwebhelper.exe" => "steam",
        "wechat.exe" or "weixin.exe" or "wechatappex.exe" => "wechat",
        "qq.exe" or "qqnt.exe" => "qq",
        var name => name
    };

    private static string? Eligible(string exe)
    {
        var key = Group(exe);
        if (key is null || key.StartsWith("mumu", StringComparison.Ordinal) && key != "mumu" ||
            exe.Equals("steamwebhelper.exe", StringComparison.OrdinalIgnoreCase) ||
            exe.Equals("wechatappex.exe", StringComparison.OrdinalIgnoreCase)) return null;
        return key;
    }

    public static string[] Normalize(string[] names)
    {
        if (names.Length > 64) throw new ArgumentException("最多添加 64 个应用。");
        HashSet<string> keys = [];
        foreach (var raw in names)
        {
            string name = raw?.Trim() ?? "";
            string? key = Eligible(name);
            if (key == null || name.Length > 128 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                (key is not ("mumu" or "qq" or "wechat" or "steam") &&
                 (key.Length <= 4 || !key.EndsWith(".exe", StringComparison.Ordinal))))
                throw new ArgumentException("请填写主程序名，例如 MuMuPlayer.exe，不要填写路径、参数或辅助进程。");
            keys.Add(key);
        }
        return keys.Order(StringComparer.Ordinal).ToArray();
    }

    public static string[] Match(IEnumerable<string> processes, string[] allowed)
    {
        if (allowed.Length == 0) return [];
        HashSet<string> matches = [];
        foreach (string exe in processes)
            if (Eligible(exe) is string key && allowed.Contains(key)) matches.Add(key);
        return matches.ToArray();
    }
}
