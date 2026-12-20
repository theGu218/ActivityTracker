using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

namespace ActivityTracker;

partial class Settings
{
    FrameworkElement About()
    {
        var clock = Pad(Icon("\uE823", 39, onAccent), accent, 18, new Thickness(13));
        var hero = Line(clock, Place(Stack(T("ActivityTracker", 25, Ink, 650), Place(T("Windows 个人时间管理软件", 14, Hint), M(0, 3))), M(20)));
        var version = Stack(T("桌面预览版", 15, accent, 600), Place(T("2.0.0-preview.4", 13, Hint), M(0, 5)));
        return Stack(Place(Pad(Cols("* a", hero, version), Paper, 12, new Thickness(24), Edge), M(0, 24)),
            Header("版本记录"), Group(
                Row("\uE790", "设置中心", "统一入口、外观预览、计时示例和隐私选项", T("2.0.0-preview.4", 14, accent, 600)),
                Row("\uE9D2", "三套看板与历史查询", "切换时间轴、数据分析和专注表盘", T("2.0.0-preview.3", 14, Hint)),
                Row("\uE767", "双账本与后台音频", "后台音频、挂机和前台专注分别展示", T("2.0.0-preview.2", 14, Hint))),
            Header("项目"), Group(Row("\uE774", "GitHub 仓库", "theGu218 / ActivityTracker", Plain("查看地址", () => Info("GitHub 仓库", "https://github.com/theGu218/ActivityTracker")))),
            Note("仅在本机记录应用活动，不采集网页、窗口标题或聊天内容。"));
    }
}
