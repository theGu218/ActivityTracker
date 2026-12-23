using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

partial class Settings
{
    record Item(string Key, string Name, string Category, string Processes, int Rule);
    private List<Item> apps = [];
    private DisplayOptions rules = new();
    private int appPage;

    void ListApps()
    {
        var allowed = rules.StandbyKeys ?? [];
        var hidden = (rules.HiddenApps ?? []).ToHashSet();
        var keys = initial.KnownApps.Concat(allowed).Concat(rules.Labels.Keys).Concat(rules.Aliases.Values)
            .Concat(rules.Excluded).Concat(hidden).Where(k => !rules.Aliases.ContainsKey(k)).Distinct();
        apps = keys.Select(k =>
        {
            var label = Overview.Describe(k, rules);
            var members = AppRules.Members(k).Concat(rules.Aliases.Where(x => x.Value == k).SelectMany(x => AppRules.Members(x.Key)));
            return new Item(k, label.Name, label.Category, string.Join(", ", members),
                rules.Excluded.Contains(k) ? 2 : allowed.Contains(k) ? 1 : hidden.Contains(k) ? 3 : 0);
        }).OrderBy(a => a.Name).ToList();
    }

    FrameworkElement LogoFor(string key)
    {
        var index = AppArt.Index(key);
        if (index >= 0) return AppArt.Create(index, 30);
        var t = T(System.Globalization.StringInfo.GetNextTextElement(key).ToUpperInvariant(), 15, accent, 600);
        t.HorizontalAlignment = H.Center;
        var icon = Pad(t, Tint, 7);
        icon.Width = icon.Height = 31;
        icon.HorizontalAlignment = H.Left; icon.VerticalAlignment = V.Center;
        return icon;
    }
    int filter;
    string[] policies = ["默认统计", "后台挂机", "排除统计", "计时但隐藏"];
    FrameworkElement Apps()
    {
        var list = Stack();
        var toolbar = Cols("* a", Segment(["全部应用", "挂机名单", "排除名单", "隐藏名单"], filter, n => { filter = n; appPage = 0; }),
            Plain("＋  添加应用", () => Edit(-1), true));
        toolbar.Children[0].SetValue(HorizontalAlignmentProperty, H.Left);
        var header = Cols("* 110 112 128 55", T("应用", 13, Hint), T("分类", 13, Hint), T("进程名数量", 13, Hint), T("计时方式", 13, Hint), new Grid());
        list.Children.Add(Place(header, M(20, 13, 20, 13)));
        const int size = 40;
        int count = apps.Count(x => filter == 0 || x.Rule == filter);
        appPage = Math.Clamp(appPage, 0, Math.Max(0, (count - 1) / size));
        int shown = 0, offset = 0;
        for (int i = 0; i < apps.Count; i++)
        {
            int k = i; var a = apps[i];
            if (filter != 0 && filter != a.Rule) continue;
            if (offset++ < appPage * size) continue;
            if (shown >= size) break;
            shown++; var parts = a.Processes.Split(", ");
            var first = Cols("46 *", LogoFor(a.Key), Stack(T(a.Name, 14.5, Ink, 550), Place(T(parts[0], 12.5, Hint), M(0, 3))));
            var proc = T($"{parts.Length} 个", 14, Hint); proc.ToolTip = a.Processes;
            var state = Line(Place(Icon(a.Rule switch { 1 => "\uE823", 2 => "\uED1A", _ => "\uE73E" }, 14, a.Rule == 1 ? accent : Hint), M(0, 0, 7)), T(policies[a.Rule], 14, a.Rule == 1 ? accent : Hint));
            var editor = Btn(Line(T("编辑", 14, accent, 500), Place(Icon("\uE76C", 10, accent), M(7))), () => Edit(k), "编辑" + a.Name);
            var row = Cols("* 110 112 128 55", first, T(a.Category, 14), proc, state, editor);
            list.Children.Add(new Border { Height = 1, Background = B(rule) });
            list.Children.Add(Place(row, M(20, 12, 20, 12)));
        }
        if (shown == 0) list.Children.Add(Place(T("暂无匹配的应用。编辑应用即可调整计时方式。", 14, Hint), new Thickness(22)));
        if (count > size)
        {
            var prev = Plain("上一页", () => { appPage--; ShowPage(true); }); prev.IsEnabled = appPage > 0;
            var next = Plain("下一页", () => { appPage++; ShowPage(true); }); next.IsEnabled = (appPage + 1) * size < count;
            list.Children.Add(Place(Line(prev, T($"    {appPage + 1} / {(count + size - 1) / size}    "), next), new Thickness(12)));
        }
        return Stack(Place(toolbar, M(0, 25, 0, 16)), Pad(list, Paper, 10, default, Edge),
            Note("隐藏的应用照常计时，但不在看板中单独列出。排除的应用不再计时。"));
    }
    void Edit(int index)
    {
        var a = index < 0 ? new Item("", "", "", "", filter) : apps[index];
        var name = Field(a.Name, "应用名称"); name.MaxLength = 60;
        var cat = Field(a.Category, "分类"); cat.MaxLength = 24;
        var processes = Field(a.Processes, "进程名称"); processes.TextWrapping = TextWrapping.Wrap;
        processes.AcceptsReturn = true; processes.Height = 64; processes.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        FrameworkElement L(string label, TextBox f) => Stack(T(label, 14, Ink, 500),
            Place(Pad(f, Paper, 6, M(7, 1, 7, 1), Edge), M(0, 6, 0, 15)));
        var error = T("", 13, dark ? "#FFAEAE" : "#B02138"); error.TextWrapping = TextWrapping.Wrap;
        int policy = a.Rule; var options = Line();
        var why = T("", 13, Hint); why.TextWrapping = TextWrapping.Wrap;
        void Paint()
        {
            options.Children.Clear();
            for (int i = 0; i < policies.Length; i++)
            {
                int k = i;
                options.Children.Add(Place(Btn(T(policies[k], 14, k == policy ? onAccent : Ink), () => { policy = k; Paint(); }, "",
                    k == policy ? accent : Paper, M(11, 8, 11, 8), Edge), M(0, 0, 7)));
            }
            why.Text = policy switch { 1 => "前台专注时，后台不会重复计时。", 2 => "前台时段从总记录扣除，其他后台应用照常计时。", 3 => "照常记录，前台用时计入总计。看板和排行隐藏该应用，导出仍保留原始记录。", _ => "记录前台专注和正在发声的后台音频。" };
        }
        Paint();
        var browse = Btn(T("选择 EXE 文件…", 13, accent), () =>
        {
            var pick = new Microsoft.Win32.OpenFileDialog { Filter = "应用程序 (*.exe)|*.exe", Multiselect = true };
            if (pick.ShowDialog(this) != true) return;
            processes.Text = string.Join(", ", new[] { processes.Text }.Concat(pick.SafeFileNames).Where(x => x.Length > 0));
        });
        var body = Stack(Cols("* 14 150", L("应用名称", name), new Grid(), L("分类", cat)),
            L("合并到此应用的进程", processes), Place(Cols("* a", T("用逗号或换行分隔。内置组始终合并。", 12, Hint), browse), M(0, -5, 0, 20)),
            T("计时方式", 14, Ink, 500), Place(options, M(0, 9, 0, 9)), why, error);
        Modal(index < 0 ? "添加应用" : "编辑应用", body, "确定", () =>
        {
            var names = processes.Text.Split([',', '，', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            if (names.Length == 0 || names.Any(s => s.Length < 5 || !s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || s.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0))
            { error.Text = "只需填写程序名，例如 Code.exe。"; return; }
            var keys = names.Select(Standby.Group).OfType<string>().Distinct().ToArray();
            if (keys.Length == 0 || keys.Any(k => !AppRules.IsKey(k))) { error.Text = "程序名无效。"; return; }
            var rootKey = index < 0 ? keys[0] : a.Key;
            if (index < 0 && apps.Any(x => x.Key == rootKey))
            {
                error.Text = "这个应用已存在，请直接编辑。"; return;
            }
            if (!keys.Contains(rootKey)) { error.Text = "请保留主程序 " + AppRules.Members(rootKey)[0]; return; }
            var aliases = rules.Aliases.Where(x => x.Value != rootKey).ToDictionary();
            var allowed = (rules.StandbyKeys ?? []).ToHashSet();
            var excluded = rules.Excluded.ToHashSet();
            var hidden = (rules.HiddenApps ?? []).ToHashSet();
            foreach (var key in keys)
            {
                if (aliases.ContainsKey(key) || key != rootKey && (aliases.ContainsValue(key) || excluded.Contains(key) || hidden.Contains(key) || allowed.Contains(key)))
                {
                    error.Text = "成员已有其他规则，请先解除原分组、隐藏、排除或挂机。"; return;
                }
                if (key != rootKey) aliases[key] = rootKey;
            }
            allowed.Remove(rootKey); excluded.Remove(rootKey); hidden.Remove(rootKey);
            if (policy == 1)
            {
                try { Standby.Normalize([rootKey]); }
                catch (ArgumentException ex) { error.Text = ex.Message; return; }
                allowed.Add(rootKey);
            }
            if (policy == 2) excluded.Add(rootKey);
            if (policy == 3) hidden.Add(rootKey);
            var labels = new Dictionary<string, AppLabel>(rules.Labels);
            var original = Overview.Describe(rootKey, new());
            var friendly = name.Text.Trim(); var category = cat.Text.Trim();
            if (friendly == original.Name) friendly = "";
            if (category == original.Category) category = "";
            if (friendly == "" && category == "" && index >= 0) labels.Remove(rootKey);
            else labels[rootKey] = new(friendly, category);
            var next = rules with { Labels = labels, Aliases = aliases, StandbyKeys = allowed.Order().ToArray(), Excluded = excluded.Order().ToArray(),
                HiddenApps = hidden.Order().ToArray() };
            if (!next.Valid()) { error.Text = "最多 64 个挂机应用，分组成员、隐藏、排除和名称各 256 项。"; return; }
            rules = next;
            ListApps();
            if (filter != 0) filter = policy;
            ShowPage();
        }, 490);
    }
}
