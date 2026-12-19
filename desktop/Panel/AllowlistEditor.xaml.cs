using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace ActivityTracker;

public partial class AllowlistEditor : Window
{
    public AllowlistEditor(string[] allowed)
    {
        InitializeComponent();
        Names.Text = string.Join(Environment.NewLine, allowed.Select(key => key switch
        {
            "mumu" => "MuMuPlayer.exe", "steam" => "Steam.exe", "qq" => "QQ.exe",
            "wechat" => "WeChat.exe", _ => key
        }));
    }

    public static string[] Parse(string text) => Standby.Normalize(
        text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private void OnBrowse(object sender, RoutedEventArgs args)
    {
        var picker = new OpenFileDialog { Filter = "应用程序 (*.exe)|*.exe", Multiselect = true };
        if (picker.ShowDialog(this) != true) return;
        foreach (var name in picker.SafeFileNames)
            Names.AppendText((Names.Text.Length == 0 ? "" : Environment.NewLine) + name);
        Names.ScrollToEnd();
    }

    private async void OnSave(object sender, RoutedEventArgs args)
    {
        Save.IsEnabled = false;
        try
        {
            var list = Parse(Names.Text);
            var result = await Bridge.Send(ActionId.SetAllowlist, 7000, list);
            if (!IsVisible) return;
            if (result.SettingsError != null) Error.Text = result.SettingsError;
            else if (!result.Allowed.SequenceEqual(list)) Error.Text = "名单没有更新，请重新打开桌面版。";
            else DialogResult = true;
        }
        catch (ArgumentException ex) { Error.Text = ex.Message; }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException
                                    or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Error.Text = "无法确认保存结果，请检查后台连接。";
        }
        finally { Save.IsEnabled = true; }
    }
}
