using System.Globalization;

namespace ActivityTracker;

public sealed partial class History
{
    // 包含今天在内的自然日。始终先刷入内存增量，避免清理后旧时段又写回来。
    public DeletionImpact Inspect(int days, DateOnly today)
    {
        if (days is not (30 or 90 or 365)) throw new ArgumentOutOfRangeException(nameof(days));
        Flush();
        return ReadImpact(today.AddDays(1 - days));
    }

    private DeletionImpact ReadImpact(DateOnly cutoff)
    {
        using var cmd = Command("SELECT MIN(day), MAX(day), COUNT(*) FROM daily WHERE day < @p0", cutoff);
        using var data = cmd.ExecuteReader();
        data.Read();
        DateOnly? Date(int i) => data.IsDBNull(i) ? null :
            DateOnly.ParseExact(data.GetString(i), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new(cutoff, Date(0), Date(1), data.GetInt32(2));
    }

    private void Prune(DateOnly cutoff)
    {
        Execute("DELETE FROM background_segments WHERE day < @p0", cutoff);
        Execute("DELETE FROM segments WHERE day < @p0", cutoff);
        Execute("DELETE FROM usage WHERE day < @p0", cutoff);
        Execute("DELETE FROM daily WHERE day < @p0", cutoff);
    }

    public void Maintain(int days, DateOnly today)
    {
        if (days == 0) return;
        var impact = Inspect(days, today);
        if (impact.Count == 0) return;
        using var transaction = db.BeginTransaction();
        Prune(impact.Cutoff);
        transaction.Commit();
    }
}
