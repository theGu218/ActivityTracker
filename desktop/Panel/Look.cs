namespace ActivityTracker;

// 颜色、字体和形状由当前窗口的偏好决定，设置预览不会改变看板。
internal sealed record Look(
    string Bg, string Rail, string Card, string Line, string Ink, string Muted, string Track, string Chip,
    string Blue, string Purple, string[] Accents, string[] StrongColors, bool Night, bool InkStyle)
{
    static readonly Look[] Palettes =
    [
        new("#F4F0E8", "#ECE6DA", "#FBF8F2", "#E3DCCD", "#2B2926", "#695F53", "#E9E3D6", "#EAE3D5",
            "#4C6EA8", "#8A5A9B",
            ["#BD5938", "#3F7D6B", "#4C6EA8", "#8A5A9B", "#B4456A", "#986818", "#667639"],
            ["#994428", "#306858", "#3B5B91", "#774788", "#9D3659", "#805610", "#56652C"], false, false),
        new("#1F1E1C", "#181716", "#292725", "#38352F", "#ECE7DD", "#ACA598", "#33302C", "#34312C",
            "#8AA9DB", "#B98BCB",
            ["#D97757", "#6FB39C", "#8AA9DB", "#B98BCB", "#E08AA5", "#D9A441", "#A3B368"],
            ["#EF9678", "#82C6B0", "#9CB9E8", "#CFA6DE", "#EEA4BC", "#E7B759", "#B4C57A"], true, false),
        new("#F5F5F3", "#EBEBE8", "#FFFFFF", "#E3E3DF", "#18181B", "#62626B", "#ECECE8", "#ECECE8",
            "#2F62D0", "#7B4FD0",
            ["#C5620C", "#0F816F", "#2F62D0", "#7B4FD0", "#C23A63", "#B8472E", "#59761D"],
            ["#994604", "#096858", "#254DB0", "#6537B7", "#A22A4E", "#9E3822", "#4A6415"], false, true),
        new("#121214", "#0D0D0F", "#1A1A1E", "#2A2A31", "#EDEDF0", "#A0A0AE", "#26262C", "#24242A",
            "#7FA6F5", "#B497F0",
            ["#F2A65A", "#5FC4AE", "#7FA6F5", "#B497F0", "#F28BA8", "#E8836B", "#A6C65C"],
            ["#F2A65A", "#5FC4AE", "#7FA6F5", "#B497F0", "#F28BA8", "#E8836B", "#A6C65C"], true, true)
    ];

    internal static Look For(int style, bool dark) => Palettes[2 * style + (dark ? 1 : 0)];
    internal string OnAccent => Night ? Bg : "#FFFFFF";
    internal string Hover => Night ? "#14FFFFFF" : "#0F302719";
    internal string Error => Night ? "#FFAEAE" : "#A32D2D";
    internal string Heading => InkStyle ? "Segoe UI, Microsoft YaHei UI" : "Georgia, Microsoft YaHei UI";
    internal string Digits => InkStyle ? "Consolas, Microsoft YaHei UI" : "Segoe UI, Microsoft YaHei UI";
    internal string Metric => InkStyle ? Digits : Heading;
    internal int Radius => InkStyle ? 9 : 14;
    internal int Control => InkStyle ? 6 : 9;
    internal string Category(int i, int hue)
    {
        if (i < 0) return Muted;
        // 为音频和挂机保留蓝、紫。分类较多时另用“其他”。
        int[] order = [0, 1, 4, 6, 5];
        if (i == 0) return Accents[hue];
        foreach (var k in order)
            if (k != hue && --i == 0) return Accents[k];
        return Muted;
    }
}
