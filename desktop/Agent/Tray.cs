using Microsoft.Data.Sqlite;

namespace ActivityTracker;

internal sealed class Tray : ApplicationContext
{
    private readonly History history;
    private readonly FocusClock clock;
    private readonly NotifyIcon icon = new();
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripMenuItem toggle = new();
    private readonly System.Windows.Forms.Timer pulse = new() { Interval = 1000 };
    private readonly CancellationTokenSource stop = new();
    private long flushed = Environment.TickCount64;
    private bool paused, saveFailed, quitting, disposed;

    public Tray(History history)
    {
        this.history = history;
        clock = new(history.Read);
        clock.Recorded += history.Add;
        icon.Icon = SystemIcons.Application;
        icon.ContextMenuStrip = menu;
        menu.Items.Add(toggle);
        toggle.Click += (_, _) => Handle(paused ? ActionId.Resume : ActionId.Pause);
        menu.Items.Add("保存并退出", null, (_, _) => Handle(ActionId.Exit));
        pulse.Tick += (_, _) => SampleNow();
        SampleNow();
        icon.Visible = true;
        pulse.Start();
        Application.Idle += Start;
    }

    private async void Start(object? sender, EventArgs args)
    {
        Application.Idle -= Start;
        try { await Bridge.Serve(Handle, stop.Token); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            icon.ShowBalloonTip(4000, "ActivityTracker", "本地连接失败，请重启桌面版。", ToolTipIcon.Error);
        }
    }

    private void SampleNow()
    {
        long tick = Environment.TickCount64;
        if (!paused)
        {
            try { clock.Observe(DateTime.Now, tick, Foreground.Read()); }
            catch (SqliteException) { clock.Reset(); saveFailed = true; }
        }
        if (tick - flushed >= 30_000) Save();
        var span = TimeSpan.FromMilliseconds(clock.Today.Focus);
        toggle.Text = paused ? "继续记录" : "暂停记录";
        icon.Text = $"ActivityTracker · 今日专注 {span:hh\\:mm\\:ss}" +
            (saveFailed ? " · 保存失败" : paused ? " · 已暂停" : "");
        if (quitting) ExitThread();
    }

    private void Save()
    {
        flushed = Environment.TickCount64;
        try { history.Flush(); saveFailed = false; }
        catch (SqliteException)
        {
            saveFailed = true;
            icon.ShowBalloonTip(4000, "保存失败", "数据仍在内存中，请检查磁盘并重试。", ToolTipIcon.Error);
        }
    }

    private Snapshot Handle(ActionId action)
    {
        if (action is ActionId.Pause or ActionId.Exit && !quitting)
        {
            SampleNow();
            clock.Reset();
            paused = true;
            Save();
            quitting = action == ActionId.Exit && !saveFailed;
        }
        else if (action == ActionId.Resume && paused && !quitting)
        {
            paused = false;
            SampleNow();
        }
        toggle.Text = paused ? "继续记录" : "暂停记录";
        var day = clock.Today;
        return new(Environment.ProcessId, 0, paused, saveFailed, day.Awake, day.Focus, day.Spans.ToArray());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            Application.Idle -= Start;
            stop.Cancel();
            pulse.Dispose();
            icon.Dispose();
            menu.Dispose();
            stop.Dispose();
        }
        base.Dispose(disposing);
    }
}
