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
    bool startup, hidden = true;
    int closing;
    private readonly StartupLink login = new();
    private StartupLink.State original;
    private bool removeStale;
    private bool available = true;

    void LoadLogin()
    {
        try
        {
            original = login.Read();
            startup = original.Enabled;
            hidden = original.Hidden;
            available = Bridge.CheckId == Guid.Empty;
        }
        catch (Exception) { available = false; }
    }

    FrameworkElement General()
    {
        var quiet = Row("\uE740", "登录时只显示托盘图标", "不弹出看板，需要时双击托盘图标打开",
            Switch(hidden, b => hidden = b, "登录后静默运行"));
        quiet.IsEnabled = startup; if (!startup) quiet.Opacity = .48;
        var footer = Line(Place(Icon("\uE70E", 14, Hint), M(0, 0, 15)),
            Pad(Icon("\uE823", 22, onAccent), accent, 9, new Thickness(6)), Place(Icon("\uE701", 16), M(17, 0, 12)), Icon("\uE767", 16),
            Place(Stack(T("14:30", 13, Ink, 600), T("星期一", 11, Hint)), M(16)));
        var tray = Pad(footer, Paper, 9, M(17, 10, 17, 10), Edge);
        string action = closing switch { 0 => "关闭看板后，托盘会继续记录。", 1 => "关闭看板时，先询问是否继续记录。", _ => "关闭看板后，保存记录并退出程序。" };
        var sampleTray = Cols("* a", Stack(T("系统托盘示意", 16, Ink, 600), Place(T(action, 14, Hint), M(0, 8))), tray);
        bool stale = original.Stale && !startup && !removeStale;
        var launch = stale
            ? Group(Row("\uE7E8", "自启路径已失效或指向其他版本", "选择后点击保存并返回，取消不会更改启动项。",
                Line(Plain("改用当前版本", () => { startup = true; ShowPage(); }, true),
                    Plain("关闭自启", () => { removeStale = true; ShowPage(); }))))
            : Group(Row("\uE7E8", "登录 Windows 后自动启动", "登录当前账户时启动 ActivityTracker",
                Switch(startup, b => { startup = b; removeStale = !b && original.Stale; }, "开机自启")), quiet);
        launch.IsEnabled = available;
        if (!available) launch.Opacity = .5;
        return Stack(Header("启动", available ? "" : "无法访问登录启动项"), launch,
            Header("关闭窗口"), Group(Row("\uE8BB", "点击窗口关闭按钮时", "可随时在托盘菜单中保存并退出",
                Choice("关闭窗口时", ["关闭看板，保留托盘", "每次询问", "保存并退出"], closing, i => closing = i))),
            Header("托盘"), Pad(sampleTray, Tint, 10, new Thickness(24)),
            Note(stale ? "当前版本可能不会随登录启动。请确认上方的启动路径设置。" :
                startup ? hidden ? "登录后将在后台记录，手动双击软件仍会打开看板。" : "登录后开始记录并打开看板。" : "自动启动已关闭。手动打开程序后才会开始记录。"));
    }
}
