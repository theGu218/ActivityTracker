namespace ActivityTracker;

public readonly record struct Sample(string? App, long IdleMs, string[]? Audio = null, string[]? Standby = null, bool Excluded = false);
public record FocusSpan(string App, long Start, long Duration, bool NewUse);
public record BackgroundSpan(string App, long Start, long Duration, bool Audio);
public sealed class Day(DateOnly date)
{
    public DateOnly Date { get; } = date;
    public long Awake { get; set; }
    public long Focus { get; private set; }
    public List<FocusSpan> Spans { get; } = [];
    public List<BackgroundSpan> Background { get; } = [];
    private readonly Dictionary<string, int> tails = [];

    public void AddBackground(BackgroundSpan span)
    {
        if (tails.TryGetValue(span.App, out int index) && Background[index].Start == span.Start &&
            Background[index].Audio == span.Audio)
            Background[index] = span with { Duration = Background[index].Duration + span.Duration };
        else
        {
            tails[span.App] = Background.Count;
            Background.Add(span);
        }
    }

    public void Append(FocusSpan span)
    {
        Focus += span.Duration;
        if (!span.NewUse && Spans.Count > 0 && Spans[^1].App == span.App)
            Spans[^1] = Spans[^1] with { Duration = Spans[^1].Duration + span.Duration };
        else
            Spans.Add(span);
    }
}

public sealed class FocusClock(Func<DateOnly, Day>? load = null)
{
    public Day Today { get; private set; } = new(default);
    public event Action<DateOnly, long, FocusSpan?>? Recorded;
    public event Action<DateOnly, BackgroundSpan>? Accompanied;
    private Dictionary<string, BackgroundSpan> active = [];
    private DateTime start;
    private long idleLimit = 180_000;
    private int gapLimit = 3000;
    private bool exempt = true;

    public void Configure(DisplayOptions settings)
    {
        idleLimit = settings.IdleMinutes * 60_000L;
        gapLimit = settings.Interval * 1000 + 2000;
        exempt = settings.ExemptAudio;
    }

    private long tick;
    private Sample previous;
    private string? last;

    public void Observe(DateTime now, long monotonicMs, Sample sample)
    {
        long elapsed = monotonicMs - tick;
        if (start != default && elapsed > 0 && elapsed <= gapLimit &&
            Math.Abs((now - start).TotalMilliseconds - elapsed) < 2000)
        {
            // 最后一次输入可能落在采样区间中，按输入时刻切开。
            if (sample.IdleMs >= 0 && sample.IdleMs < elapsed && previous.IdleMs + elapsed >= idleLimit)
            {
                long before = elapsed - sample.IdleMs;
                Settle(start, before, previous.IdleMs);
                Settle(start.AddMilliseconds(before), sample.IdleMs, 0);
            }
            else Settle(start, elapsed, previous.IdleMs);
        }
        else Reset();
        SelectDay(now);
        start = now;
        tick = monotonicMs;
        previous = sample;
    }

    public void Reset()
    {
        start = default;
        last = null;
        active.Clear();
    }

    private void SelectDay(DateTime time)
    {
        var date = DateOnly.FromDateTime(time);
        if (Today.Date == date) return;
        active.Clear();
        Today = load?.Invoke(date) ?? new(date);
    }

    private void Settle(DateTime at, long ms, long idle)
    {
        while (ms > 0)
        {
            SelectDay(at);
            long part = Math.Min(ms, (long)Math.Ceiling((at.Date.AddDays(1) - at).TotalMilliseconds));
            bool playing = exempt && previous.App is string current && previous.Audio?.Contains(current) == true;
            long focus = playing ? part : Math.Clamp(idleLimit - idle, 0, part);
            // 阈值两侧分别结算，专注结束后挂机应用可以接续。
            if (focus > 0) part = focus;
            // 排除时不增加主账本分母，仍把其他应用的伴随记录交给副账本。
            long elapsed = previous.Excluded ? 0 : part;
            Today.Awake += elapsed;
            FocusSpan? span = null;
            if (!previous.Excluded && previous.App is string app && focus > 0)
            {
                span = new(app, new DateTimeOffset(at).ToUnixTimeMilliseconds(), focus, last != app);
                Today.Append(span);
            }
            if (elapsed != 0) Recorded?.Invoke(Today.Date, elapsed, span);
            Accompany(at, part, span?.App);
            last = focus == part ? previous.App : null;
            at = at.AddMilliseconds(part);
            idle += part;
            ms -= part;
        }
    }

    private void Accompany(DateTime at, long part, string? focus)
    {
        if (previous.Audio is not { Length: > 0 } && previous.Standby is not { Length: > 0 })
        {
            active.Clear();
            return;
        }
        var next = new Dictionary<string, BackgroundSpan>();
        void Count(string app, bool audio)
        {
            if (app == focus || audio && app == previous.App || next.ContainsKey(app)) return;
            long since = active.TryGetValue(app, out var lastSpan) && lastSpan.Audio == audio
                ? lastSpan.Start : new DateTimeOffset(at).ToUnixTimeMilliseconds();
            var delta = new BackgroundSpan(app, since, part, audio);
            next.Add(app, delta);
            Today.AddBackground(delta);
            Accompanied?.Invoke(Today.Date, delta);
        }
        foreach (string app in previous.Audio ?? []) Count(app, true);
        foreach (string app in previous.Standby ?? []) Count(app, false);
        active = next;
    }
}
