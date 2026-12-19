namespace ActivityTracker;

public readonly record struct Sample(string? App, long IdleMs);
public record FocusSpan(string App, long Start, long Duration, bool NewUse);
public sealed class Day(DateOnly date)
{
    public DateOnly Date { get; } = date;
    public long Awake { get; set; }
    public long Focus { get; private set; }
    public List<FocusSpan> Spans { get; } = [];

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
    private DateTime start;
    private long tick;
    private Sample previous;
    private string? last;

    public void Observe(DateTime now, long monotonicMs, Sample sample)
    {
        long elapsed = monotonicMs - tick;
        if (start != default && elapsed is > 0 and <= 3000 &&
            Math.Abs((now - start).TotalMilliseconds - elapsed) < 2000)
        {
            // 最后一次输入可能落在采样区间中，按输入时刻切开。
            if (sample.IdleMs >= 0 && sample.IdleMs < elapsed && previous.IdleMs + elapsed >= 180_000)
            {
                long before = elapsed - sample.IdleMs;
                Settle(start, before, previous.IdleMs);
                Settle(start.AddMilliseconds(before), sample.IdleMs, 0);
            }
            else Settle(start, elapsed, previous.IdleMs);
        }
        else last = null;
        SelectDay(now);
        start = now;
        tick = monotonicMs;
        previous = sample;
    }

    public void Reset()
    {
        start = default;
        last = null;
    }

    private void SelectDay(DateTime time)
    {
        var date = DateOnly.FromDateTime(time);
        if (Today.Date != date) Today = load?.Invoke(date) ?? new(date);
    }

    private void Settle(DateTime at, long ms, long idle)
    {
        while (ms > 0)
        {
            SelectDay(at);
            long part = Math.Min(ms, (long)Math.Ceiling((at.Date.AddDays(1) - at).TotalMilliseconds));
            Today.Awake += part;
            long focus = Math.Clamp(180_000 - idle, 0, part);
            FocusSpan? span = null;
            if (previous.App is string app && focus > 0)
            {
                span = new(app, new DateTimeOffset(at).ToUnixTimeMilliseconds(), focus, last != app);
                Today.Append(span);
            }
            Recorded?.Invoke(Today.Date, part, span);
            last = focus == part ? previous.App : null;
            at = at.AddMilliseconds(part);
            idle += part;
            ms -= part;
        }
    }
}
