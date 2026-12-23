using Microsoft.Data.Sqlite;
using System.Diagnostics;

namespace ActivityTracker;

internal sealed class Tray : ApplicationContext
{
    private readonly History history;
    private readonly FocusClock clock;
    private readonly AudioMonitor audio = new();
    private string[] allowed;
    private DisplayOptions display;
    private AppRules rules;
    private HashSet<string> hidden;
    private DateOnly adjustedDay;
    private long removedFocus;
    private readonly EventWaitHandle settingsSignal = new(false, EventResetMode.AutoReset, Bridge.Name + ".Settings");
    private readonly NotifyIcon icon = new();
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripMenuItem toggle = new();
    private readonly System.Windows.Forms.Timer pulse = new() { Interval = 1000 };
    private readonly CancellationTokenSource stop = new();
    private DateOnly maintained;
    private long flushed = Environment.TickCount64;
    private bool paused, saveFailed, quitting, disposed;
    private Process? panel;
    private readonly bool silent;

    public Tray(History history, bool silent)
    {
        this.silent = silent;
        this.history = history;
        allowed = history.LoadAllowlist();
        display = history.LoadDisplay();
        hidden = History.HiddenSystemApps(display);
        rules = new(display, allowed);
        clock = new(history.Read);
        ConfigureTiming();
        Microsoft.Win32.SystemEvents.PowerModeChanged += PowerChanged;
        clock.Recorded += history.Add;
        clock.Accompanied += history.AddBackground;
        icon.Icon = TrayArt.Make();
        icon.ContextMenuStrip = menu;
        icon.DoubleClick += (_, _) => OpenPanel();
        menu.Items.Add("查看今日专注", null, (_, _) => OpenPanel());
        menu.Items.Add("设置", null, (_, _) =>
        {
            settingsSignal.Set();
            OpenPanel();
        });
        menu.Items.Add(toggle);
        toggle.Click += (_, _) => Handle(paused ? ActionId.Resume : ActionId.Pause);
        menu.Items.Add("保存并退出", null, (_, _) => Handle(ActionId.Exit));
        if (display.KeepDays > 0) Save();
        pulse.Tick += (_, _) => SampleNow();
        SampleNow();
        icon.Visible = true;
        pulse.Start();
        Application.Idle += Start;
    }

    private async void Start(object? sender, EventArgs args)
    {
        Application.Idle -= Start;
        if (!silent) OpenPanel();
        try { await Bridge.Serve(Handle, stop.Token); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            icon.ShowBalloonTip(4000, "ActivityTracker", "本地连接失败，请重启桌面版。", ToolTipIcon.Error);
        }
    }

    private void OpenPanel()
    {
        if (quitting) return;
        try
        {
            if (panel is { HasExited: false })
            {
                panel.Refresh();
                TrayArt.Activate(panel.MainWindowHandle);
                return;
            }
            panel?.Dispose();
            panel = Process.Start(new ProcessStartInfo(
                Path.Combine(AppContext.BaseDirectory, "ui", "ActivityTracker.Panel.exe"))
                { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            panel = null;
            icon.ShowBalloonTip(4000, "无法打开看板", "请检查安装目录中的 ui 文件夹。", ToolTipIcon.Error);
        }
    }

    private int powerTransition;

    private void PowerChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode != Microsoft.Win32.PowerModes.StatusChange)
            Interlocked.Exchange(ref powerTransition, 1);
    }

    private void ConfigureTiming()
    {
        pulse.Interval = display.Interval * 1000;
        clock.Configure(display);
    }

    // 被排除的应用不会再产生新时段。只需在换日、重载规则时核算历史扣减量。
    private long RemovedFocus(Day day)
    {
        if (adjustedDay != day.Date)
        {
            removedFocus = day.Spans.Where(s => hidden.Contains(s.App)).Sum(s => s.Duration);
            adjustedDay = day.Date;
        }
        return removedFocus;
    }

    private void SampleNow()
    {
        if (Interlocked.Exchange(ref powerTransition, 0) != 0) clock.Reset();
        long tick = Environment.TickCount64;
        if (!paused || clock.Today.Date != DateOnly.FromDateTime(DateTime.Now))
        {
            try
            {
                var sample = paused ? default : Foreground.Read() with
                {
                    Audio = audio.Read().Apps,
                    Standby = RunningApps.Read(rules.Watch)
                };
                clock.Observe(DateTime.Now, tick, rules.Apply(sample));
                if (paused) clock.Reset();
            }
            catch (SqliteException) { clock.Reset(); saveFailed = true; }
        }
        if (tick - flushed >= 30_000) Save();
        var span = TimeSpan.FromMilliseconds(clock.Today.Focus - RemovedFocus(clock.Today));
        toggle.Text = paused ? "继续记录" : "暂停记录";
        icon.Text = $"ActivityTracker · 今日专注 {span:hh\\:mm\\:ss}" +
            (saveFailed ? " · 保存失败" : paused ? " · 已暂停" : "");
        if (quitting) ExitThread();
    }

    private void Save()
    {
        flushed = Environment.TickCount64;
        try
        {
            history.Flush();
            var today = DateOnly.FromDateTime(DateTime.Today);
            if (maintained != today)
            {
                history.Maintain(display.KeepDays, today);
                maintained = today;
            }
            saveFailed = false;
        }
        catch (SqliteException)
        {
            saveFailed = true;
            icon.ShowBalloonTip(4000, "保存失败", "数据仍在内存中，请检查磁盘并重试。", ToolTipIcon.Error);
        }
    }

    private Snapshot Handle(ActionId action, string[]? names = null, Period? range = null,
        DisplayOptions? options = null)
    {
        string? error = null;
        if (action == ActionId.SetDisplay && options != null && !quitting)
        {
            try
            {
                var next = options.StandbyKeys == null ? allowed : Standby.Normalize(options.StandbyKeys);
                bool changeRules = !next.SequenceEqual(allowed) || !display.Aliases.SequenceEqual(options.Aliases) ||
                    !display.Excluded.SequenceEqual(options.Excluded);
                bool changed = changeRules || display.Interval != options.Interval || display.IdleMinutes != options.IdleMinutes ||
                    display.ExemptAudio != options.ExemptAudio;
                if (changed) SampleNow();
                history.SavePreferences(options, next);
                allowed = next;
                display = options with { StandbyKeys = null, Confirmation = null };
                rules = new(display, allowed);
                hidden = History.HiddenSystemApps(display);
                adjustedDay = default;
                if (changeRules)
                {
                    clock.Reset();
                    SampleNow();
                }
                if (changed) ConfigureTiming();
            }
            catch (SqliteException) { error = "无法保存设置，请重试。"; }
            catch (ArgumentException ex) { error = ex.Message; }
        }
        if (action == ActionId.SetAllowlist && names != null && !quitting)
        {
            try
            {
                history.SaveAllowlist(names);
                allowed = names;
                rules = new(display, allowed);
                SampleNow();
            }
            catch (SqliteException) { error = "保存失败，请检查磁盘空间并重试。"; }
        }
        if (action == ActionId.Flush) Save();
        if (action == ActionId.Show) OpenPanel();
        if (action is ActionId.Pause or ActionId.Exit && !quitting)
        {
            SampleNow();
            clock.Reset();
            paused = true;
            Save();
            quitting = action == ActionId.Exit && !saveFailed;
            if (quitting) pulse.Interval = 200;
        }
        else if (action == ActionId.Resume && paused && !quitting)
        {
            paused = false;
            SampleNow();
        }
        toggle.Text = paused ? "继续记录" : "暂停记录";
        var day = clock.Today;
        int window = panel is { HasExited: false } ? panel.Id : 0;
        if (action == Bridge.ReadCounters)
        {
            long removed = RemovedFocus(day);
            return new Snapshot(Environment.ProcessId, window, paused, saveFailed,
                day.Awake - removed, day.Focus - removed, []);
        }
        var snapshot = new Snapshot(Environment.ProcessId, window, paused, saveFailed, day.Awake, day.Focus,
            range == null ? day.Spans.ToArray() : [])
        {
            Background = range == null ? day.Background.ToArray() : [], Allowed = allowed, Display = display,
            DatabasePath = action is ActionId.Catalog or ActionId.Flush ? history.FilePath : "",
            AudioStatus = audio.Read().State, SettingsError = error
        };
        if (action == ActionId.Inspect && options is { KeepDays: > 0 })
        {
            try { return snapshot with { Impact = history.Inspect(options.KeepDays, DateOnly.FromDateTime(DateTime.Today)) }; }
            catch (SqliteException) { return snapshot with { SettingsError = "无法核对清理范围，设置未更改。" }; }
        }
        if (action == ActionId.Catalog)
        {
            try { return snapshot with { KnownApps = history.Catalog() }; }
            catch (SqliteException) { return snapshot with { SettingsError = "应用列表暂不可用。" }; }
        }
        if (range == null) return snapshot;
        try { return history.Report(snapshot, range, day); }
        catch (SqliteException) { return snapshot with { SettingsError = "历史记录暂不可用，请刷新重试。" }; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerChanged;
            Application.Idle -= Start;
            stop.Cancel();
            pulse.Dispose();
            audio.Dispose();
            panel?.Dispose();
            settingsSignal.Dispose();
            icon.Icon?.Dispose();
            icon.Dispose();
            menu.Dispose();
            stop.Dispose();
        }
        base.Dispose(disposing);
    }
}
