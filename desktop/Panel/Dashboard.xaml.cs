using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ActivityTracker;

public partial class Dashboard : Window
{
    private static readonly string[] LayoutNames = ["时间轴", "数据分析", "专注表盘"];
    private static readonly string[] Themes = ["系统", "浅色", "深色"];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly SemaphoreSlim requests = new(1);
    private Overview? model;
    private int failures, period, zoom;
    private long? center;
    private Period? custom;
    private (int, bool, int)? navigation;
    private bool dark;
    private static DateOnly Now => DateOnly.FromDateTime(DateTime.Today);

    public Dashboard()
    {
        InitializeComponent();
        ShowActivated = Bridge.CheckId == Guid.Empty;
        Toggle.IsEnabled = Theme.IsEnabled = false;
        Palette(0, false);
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, Bridge.Name + ".Settings");
        RegisteredWaitHandle? subscription = null;
        Loaded += async (_, _) =>
        {
            timer.Start();
            await Refresh();
            if (!IsLoaded) return;
            subscription = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (IsLoaded && !editing && !exiting) OpenSettings();
                });
            }, null, Timeout.Infinite, false);
        };
        timer.Tick += async (_, _) =>
        {
            if (IsEnabled && !editing && !exiting && requests.CurrentCount > 0) await Refresh();
        };
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            timer.Stop();
            subscription?.Unregister(null);
            signal.Dispose();
        };
        PreviewKeyDown += (_, e) =>
        {
            int index = (int)e.Key - (int)Key.D1;
            if (Keyboard.Modifiers != ModifierKeys.Control || index < 0 || index >= LayoutNames.Length) return;
            e.Handled = true;
            ChooseLayout(index);
        };
    }

    private bool exiting, exitConfirmed;

    private async void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (exitConfirmed || failures >= 2 || model == null || Bridge.CheckId != Guid.Empty) return;
        if (exiting) { e.Cancel = true; return; }
        int mode = model.Data.Display.CloseMode;
        if (mode == 0) return;
        if (mode == 1)
        {
            var choice = MessageBox.Show(this, "是否继续在托盘记录？选择“否”将保存并退出。",
                Title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (choice == MessageBoxResult.Yes) return;
            if (choice == MessageBoxResult.Cancel) { e.Cancel = true; return; }
        }
        e.Cancel = true;
        exiting = true;
        timer.Stop();
        await Task.Yield();
        try
        {
            var response = await Bridge.Send(ActionId.Exit, 8000);
            if (response.SaveFailed) MessageBox.Show(this, "保存失败，已暂停记录，请检查磁盘后重试。", Title);
            else { exitConfirmed = true; Close(); }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException
            or UnauthorizedAccessException or System.Text.Json.JsonException)
        { MessageBox.Show(this, "无法确认后台是否已保存退出，请检查托盘。", Title); }
        finally { exiting = false; if (!exitConfirmed) timer.Start(); }
    }

    private Period SelectedRange()
    {
        var day = Now;
        return period switch
        {
            1 => new(day.AddDays(-((int)day.DayOfWeek + 6) % 7), day),
            2 => new(new(day.Year, day.Month, 1), day),
            3 => new(DateOnly.MinValue, day),
            4 when custom != null => custom,
            _ => new(day, day)
        };
    }

    private async void OnPeriod(object sender, RoutedEventArgs e)
    {
        period = int.Parse((string)((Button)sender).Tag);
        await ChangeRange();
    }

    private async void OnDate(object sender, RoutedEventArgs e)
    {
        var range = Editors.Dates(this, model?.Range ?? SelectedRange());
        if (range == null) return;
        custom = range;
        period = 4;
        await ChangeRange();
    }

    private async void SelectDay(DateOnly day)
    {
        custom = new(day, day);
        period = day == Now ? 0 : 4;
        await ChangeRange();
    }

    private Task ChangeRange()
    {
        zoom = 0;
        center = null;
        Scroller.ScrollToHome();
        return Refresh();
    }

    private void OnZoom(object sender, RoutedEventArgs e)
    {
        if (model == null) return;
        var (a, b) = Board.Bounds(model);
        long half = (b - a) >> (zoom + 1);
        switch ((string)((Button)sender).Tag)
        {
            case "left": center = Math.Max(a + half, (center ?? b - half) - half); break;
            case "right": center = Math.Min(b - half, (center ?? b - half) + half); break;
            case "in": zoom = Math.Min(5, zoom + 1); break;
            case "out": if (zoom > 0 && --zoom == 0) center = null; break;
        }
        if (center.HasValue)
        {
            half = (b - a) >> (zoom + 1);
            center = Math.Clamp(center.Value, a + half, b - half);
        }
        RenderBoard();
    }

    private void EditList() => OpenSettings(3, 1);
    private void EditApp(string? key = null) => OpenSettings(3, 0, key);

    private async void ChooseLayout(int index)
    {
        if (model == null || index == model.Data.Display.Layout) return;
        Scroller.ScrollToHome();
        await Refresh(ActionId.SetDisplay, model.Data.Display with { Layout = index });
    }

    private async void OnTheme(object sender, RoutedEventArgs e)
    {
        if (model == null) return;
        var display = model.Data.Display;
        await Refresh(ActionId.SetDisplay, display with { Theme = (display.Theme + 1) % Themes.Length });
    }

    private async void OnToggle(object sender, RoutedEventArgs e) =>
        await Refresh(model?.Data.Paused == true ? ActionId.Resume : ActionId.Pause);

    private async void OnRefresh(object sender, RoutedEventArgs e) => await Refresh();

    private async Task Refresh(ActionId action = ActionId.Report, DisplayOptions? options = null)
    {
        await requests.WaitAsync();
        try
        {
            if (!IsLoaded) return;
            if (action != ActionId.Report)
            {
                var reply = await Bridge.Send(action, 7000, display: options);
                if (reply.SettingsError != null)
                {
                    MessageBox.Show(this, reply.SettingsError, Title);
                    return;
                }
            }
            var snapshot = await Bridge.Send(ActionId.Report, 5500, range: SelectedRange());
            if (!IsLoaded) return;
            failures = 0;
            if (snapshot.SettingsError != null)
            {
                Note.Text = snapshot.SettingsError;
                return;
            }
            Present(snapshot);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException
                                   or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Status.Text = "后台连接中断";
            Lamp.Fill = Brushes.DarkOrange;
            Toggle.IsEnabled = Theme.IsEnabled = false;
            timer.Interval = TimeSpan.FromSeconds(2);
            if (++failures >= 2 && IsLoaded) Close();
        }
        finally { requests.Release(); }
    }

    private void Present(Snapshot snapshot)
    {
        var next = new Overview(snapshot);
        if (next.Range != model?.Range) { zoom = 0; center = null; }
        model = next;
        var display = snapshot.Display;
        int layout = Math.Min(display.Layout, LayoutNames.Length - 1);
        dark = display.Theme == 2 || (display.Theme == 0 && SystemDark());
        if (navigation != (layout, dark, display.Hue)) Palette(layout, dark, display.Hue);
        timer.Interval = TimeSpan.FromSeconds(next.Single && next.Range.Last == Now ? 3 : 15);
        SettingsButton.IsEnabled = Toggle.IsEnabled = Theme.IsEnabled = true;
        Toggle.Content = snapshot.Paused ? "继续记录" : "暂停记录";
        Theme.Content = "主题 · " + Themes[display.Theme];
        Status.Text = snapshot.SaveFailed ? "保存失败，等待重试" : snapshot.Paused ? "已暂停" : "正在记录";
        Lamp.Fill = snapshot.SaveFailed ? Brushes.OrangeRed : snapshot.Paused ? Brushes.DarkGoldenrod : Brushes.SeaGreen;
        Audio.Text = "音频检测 · " + snapshot.AudioStatus;
        Note.Text = "仅存本机   ·   点击应用名可编辑名称与分类";
        Headline.Text = LayoutNames[layout];
        DateTitle.Content = next.Single ? $"{next.Range.First:yyyy.MM.dd  ddd}" :
            $"{next.Range.First:yyyy.MM.dd} – {next.Range.Last:yyyy.MM.dd}";
        Button[] ranges = [Today, Week, Month, All, Custom];
        for (int i = 0; i < ranges.Length; i++)
        {
            ranges[i].Background = i == period ? (Brush)Resources["Active"] : Brushes.Transparent;
            ranges[i].Foreground = i == period ? Brushes.White : (Brush)Resources["Ink"];
        }
        RenderBoard();
    }

    private void RenderBoard()
    {
        if (model == null) return;
        ZoomTools.Visibility = model.Single && !model.IsEmpty && model.Data.Display.Layout == 0
            ? Visibility.Visible : Visibility.Collapsed;
        Less.IsEnabled = Back.IsEnabled = Forward.IsEnabled = zoom > 0;
        More.IsEnabled = zoom < 5;
        Host.Child = new Board(model, dark, EditApp, SelectDay, zoom, center);
    }

    private void OnSettings(object sender, RoutedEventArgs args) => OpenSettings();
    private bool editing;

    private async void OpenSettings(int page = 0, int filter = 0, string? key = null)
    {
        if (model == null || !IsEnabled || editing) return;
        editing = true;
        timer.Stop();
        try
        {
            var snapshot = await Bridge.Send(ActionId.Catalog, 7000);
            if (!IsLoaded) return;
            if (snapshot.SettingsError != null) { MessageBox.Show(this, snapshot.SettingsError, Title); return; }
            new Settings(snapshot, page, filter, key) { Owner = this }.ShowDialog();
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException
            or UnauthorizedAccessException or System.Text.Json.JsonException)
        { if (IsLoaded) MessageBox.Show(this, "无法打开设置，请检查托盘连接。", Title); }
        finally { editing = false; if (IsLoaded) timer.Start(); }
        await Refresh();
    }

    internal static bool SystemDark()
    {
        try
        {
            return Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        }
        catch (Exception e) when (e is IOException or System.Security.SecurityException or UnauthorizedAccessException)
        { return false; }
    }

    private void Palette(int layout, bool night, int hue = 0)
    {
        navigation = (layout, night, hue);
        bool compact = layout == 1, top = layout == 2;
        SolidColorBrush Paint(string color) => new((Color)ColorConverter.ConvertFromString(color));
        Resources["Ink"] = Paint(night ? "#EFF4FA" : "#182637");
        Resources["Paper"] = Paint(compact ? night ? "#101722" : "#F3F5FA" : night ? "#151C28" : "#FFFFFF");
        Resources["Muted"] = Paint(night ? "#A5B2C6" : "#607086");
        Resources["Tone"] = Paint(night ? "#273345" : compact ? "#E5E7F5" : "#F0F3F7");
        Resources["Active"] = Paint(Settings.ColorFor(hue, false));
        Rail.Background = Paint(compact ? "#202442" : night ? "#101722" : "#F3F6FA");
        Rail.Width = compact ? 76 : 205;
        Brand.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Rail.Visibility = top ? Visibility.Collapsed : Visibility.Visible;
        Tabs.Visibility = top ? Visibility.Visible : Visibility.Collapsed;
        Nav.Children.Clear();
        Tabs.Children.Clear();
        string[] glyphs = ["\uE81C", "\uE9D2", "\uE823"];
        for (int i = 0; i < LayoutNames.Length; i++)
        {
            int index = i;
            Add(LayoutNames[i], glyphs[i], () => ChooseLayout(index), i == layout, $"  Ctrl+{i + 1}");
        }
        Add("应用管理", "\uECAA", () => EditApp());
        Add("挂机名单", "\uE8FD", EditList);

        void Add(string text, string glyph, Action handler, bool active = false, string shortcut = "")
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock { Text = glyph, FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 18, VerticalAlignment = VerticalAlignment.Center });
            if (!compact) content.Children.Add(new TextBlock { Text = text, Margin = new Thickness(12, 0, 0, 0) });
            var button = new Button
            {
                Content = content, ToolTip = text + shortcut, Margin = new Thickness(4, 4, 4, 4),
                Padding = new Thickness(12, 11, 12, 11),
                HorizontalContentAlignment = compact || top ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                Background = active ? (Brush)Resources["Active"] : Brushes.Transparent,
                Foreground = active || compact ? Brushes.White : (Brush)Resources["Ink"]
            };
            AutomationProperties.SetName(button, text);
            button.Click += (_, _) => handler();
            (top ? Tabs : Nav).Children.Add(button);
        }
    }
}
