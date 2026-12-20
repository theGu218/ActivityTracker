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
    bool exempt, playing;
    int limit, sample;
    static readonly int[] minutes = DisplayOptions.IdleChoices;

    FrameworkElement Statistics()
    {
        int elapsed = 8;
        int focus = playing && exempt ? elapsed : Math.Min(elapsed, minutes[limit]);
        var duration = Choice("多久没有操作算作闲置", minutes.Select(m => m + " 分钟").ToArray(), limit, n => limit = n);
        var step = Choice("采集间隔", ["1 秒", "2 秒", "3 秒", "4 秒", "5 秒"], sample, n => sample = n);
        var explanation = focus == elapsed ?
            playing && exempt ? "前台正在播放声音，音频豁免生效，8 分钟都计入专注。" : "8 分钟内未达到闲置阈值，全程计入专注。" :
            $"满 {minutes[limit]} 分钟后暂停专注，剩余 {elapsed - focus} 分钟记为闲置。";
        var intro = Cols("* a", Stack(T("连续 8 分钟没有键鼠操作", 16, Ink, 600),
            Place(T("从 14:00 起，焦点始终停留在同一个应用", 13, Hint), M(0, 6))),
            Segment(["前台无声", "前台发声"], playing ? 1 : 0, n => playing = n == 1, ["\uE74F", "\uE767"]));
        var band = new Grid();
        for (int i = 0; i < 8; i++)
        {
            band.ColumnDefinitions.Add(new());
            var cell = Pad(new Grid(), i < focus ? accent : dark ? "#465569" : "#DDE5ED", 4);
            cell.Height = 26; cell.Margin = M(1, 0, 1, 0);
            cell.ToolTip = $"14:0{i} – 14:0{i + 1}    " + (i < focus ? "专注" : "闲置");
            Grid.SetColumn(cell, i); band.Children.Add(cell);
        }
        var markers = new Grid();
        for (int i = 0; i < 9; i++)
        {
            markers.ColumnDefinitions.Add(new() { Width = i == 0 || i == 8 ? new(.5, GridUnitType.Star) : new(1, GridUnitType.Star) });
            var time = T($"14:0{i}", 12, Hint);
            time.HorizontalAlignment = i == 0 ? H.Left : i == 8 ? H.Right : H.Center; Grid.SetColumn(time, i); markers.Children.Add(time);
        }
        var totals = Line(Pad(new Grid(), accent, 3, new Thickness(5)), Place(T($"专注  {focus} 分钟", 14, Ink, 550), M(8, 0, 28)),
            Pad(new Grid(), dark ? "#465569" : "#DDE5ED", 3, new Thickness(5)), Place(T($"闲置  {elapsed - focus} 分钟", 14, Ink, 550), M(8)));
        var demo = Pad(Stack(intro, Place(markers, M(0, 23, 0, 7)), band, Place(totals, M(0, 17)),
            Place(T(explanation, 13, Hint), M(0, 10))), Paper, 10, new Thickness(22, 19, 22, 20), Edge);
        return Stack(Header("专注判定"), Group(
            Row("\uE823", "闲置判定时间", "超过设定时间没有键鼠操作，暂停前台专注计时", duration),
            Row("\uE767", "前台音频豁免", "看视频或听课时，前台应用持续发声就继续计时", Switch(exempt, b => exempt = b, "前台音频豁免"))),
            Header("计时示例", "调整上方选项，看看结果如何变化"), demo,
            Header("采集频率"), Group(Row("\uE9D9", "采集间隔", "间隔越短，越容易记录短暂的应用切换", step)),
            Note("后台音乐和挂机单独统计，不会增加前台专注时长。"));
    }
}
