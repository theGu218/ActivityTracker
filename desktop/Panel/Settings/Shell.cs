using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

partial class Settings
{
    Grid root = new(), shell = new();
    Border? overlay;
    ScrollViewer scroll = new();
    string[] pages = ["常规", "个性化", "统计设置", "应用管理", "数据与隐私", "关于"];
    string[] glyphs = ["\uE713", "\uE790", "\uE9D2", "\uECAA", "\uE72E", "\uE946"];
    string[] terms = ["启动 登录 开机 自启 静默 托盘 关闭 退出","外观 风格 暖纸 墨夜 布局 看板 深色 浅色 主题 颜色 强调色",
        "闲置 键鼠 音频 发声 豁免 阈值 采集 间隔 AFK 专注","分类 名称 排除 模拟器 进程 挂机 名单 合并 微信 音乐",
        "本机 保存 存储 目录 路径 保留 备份 导出 数据库","版本 更新 GitHub 项目 许可"];
    TextBox search = null!;
    public Settings(Snapshot snapshot, int startPage = 0, int appFilter = 0, string? editKey = null)
    {
        initial = snapshot;
        appliedDays = snapshot.Display.KeepDays;
        retention = Array.IndexOf(Keep, snapshot.Display.KeepDays);
        rules = snapshot.Display with { StandbyKeys = snapshot.Allowed };
        filter = appFilter;
        ListApps();
        page = startPage;
        limit = Array.IndexOf(minutes, snapshot.Display.IdleMinutes);
        sample = snapshot.Display.Interval - 1;
        exempt = snapshot.Display.ExemptAudio;
        closing = snapshot.Display.CloseMode;
        LoadLogin();
        layout = snapshot.Display.Layout;
        theme = snapshot.Display.Theme;
        visualStyle = snapshot.Display.Style;
        hue = snapshot.Display.Hue;
        Closing += (_, e) => { if (saving) e.Cancel = true; };
        Width = Math.Min(1180, SystemParameters.WorkArea.Width - 40); Height = Math.Min(806, SystemParameters.WorkArea.Height - 40);
        MinWidth = 905; MinHeight = 575; Title = "ActivityTracker   —   设置中心";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new("Segoe UI, Microsoft YaHei UI"); FontSize = 14; UseLayoutRounding = true;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/ActivityTracker.Panel;component/Settings/Style.xaml", UriKind.Relative) });
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { if (overlay != null) Dismiss(); else if (search.Text != "") search.Clear(); e.Handled = true; return; }
            if (overlay != null) return;
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F) { search.Focus(); search.SelectAll(); e.Handled = true; }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key >= Key.D1 && e.Key <= Key.D6) { int index = (int)e.Key - (int)Key.D1; Go(index); e.Handled = true; }
        };
        Content = root; ShowPage();
        if (editKey != null)
        {
            var key = rules.Aliases.GetValueOrDefault(editKey, editKey);
            var index = apps.FindIndex(x => x.Key == key);
            if (index >= 0) Edit(index);
        }
    }
    void Go(int index) { page = index; ShowPage(true); }
    void ShowPage(bool resetScroll = false)
    {
        Dismiss();
        var pos = resetScroll ? 0 : scroll.VerticalOffset;
        dark = theme == 0 ? Dashboard.SystemDark() : theme == 2;
        Resources["Focus"] = B(accent); Resources["Hover"] = B(palette.Hover); root.Background = B(Bg);
        root.Children.Clear();
        var logo = Pad(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M3,7 V17 M10,1 V23 M17,5 V19"), Stroke = B(onAccent),
            StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        }, palette.Accents[hue], 9, new Thickness(7, 5, 8, 6));
        var word = T("ActivityTracker", 17, Ink, 650); word.FontFamily = new(palette.Heading);
        var sidebar = Stack(Place(Line(logo, Place(word, M(11))), M(9, 8, 0, 30)));
        search = Field("", "搜索设置");
        var ph = Place(T("搜索设置", 14, Hint), M(6)); ph.IsHitTestVisible = false;
        var input = new Grid(); input.Children.Add(search); input.Children.Add(ph);
        var nav = Stack();
        int match = 0;
        void Filter()
        {
            nav.Children.Clear(); var q = search.Text.Trim(); match = -1;
            ph.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            for (int i = 0; i < pages.Length; i++)
            {
                if (!(pages[i] + terms[i]).Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
                if (match < 0) match = i;
                int k = i; bool on = page == i; var fg = on ? accent : Ink;
                var mark = Pad(new Grid(), on ? accent : "#00000000", 2); mark.Height = 21; mark.Width = 4;
                var item = Cols("4 53 *", mark, Place(Icon(glyphs[i], 18, fg), M(17)), T(pages[i], 15, fg, on ? 600 : 400));
                var b = Btn(item, () => Go(k), pages[i] + "    Ctrl+" + (i + 1), on ? Tint : null);
                b.HorizontalContentAlignment = H.Stretch; b.Height = 45; b.Margin = M(0, 2, 0, 2);
                nav.Children.Add(b);
            }
            if (match < 0) nav.Children.Add(Place(T("未找到相关设置", 14, Hint), new Thickness(12)));
        }
        var field = Pad(Cols("24 * a", Icon("\uE721", 15, Hint), input, Btn(Icon("\uE711", 10, Hint), () => search.Clear(), "清空搜索", null, new Thickness(5))), Paper, 7, M(12, 1, 6, 1), Edge);
        var clear = (Button)((Grid)field.Child).Children[2]; clear.Visibility = Visibility.Collapsed;
        search.TextChanged += (_, _) => { Filter(); clear.Visibility = search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; };
        search.KeyDown += (_, e) => { if (e.Key == Key.Enter && match >= 0) { Go(match); e.Handled = true; } };
        search.GotKeyboardFocus += (_, _) => field.BorderBrush = B(accent);
        search.LostKeyboardFocus += (_, _) => field.BorderBrush = B(Edge);
        sidebar.Children.Add(Place(field, M(4, 0, 4, 18))); sidebar.Children.Add(nav); Filter();
        var hint = Stack(Plain("保存并返回", Save, true), Place(Plain("取消更改", Close), M(0, 8)));
        hint.Margin = M(13, 0, 0, 12); hint.VerticalAlignment = V.Bottom;
        var aside = new DockPanel(); DockPanel.SetDock(hint, Dock.Bottom); aside.Children.Add(hint); aside.Children.Add(new ScrollViewer { Content = sidebar, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var title = Line(T("设置", 25, Hint, 500), Place(Icon("\uE76C", 15, Hint), M(14, 4, 14, 0)), T(pages[page], 27, Ink, 650));
        var quick = Btn(Line(Place(Icon(dark ? "\uE706" : "\uE708", 16, Hint), M(0, 0, 8)), T(dark ? "切到浅色" : "切到深色", 13, Hint)),
            () => { theme = dark ? 1 : 2; ShowPage(); }, "预览另一种主题", null, new Thickness(10, 8, 10, 8));
        var header = Place(Cols("* a", title, quick), M(1, 4, 0, 3));
        var content = page switch { 0 => General(), 1 => Personal(), 2 => Statistics(), 3 => Apps(), 4 => Privacy(), _ => About() };
        var article = Place(Stack(header, content), M(39, 29, 38, 32)); article.MaxWidth = 1030;
        scroll = new() { Content = article, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        shell = Cols("245 *", Pad(aside, Side, 0, M(15, 20, 15, 16)), scroll);
        root.Children.Add(shell); scroll.ScrollToVerticalOffset(pos);
    }


    private DisplayOptions Options() => rules with
    {
        KeepDays = Keep[retention],
        Layout = layout,
        Theme = theme,
        Style = visualStyle,
        Hue = hue,
        CloseMode = closing,
        IdleMinutes = minutes[limit],
        Interval = sample + 1,
        ExemptAudio = exempt
    };

    int appliedDays;
    async void Save()
    {
        if (saving) return;
        saving = true; IsEnabled = false;
        try
        {
            var options = Options();
            if (options.Shortens(appliedDays))
            {
                var approval = await ConfirmRetention(options.KeepDays);
                if (approval == null) return;
                options = options with { Confirmation = approval };
            }
            var result = await Bridge.Send(ActionId.SetDisplay, 30000, display: options);
            if (result.SettingsError != null) { Info("未能保存", result.SettingsError); return; }
            appliedDays = options.KeepDays;
            if (available && (removeStale || startup != original.Enabled || startup && hidden != original.Hidden))
            {
                try { login.Apply(startup, hidden); }
                catch (Exception)
                {
                    Info("登录设置未更新", "其他设置已保存。请检查启动目录权限、程序位置及同名快捷方式。");
                    return;
                }
            }
            saving = false; DialogResult = true;
        }
        catch (Exception ex) when (ex is System.IO.IOException or OperationCanceledException or TimeoutException or
            UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Info("未能确认保存结果", "请检查托盘连接，重新打开设置确认。");
        }
        finally { saving = false; IsEnabled = true; }
    }
}
