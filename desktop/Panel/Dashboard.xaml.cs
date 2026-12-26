using System.IO;
using System.Windows;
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
    private int failures, period, quickReads;
    private Period? custom;
    private DateOnly? anchor;
    private (int, bool, int, int)? navigation;
    private bool dark, briefExpanded;

    private void ToggleBrief()
    {
        briefExpanded = !briefExpanded;
        if (report.Data.Display.Layout == 0) Table();
        else RenderBoard();
    }

    private void RenderBoard() =>
        Host.Child = new Board(report, dark, EditApp, SelectDay, briefExpanded, ToggleBrief);
    private static DateOnly Now => DateOnly.FromDateTime(DateTime.Today);

    public Dashboard()
    {
        InitializeComponent();
        Width = Math.Max(MinWidth, Math.Min(Width, SystemParameters.WorkArea.Width - 24));
        Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height - 24));
        InitializeTimeline();
        TimelinePanel.SizeChanged += (_, _) => PlaceSummary();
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
            CheckStartup();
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
            if (Overlay.IsVisible || WindowState == WindowState.Minimized || !IsEnabled || editing ||
                exiting || requests.CurrentCount == 0) return;
            bool counters = failures == 0 && model is { Single: true } && first == Now &&
                model.Data.Display.Layout == 0 && quickReads < 2;
            await Refresh(counters ? Bridge.ReadCounters : ActionId.Report);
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
            if (Overlay.IsVisible)
            {
                if (e.Key == System.Windows.Input.Key.Escape) Overlay.Visibility = Visibility.Collapsed;
                return;
            }
            int index = (int)e.Key - (int)System.Windows.Input.Key.D1;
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
        var day = anchor ?? Now;
        var monday = day.AddDays(-((int)day.DayOfWeek + 6) % 7);
        var month = new DateOnly(day.Year, day.Month, 1);
        DateOnly Through(DateOnly end) => end > Now ? Now : end;
        return period switch
        {
            1 => new(monday, Through(monday.AddDays(6))),
            2 => new(month, Through(month.AddMonths(1).AddDays(-1))),
            3 => new(DateOnly.MinValue, Now),
            4 when custom != null => custom,
            _ => new(day, day)
        };
    }

    private async void OnPeriod(object sender, RoutedEventArgs e)
    {
        anchor = null;
        period = int.Parse((string)((Button)sender).Tag);
        await ChangeRange();
    }

    private async void OnDate(object sender, RoutedEventArgs e)
    {
        var range = Editors.Dates(this, model?.Range ?? SelectedRange());
        if (range == null) return;
        anchor = null;
        custom = range;
        period = 4;
        await ChangeRange();
    }

    private async void SelectDay(DateOnly day)
    {
        anchor = null;
        custom = new(day, day);
        period = day == Now ? 0 : 4;
        await ChangeRange();
    }

    private Task ChangeRange()
    {
        Scroller.ScrollToHome();
        SideScroll.ScrollToHome();
        return Refresh();
    }

    private async void OnMove(object sender, RoutedEventArgs e)
    {
        if (model == null) return;
        int direction = int.Parse((string)((Button)sender).Tag);
        if (period is 1 or 2)
        {
            var start = period == 1 ? first.AddDays(direction * 7) : first.AddMonths(direction);
            var end = period == 1 ? start.AddDays(6) : start.AddMonths(1).AddDays(-1);
            anchor = end >= Now ? null : start;
            await ChangeRange();
        }
        else if (model.Single) SelectDay(first.AddDays(direction));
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
            if (action == Bridge.ReadCounters)
            {
                var counters = await Bridge.Send(action, 2500);
                if (!IsLoaded || model == null || !model.Single || first != Now) return;
                if (counters.Paused == model.Data.Paused && counters.SaveFailed == model.Data.SaveFailed)
                {
                    quickReads++;
                    UpdateCounters(counters);
                    return;
                }
            }
            else if (action != ActionId.Report)
            {
                var reply = await Bridge.Send(action, 7000, display: options);
                if (reply.SettingsError != null)
                {
                    MessageBox.Show(this, reply.SettingsError, Title);
                    return;
                }
            }
            var range = SelectedRange();
            var snapshot = await Bridge.Send(ActionId.Report, 5500, range: range);
            if (!IsLoaded || range != SelectedRange()) return;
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
        if (next.Range != model?.Range || snapshot.Display.Layout != model?.Data.Display.Layout)
        {
            briefExpanded = false;
            zoom = offset = 0;
            Scroll.ScrollToTop();
            Overlay.Visibility = Visibility.Collapsed;
        }
        model = next;
        var display = snapshot.Display;
        int layout = Math.Min(display.Layout, LayoutNames.Length - 1);
        dark = display.Theme == 2 || (display.Theme == 0 && SystemDark());
        if (navigation != (layout, dark, display.Hue, display.Style)) Palette(layout, dark, display.Hue);
        quickReads = 0;
        timer.Interval = TimeSpan.FromSeconds(next.Single && next.Range.Last == Now ? (layout == 0 ? 1 : 3) : 15);
        SettingsButton.IsEnabled = Toggle.IsEnabled = Theme.IsEnabled = true;
        Toggle.Content = snapshot.Paused ? "继续记录" : "暂停记录";
        Theme.Content = display.Theme switch { 1 => "\uE706", 2 => "\uE708", _ => "\uE7F4" };
        Theme.ToolTip = $"主题 · {Themes[display.Theme]}，切换到{Themes[(display.Theme + 1) % Themes.Length]}";
        Status.Text = snapshot.SaveFailed ? "保存失败，等待重试" : snapshot.Paused ? "已暂停" : "正在记录";
        Lamp.Fill = snapshot.SaveFailed ? Brushes.OrangeRed : snapshot.Paused ? Brushes.DarkGoldenrod : Brushes.SeaGreen;
        Note.Text = "仅存本机    ·    音频检测 " + snapshot.AudioStatus +
            (display.Excluded.Contains("activitytracker.panel.exe") ? "    ·    已手动排除本看板" :
             next.HiddenFocus > 0 ? $"    ·    前台使用含已隐藏应用 {Overview.Minutes(next.HiddenFocus)}" : "");
        Headline.Text = period switch
        {
            1 => anchor == null ? "本周" : "周概览",
            2 => anchor == null ? "本月" : "月概览",
            3 => "累计",
            _ when next.Single => first == Now ? "今天" : first == Now.AddDays(-1) ? "昨天" : "每日概览",
            _ => "自定义"
        };
        Previous.Visibility = Next.Visibility = next.Single || period is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
        Previous.IsEnabled = first > DateOnly.MinValue;
        Next.IsEnabled = last < Now;
        DateTitle.Content = next.Single ? $"{next.Range.First:yyyy.MM.dd  ddd}" :
            $"{next.Range.First:yyyy.MM.dd} – {next.Range.Last:yyyy.MM.dd}";
        Week.Content = period == 1 && anchor != null ? "周" : "本周";
        Month.Content = period == 2 && anchor != null ? "月" : "本月";
        Button[] ranges = [Today, Week, Month, All, Custom];
        for (int i = 0; i < ranges.Length; i++)
        {
            var button = ranges[i];
            button.Background = i == period ? B(Ink) : Brushes.Transparent;
            button.Foreground = i == period ? B(look.Bg) : B(Ink);
            button.BorderThickness = new(1);
            button.BorderBrush = B(i == period ? Ink : Rule);
            button.FontSize = 13;
            button.Padding = new(15, 6, 15, 6);
            button.Margin = new(0, 0, 7, 0);
        }
        TimelinePanel.Visibility = layout == 0 ? Visibility.Visible : Visibility.Collapsed;
        Scroller.Visibility = layout == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (layout == 0)
        {
            Host.Child = null;
            RenderTimeline();
        }
        else
        {
            Rows.Children.Clear();
            RenderBoard();
        }
    }

    private void OnSettings(object sender, RoutedEventArgs args) => OpenSettings();
    private void CheckStartup()
    {
        try
        {
            RepairStartup.Visibility = new StartupLink().Read().Stale ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception)
        {
            // 无法读取或同名的第三方快捷方式交给设置页处理，不影响看板。
            RepairStartup.Visibility = Visibility.Collapsed;
        }
    }
    private bool editing;

    private async void OpenSettings(int page = 0, int filter = 0, string? key = null)
    {
        if (model == null || !IsEnabled || editing) return;
        Overlay.Visibility = Visibility.Collapsed;
        editing = true;
        timer.Stop();
        try
        {
            var snapshot = await Bridge.Send(ActionId.Catalog, 7000);
            if (!IsLoaded) return;
            if (snapshot.SettingsError != null) { MessageBox.Show(this, snapshot.SettingsError, Title); return; }
            new Settings(snapshot, page, filter, key) { Owner = this }.ShowDialog();
            CheckStartup();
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
        navigation = (layout, night, hue, model?.Data.Display.Style ?? 0);
        Resources["Ink"] = B(Ink);
        Resources["Muted"] = B(Muted);
        Resources["Paper"] = B(Paper);
        Resources["Soft"] = B(Soft);
        Resources["Rule"] = B(Rule);
        Resources["Back"] = B(look.Bg);
        Resources["Subtle"] = B(look.Bg);
        Resources["Hover"] = B(look.Hover);
        Resources["Active"] = B(Strong);
        Resources["OnAccent"] = B(look.OnAccent);
        Resources["Error"] = B(look.Error);
        Resources["Radius"] = new CornerRadius(look.Radius);
        Resources["ControlRadius"] = new CornerRadius(look.Control);
        Resources["Rail"] = B(look.Rail);
        Resources["Mark"] = B(Accent);
        Wordmark.FontFamily = new(look.Heading);
        Headline.FontFamily = new(look.Heading);
        DateTitle.FontFamily = new(look.Digits);
        Icon = new DrawingImage(new DrawingGroup
        {
            Children =
            {
                new GeometryDrawing(B(Accent), null, new RectangleGeometry(new Rect(0, 0, 32, 32), 8, 8)),
                new GeometryDrawing(null, new Pen(B(look.OnAccent), 3), Geometry.Parse("M9,12 V20 M16,6 V26 M23,10 V22"))
            }
        });
        Tabs.Children.Clear();
        string[] glyphs = ["\uE9D2", "\uE9D9", "\uE823"];
        for (int i = 0; i < LayoutNames.Length; i++)
        {
            int index = i;
            Nav(glyphs[i], LayoutNames[i], () => ChooseLayout(index), i == layout, $"  Ctrl+{i + 1}");
        }
        Tabs.Children.Add(new Border { Height = 1, Margin = new(10, 15, 10, 15), Background = B(Rule) });
        Nav("\uECAA", "应用管理", () => EditApp());
        Nav("\uE8FD", "挂机名单", EditList);

        void Nav(string glyph, string label, Action click, bool active = false, string keys = "")
        {
            var symbol = T(glyph, 16, active ? Strong : Muted);
            symbol.FontFamily = Symbols;
            var b = Btn(Line(symbol, Space(13), T(label, 14, active ? Ink : Muted, active ? 650 : 450)), label + keys, click);
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Padding = new(13, 11, 10, 11);
            b.Margin = new(0, 2, 0, 2);
            if (active) b.Background = B("#24" + Accent[1..]);
            Tabs.Children.Add(b);
        }
    }
}
