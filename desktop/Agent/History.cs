using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace ActivityTracker;

// 仅由托盘的消息线程访问。事务成功前保留增量，失败时下次重试。
public sealed partial class History : IDisposable
{
    private readonly SqliteConnection db;
    public string FilePath => db.DataSource;
    private readonly Dictionary<DateOnly, Day> pending = [];

    public History(string path)
    {
        db = new(new SqliteConnectionStringBuilder
        {
            DataSource = path, Pooling = false, DefaultTimeout = 5
        }.ToString());
        db.Open();
        using var version = Command("PRAGMA user_version");
        if ((long)version.ExecuteScalar()! > 1)
            throw new InvalidDataException("预览库版本过高");
        Execute("""
            PRAGMA journal_mode=WAL;
            PRAGMA busy_timeout=5000;
            PRAGMA synchronous=FULL;
            CREATE TABLE IF NOT EXISTS daily(day TEXT PRIMARY KEY, awake INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS usage(
                day TEXT NOT NULL, app TEXT NOT NULL, focus INTEGER NOT NULL,
                audio INTEGER NOT NULL, standby INTEGER NOT NULL, uses INTEGER NOT NULL,
                PRIMARY KEY(day,app)) WITHOUT ROWID;
            CREATE INDEX IF NOT EXISTS by_app ON usage(app,day);
            CREATE TABLE IF NOT EXISTS segments(
                id INTEGER PRIMARY KEY, day TEXT NOT NULL, app TEXT NOT NULL,
                start_ms INTEGER NOT NULL, duration INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS by_day ON segments(day,id);
            CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS background_segments(
                day TEXT NOT NULL, app TEXT NOT NULL, start_ms INTEGER NOT NULL,
                audio INTEGER NOT NULL CHECK(audio IN (0,1)), duration INTEGER NOT NULL CHECK(duration > 0),
                PRIMARY KEY(day,app,start_ms,audio)) WITHOUT ROWID;
            PRAGMA user_version=1;
            """);
    }

    private SqliteCommand Command(string sql, params object[] args)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue($"@p{i}", args[i]);
        return cmd;
    }

    private void Execute(string sql, params object[] args)
    {
        using var cmd = Command(sql, args);
        cmd.ExecuteNonQuery();
    }

    public void Add(DateOnly date, long elapsed, FocusSpan? span)
    {
        if (!pending.TryGetValue(date, out var day)) pending[date] = day = new(date);
        day.Awake += elapsed;
        if (span != null) day.Append(span);
    }

    public void AddBackground(DateOnly date, BackgroundSpan span)
    {
        if (!pending.TryGetValue(date, out var day)) pending[date] = day = new(date);
        day.AddBackground(span);
    }

    public Day Read(DateOnly date)
    {
        var day = new Day(date);
        using var total = Command("SELECT awake FROM daily WHERE day=@p0", date);
        day.Awake = (long?)total.ExecuteScalar() ?? 0;
        using var spans = Command("""
            SELECT app,start_ms,duration FROM segments WHERE day=@p0 ORDER BY id
            """, date);
        using (var reader = spans.ExecuteReader())
            while (reader.Read())
                day.Append(new(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), true));
        using var background = Command("""
            SELECT app,start_ms,duration,audio FROM background_segments WHERE day=@p0 ORDER BY start_ms,app
            """, date);
        using (var reader = background.ExecuteReader())
            while (reader.Read())
                day.AddBackground(new(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetBoolean(3)));
        if (pending.TryGetValue(date, out var buffer))
        {
            day.Awake += buffer.Awake;
            foreach (var span in buffer.Spans) day.Append(span);
            foreach (var span in buffer.Background) day.AddBackground(span);
        }
        return day;
    }

    public string[] LoadAllowlist()
    {
        using var cmd = Command("SELECT value FROM settings WHERE key='standby'");
        if (cmd.ExecuteScalar() is not string json) return [];
        try { return Standby.Normalize(JsonSerializer.Deserialize<string[]>(json) ?? []); }
        catch (Exception ex) when (ex is ArgumentException or JsonException) { return []; }
    }

    public void SaveAllowlist(string[] names) => Execute("""
        INSERT INTO settings(key,value) VALUES('standby',@p0)
        ON CONFLICT(key) DO UPDATE SET value=excluded.value
        """, JsonSerializer.Serialize(Standby.Normalize(names)));

    public void Flush()
    {
        if (pending.Count == 0) return;
        using var transaction = db.BeginTransaction();
        foreach (var (date, day) in pending)
        {
            Execute("""
                INSERT INTO daily VALUES(@p0,@p1)
                ON CONFLICT(day) DO UPDATE SET awake=awake+excluded.awake
                """, date, day.Awake);
            foreach (var span in day.Background)
            {
                Execute("""
                    INSERT INTO usage VALUES(@p0,@p1,0,@p2,@p3,0)
                    ON CONFLICT(day,app) DO UPDATE SET audio=audio+excluded.audio, standby=standby+excluded.standby
                    """, date, span.App, span.Audio ? span.Duration : 0, span.Audio ? 0 : span.Duration);
                Execute("""
                    INSERT INTO background_segments(day,app,start_ms,audio,duration) VALUES(@p0,@p1,@p2,@p3,@p4)
                    ON CONFLICT(day,app,start_ms,audio) DO UPDATE SET duration=duration+excluded.duration
                    """, date, span.App, span.Start, span.Audio, span.Duration);
            }
            foreach (var span in day.Spans)
            {
                Execute("""
                    INSERT INTO usage VALUES(@p0,@p1,@p2,0,0,@p3)
                    ON CONFLICT(day,app) DO UPDATE SET focus=focus+excluded.focus, uses=uses+excluded.uses
                    """, date, span.App, span.Duration, span.NewUse ? 1 : 0);
                if (!span.NewUse)
                {
                    using var extend = Command("""
                        UPDATE segments SET duration=duration+@p2
                        WHERE id=(SELECT MAX(id) FROM segments WHERE day=@p0) AND app=@p1
                        """, date, span.App, span.Duration);
                    if (extend.ExecuteNonQuery() == 1) continue;
                }
                Execute("""
                    INSERT INTO segments(day,app,start_ms,duration) VALUES(@p0,@p1,@p2,@p3)
                    """, date, span.App, span.Start, span.Duration);
            }
        }
        transaction.Commit();
        pending.Clear();
    }

    public void Dispose()
    {
        try { Flush(); }
        finally { db.Dispose(); }
    }
}
