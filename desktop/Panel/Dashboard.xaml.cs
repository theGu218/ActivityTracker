using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace ActivityTracker;

public partial class Dashboard : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool busy, paused;
    private int failures;
    private string[] allowed = [];

    public Dashboard()
    {
        InitializeComponent();
        ShowActivated = Bridge.CheckId == Guid.Empty;
        Loaded += async (_, _) => { timer.Start(); await Refresh(ActionId.Read); };
        timer.Tick += async (_, _) => await Refresh(ActionId.Read);
        Closed += (_, _) => timer.Stop();
    }

    private async void OnEditList(object sender, RoutedEventArgs args)
    {
        var editor = new AllowlistEditor(allowed) { Owner = this };
        if (editor.ShowDialog() == true) await Refresh(ActionId.Read);
    }

    private async void OnToggle(object sender, RoutedEventArgs args) =>
        await Refresh(paused ? ActionId.Resume : ActionId.Pause);

    private async Task Refresh(ActionId action)
    {
        if (busy) return;
        busy = true;
        try
        {
            var snapshot = await Bridge.Send(action, 2500);
            failures = 0;
            paused = snapshot.Paused;
            allowed = snapshot.Allowed;
            EditList.IsEnabled = true;
            Toggle.IsEnabled = true;
            Toggle.Content = paused ? "继续记录" : "暂停记录";
            Status.Text = snapshot.SaveFailed ? "保存失败，等待重试" : paused ? "已暂停" : "正在记录";
            Lamp.Fill = snapshot.SaveFailed ? Brushes.OrangeRed : paused ? Brushes.DarkGoldenrod : Brushes.SeaGreen;
            var model = new Overview(snapshot);
            DataContext = model;
            Empty.Visibility = model.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
            Chart.Update(model);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException
                                   or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Status.Text = "后台连接中断";
            Lamp.Fill = Brushes.DarkOrange;
            Toggle.IsEnabled = false;
            EditList.IsEnabled = false;
            if (++failures >= 2) Close();
        }
        finally { busy = false; }
    }
}
