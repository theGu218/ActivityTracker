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
    static readonly int[] Keep = [0, 365, 90, 30];
    int retention;

    async Task<DeletionImpact?> ConfirmRetention(int days)
    {
        var reply = await Bridge.Send(ActionId.Inspect, 10000, display: new() { KeepDays = days });
        if (reply.Impact is not { } impact)
        {
            Info("保留期限未更改", reply.SettingsError ?? "无法核对影响范围，请重试。");
            return null;
        }
        string affected = impact.Count == 0 ? "当前没有需要删除的记录。" :
            $"将永久删除 {impact.First:yyyy-MM-dd} 至 {impact.Last:yyyy-MM-dd} 之间共 {impact.Count} 天的应用统计与时段。";
        var text = $"{affected}\n\n保留 {impact.Cutoff:yyyy-MM-dd}（含）起的记录。此后每天自动清理超过 {days} 天的记录，设置和备份不变。建议先备份。\n\n确认保存所有设置并启用清理？";
        return MessageBox.Show(this, text, "确认缩短记录保留期限", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes ? impact : null;
    }

    async void WriteFile(bool backup, int mode)
    {
        string ext = backup ? "db" : "csv";
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = backup ? "保存数据库备份" : "导出统计",
            Filter = backup ? "SQLite 数据库 (*.db)|*.db" : "CSV 表格 (*.csv)|*.csv",
            DefaultExt = "." + ext,
            AddExtension = true,
            OverwritePrompt = false,
            FileName = $"ActivityTracker-{DateTime.Now:yyyyMMdd-HHmmss}.{ext}"
        };
        if (dialog.ShowDialog(this) != true) return;
        Dismiss();
        string file = dialog.FileName;
        if (System.IO.File.Exists(file))
        {
            Info("请选择新文件", "为避免覆盖已有数据，请选择尚不存在的文件名。"); return;
        }
        saving = true; IsEnabled = false;
        try
        {
            var state = await Bridge.Send(ActionId.Flush, 10000);
            if (state.SaveFailed || string.IsNullOrEmpty(state.DatabasePath))
            {
                Info("无法导出", "后台保存失败或使用了隔离数据库。"); return;
            }
            var today = DateOnly.FromDateTime(DateTime.Today);
            DateOnly? start = backup ? null : mode switch { 0 => today, 1 => today.AddDays(-6), _ => DateOnly.MinValue };
            await Task.Run(() => Archive.Write(state.DatabasePath, file, start, state.Display));
            Info(backup ? "备份完成" : "导出完成", file);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or System.IO.IOException or
            TimeoutException or OperationCanceledException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Info("操作未完成", "请检查磁盘空间、文件权限和托盘连接。请勿使用未完成的文件。");
        }
        finally { saving = false; IsEnabled = true; }
    }

    void Export(bool backup)
    {
        int mode = 0;
        var note = T(backup ? "包含专注时段、后台记录、应用规则和个人偏好。" : "包含日期、应用名称、分类、专注时长、音频和挂机时长。", 14, Hint);
        note.TextWrapping = TextWrapping.Wrap; note.LineHeight = 23;
        var body = Stack(T(backup ? "ActivityTracker.db" : "ActivityTracker.csv", 16, Ink, 600), Place(note, M(0, 10)));
        if (!backup)
        {
            var pick = Line(); body.Children.Add(Place(pick, M(0, 15)));
            void Draw()
            {
                pick.Children.Clear(); string[] ranges = ["今天", "最近 7 天", "全部日期"];
                for (int i = 0; i < 3; i++)
                {
                    int k = i; pick.Children.Add(Place(Btn(T(ranges[i], 14, k == mode ? onAccent : Ink), () => { mode = k; Draw(); }, "", k == mode ? accent : Paper, M(15, 7, 15, 7), Edge), M(0, 0, 6)));
                }
            }
            Draw();
        }
        body.Children.Add(Note("仅导出已保存的设置和记录。文件含个人活动数据，请妥善保管。"));
        Modal(backup ? "备份数据库" : "导出统计", body, "选择位置", () => WriteFile(backup, mode));
    }
    FrameworkElement Privacy()
    {
        var copy = Stack(T("活动记录只保存在本机", 17, Ink, 600),
            Place(T("仅按应用统计，不记录网页地址、窗口标题、按键内容或声音。", 13, Hint), M(0, 6)));
        var shield = Icon("\uEA18", 33, accent); shield.Width = 58;
        void ShowPath()
        {
            var path = T(initial.DatabasePath, 13, Hint); path.TextWrapping = TextWrapping.Wrap;
            Modal("数据位置", Stack(T("桌面预览版数据库"), Place(Pad(path, Bg, 5, new Thickness(10)), M(0, 15)),
                Note("请勿公开分享数据库或备份。")), width: 530);
        }
        var banner = Pad(Cols("58 *", shield, copy), Tint, 10, new Thickness(22, 18, 22, 18));
        return Stack(Place(banner, M(0, 24)), Header("存储"),
            Group(Row("\uE8B7", "数据位置", "查看桌面预览版的本机数据库路径",
                Plain("查看路径", ShowPath)),
                Row("\uE823", "记录保留期限", "点击保存时核对清理范围，确认后按天自动清理",
                    Choice("记录保留期限", ["永久保留", "最近 365 天", "最近 90 天", "最近 30 天"], retention, i => retention = i))),
            Header("备份与导出"), Group(
                Row("\uE74E", "完整备份", "备份统计记录和个人设置，方便换机或恢复", Plain("备份…", () => Export(true))),
                Row("\uE896", "导出统计", "按应用和日期汇总，保存为 CSV 表格", Plain("导出…", () => Export(false)))),
            Header("隐私"), Group(Row("\uED1A", "排除名单", "指定无需记录的应用，已有记录保留", Plain("管理 " + apps.Count(x => x.Rule == 2) + " 个应用", () => { filter = 2; Go(3); }))));
    }
}
