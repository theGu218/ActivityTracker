namespace ActivityTracker;

// 内置同组名称先归一化，再应用用户分组。一个成员只能指向一个主应用，禁止嵌套。
public sealed class AppRules
{
    private readonly Dictionary<string, string> aliases;
    private readonly HashSet<string> excluded;
    public string[] Watch { get; }

    public AppRules(DisplayOptions options, string[] allowed)
    {
        aliases = options.Aliases;
        excluded = new(options.Excluded);
        var watch = allowed.Where(k => !excluded.Contains(k) && !aliases.ContainsKey(k)).ToHashSet();
        Watch = watch.Concat(aliases.Where(x => watch.Contains(x.Value)).Select(x => x.Key)).ToArray();
    }

    public static bool IsKey(string? key) => key is "mumu" or "steam" or "wechat" or "qq" ||
        key is { Length: > 4 and <= 260 } && key.EndsWith(".exe", StringComparison.Ordinal) &&
        key.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && Standby.Group(key) == key;

    public static string[] Members(string key) => key switch
    {
        "mumu" => ["MuMuPlayer.exe","MuMuNxMain.exe","NemuPlayer.exe","MuMuPlayerGlobal.exe"],
        "steam" => ["steam.exe","steamwebhelper.exe"],
        "wechat" => ["WeChat.exe","Weixin.exe","WeChatAppEx.exe"],
        "qq" => ["QQ.exe","QQNT.exe"],
        _ => [key]
    };

    private string Resolve(string name) => aliases.GetValueOrDefault(name, name);

    internal string? AudioKey(string name)
    {
        string key = Resolve(name);
        return excluded.Contains(key) ? null : key;
    }

    private string[] Filter(string[] apps) => apps.Length == 0 ? [] :
        apps.Select(Resolve).Where(k => !excluded.Contains(k)).Distinct().ToArray();

    public Sample Apply(Sample sample)
    {
        var app = sample.App == null ? null : Resolve(sample.App);
        bool skip = app != null && excluded.Contains(app);
        return sample with
        {
            App = skip ? null : app, Excluded = skip,
            Audio = Filter(sample.Audio ?? []), Standby = Filter(sample.Standby ?? [])
        };
    }
}
