using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShapePath = System.Windows.Shapes.Path;

namespace ActivityTracker;

partial class Review
{
    // 只给试用窗口补充显示信息。分组、时长和用户标签仍由原报表决定。
    record Badge(string? Name, string Color, string Symbol);
    static readonly Badge DefaultBadge = new(null, "#667B91", "\uECAA");
    static readonly Dictionary<string, Badge> Badges = new()
    {
        ["wechat"] = new(null, "#0BB65A",
            "M5,16 C0,11 5,5 11,5 Q18,5 19,11 C13,10 8,14 10,18 L8,17 5,19Z " +
            "M7,10 a1,1 0 1 0 2,0 a1,1 0 1 0 -2,0 M13,10 a1,1 0 1 0 2,0 a1,1 0 1 0 -2,0 " +
            "M21,20 L22,23 18,21 C9,22 8,12 17,12 C24,12 26,17 21,20Z " +
            "M14,16 a.9,.9 0 1 0 1.8,0 a.9,.9 0 1 0 -1.8,0 M19,16 a.9,.9 0 1 0 1.8,0 a.9,.9 0 1 0 -1.8,0"),
        ["qq"] = new(null, "#219BDC", "\uE8F2"),
        ["telegram.exe"] = new("Telegram", "#289FD9",
            "M4,13 L22,5 Q23,5 22,8 L19,21 Q18,23 16,21 L11,17 19,9 9,15 4,14Z"),
        ["discord.exe"] = new("Discord", "#5865DB", "\uE8F2"),
        ["chatgpt.exe"] = new("ChatGPT", "#1C8880",
            "M12,4 L15,4 15,10 20,7 22,10 16,13.5 22,17 20,20 15,17 15,23 12,23 12,17 7,20 5,17 11,13.5 5,10 7,7 12,10Z"),
        ["antigravity.exe"] = new("Antigravity", "#5068D6",
            "M3,21 Q8,20 11,9 Q13.5,0 16,9 Q19,20 24,21 Q18,23 13.5,13 Q9,23 3,21Z"),
        ["clash-verge.exe"] = new("Clash Verge", "#7062C1", "\uE774"),
        ["chrome.exe"] = new(null, "#2674D7", "\uE774"),
        ["firefox.exe"] = new(null, "#E76832", "\uE774"),
        ["brave.exe"] = new("Brave", "#DF5026", "\uE774"),
        ["notepad.exe"] = new(null, "#248ACC", "\uE70B"),
        ["winword.exe"] = new("Word", "#235DC1", "\uE8A5"),
        ["excel.exe"] = new("Excel", "#168254",
            "M5,5 H22 V22 H5Z M7,10 H11 V14 H7Z M13,10 H20 V14 H13Z M7,16 H11 V20 H7Z M13,16 H20 V20 H13Z"),
        ["powerpnt.exe"] = new("PowerPoint", "#D35130", "\uE7F4"),
        ["wps.exe"] = new("WPS", "#D44350", "\uE8A5"),
        ["outlook.exe"] = new("Outlook", "#1574C4", "\uE715"),
        ["windowsterminal.exe"] = new("Windows 终端", "#374459", "\uE756"),
        ["devenv.exe"] = new("Visual Studio", "#7755BB", "\uE943"),
        ["idea64.exe"] = new("IntelliJ IDEA", "#3F435C", "\uE943"),
        ["pycharm64.exe"] = new(null, "#258473", "\uE943"),
        ["spotify.exe"] = new("Spotify", "#148247", "\uE8D6"),
        ["qqmusic.exe"] = new(null, "#14A683", "\uE8D6"),
        ["vlc.exe"] = new("VLC", "#D8761E", "\uE714"),
        ["steam"] = new(null, "#234665", "\uE7FC"),
        ["slides.exe"] = new(null, "#D35130", "\uE7F4"),
        ["mail.exe"] = new(null, "#1574C4", "\uE715"),
        ["terminal.exe"] = new(null, "#374459", "\uE756"),
        ["photos.exe"] = new(null, "#407AC6", "\uEB9F"),
        ["calc.exe"] = new("计算器", "#436180", "\uE8EF")
    };

    static Overview PreviewReport(Snapshot snapshot)
    {
        var model = new Overview(snapshot);
        void Rename(Row[] rows)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                if (Badges.GetValueOrDefault(row.Key)?.Name is string name &&
                    string.IsNullOrWhiteSpace(snapshot.Display.Labels.GetValueOrDefault(row.Key)?.Name))
                    rows[i] = row with { App = name };
            }
        }
        Rename(model.Rows);
        Rename(model.Companions);
        return model;
    }

    static FrameworkElement Logo(string key)
    {
        int index = AppArt.Index(key);
        if (index >= 0) return AppArt.Create(index, 27);
        var badge = Badges.GetValueOrDefault(key) ?? DefaultBadge;
        // 单个字符使用系统图标字体，其余符号使用内置矢量路径。
        if (key != "explorer.exe" && badge.Symbol.Length == 1)
        {
            var glyph = T(badge.Symbol, 16, "#FFFFFF");
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.FontFamily = Symbols;
            var tile = Wrap(glyph, badge.Color, 7, new(0));
            tile.Width = tile.Height = 27;
            return tile;
        }
        var canvas = new Canvas { Width = 27, Height = 27, VerticalAlignment = VerticalAlignment.Center };
        void Draw(string color, string path) =>
            canvas.Children.Add(new ShapePath { Data = Geometry.Parse(path), Fill = B(color) });
        if (key == "explorer.exe")
        {
            Draw("#E79A22", "M1,6 Q1,4 3,4 H11 L14,7 H24 Q26,7 26,9 V21 H1Z");
            Draw("#FFCF52", "M1,10 H26 V21 Q26,23 24,23 H3 Q1,23 1,21Z");
            Draw("#3688CF", "M7,16 H20 V19 H7Z");
            return canvas;
        }
        Draw("#FFFFFF", badge.Symbol);
        return Wrap(canvas, badge.Color, 7, new(0));
    }
}
