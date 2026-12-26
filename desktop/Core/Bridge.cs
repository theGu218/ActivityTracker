using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace ActivityTracker;

public enum ActionId : byte { Read, Pause, Resume, Show, Exit, SetAllowlist, Report, SetDisplay, Catalog, Flush, Inspect }

public record DeletionImpact(DateOnly Cutoff, DateOnly? First, DateOnly? Last, int Count);
public record Period(DateOnly First, DateOnly Last);
public record DailyFocus(DateOnly Day, long Focus);
public record AppTotal(string Key, long Focus, long Audio, long Standby)
{
    [System.Text.Json.Serialization.JsonInclude]
    internal bool ShortOnly { get; init; }
}

internal static class UsageThreshold
{
    internal const long Continuous = 30_000, Daily = 180_000;

    internal static bool Qualifies(long total, long longest) => total >= Daily || longest >= Continuous;
}

public record AppLabel(string Name, string Category);
public record DisplayOptions
{
    public int KeepDays { get; init; }
    public DeletionImpact? Confirmation { get; init; }
    public bool Shortens(int previous) => KeepDays > 0 && (previous == 0 || KeepDays < previous);
    public int Layout { get; init; }
    public static int[] IdleChoices => [1, 3, 5, 10, 15, 30];
    public int IdleMinutes { get; init; } = 3;
    public int Interval { get; init; } = 1;
    public bool ExemptAudio { get; init; } = true;
    public Dictionary<string, string> Aliases { get; init; } = [];
    public string[] Excluded { get; init; } = [];
    [System.Text.Json.Serialization.JsonInclude]
    internal bool AppliedSystemDefaults { get; init; } // 识别上一版自动写入排除名单的默认项
    [System.Text.Json.Serialization.JsonInclude]
    internal string[]? HiddenApps { get; init; }
    // 仅在设置提交时随同发送，仍使用原 standby 项保存。
    public string[]? StandbyKeys { get; init; }
    public int CloseMode { get; init; }
    [System.Text.Json.Serialization.JsonInclude]
    internal int Style { get; init; } // 旧偏好缺省为暖纸
    public int Hue { get; init; }
    public int Theme { get; init; }
    public Dictionary<string, AppLabel> Labels { get; init; } = [];

    public bool Valid() => KeepDays is 0 or 30 or 90 or 365 && IdleChoices.Contains(IdleMinutes) && Interval is >= 1 and <= 5 &&
        CloseMode is >= 0 and <= 2 && Style is 0 or 1 && Hue is >= 0 and <= 6 && Layout is >= 0 and <= 2 && Theme is >= 0 and <= 2 &&
        Aliases is { Count: <= 256 } && Aliases.All(x => AppRules.IsKey(x.Key) &&
            AppRules.IsKey(x.Value) && !Aliases.ContainsKey(x.Value)) &&
        Excluded is { Length: <= 256 } && Excluded.All(x => AppRules.IsKey(x) && !Aliases.ContainsKey(x)) &&
        (HiddenApps == null || HiddenApps.Length <= 256 && HiddenApps.All(x =>
            AppRules.IsKey(x) && !Excluded.Contains(x) && !Aliases.ContainsKey(x))) &&
        (StandbyKeys == null || StandbyKeys.Length <= 64 && StandbyKeys.All(x =>
            AppRules.IsKey(x) && !Excluded.Contains(x) && HiddenApps?.Contains(x) != true && !Aliases.ContainsKey(x))) &&
        Labels is { Count: <= 256 } && Labels.All(x => x.Key.Length is > 0 and <= 260 &&
            x.Value is { Name.Length: <= 60, Category.Length: <= 24 });
}

public record Snapshot(int Agent, int Window, bool Paused, bool SaveFailed, long Awake,
    long Focus, FocusSpan[] Spans)
{
    public BackgroundSpan[] Background { get; init; } = [];
    public DeletionImpact? Impact { get; init; }
    public string DatabasePath { get; init; } = "";
    public string[] KnownApps { get; init; } = [];
    public string[] Allowed { get; init; } = [];
    public string AudioStatus { get; init; } = "初始化中";
    public string? SettingsError { get; init; }
    public DisplayOptions Display { get; init; } = new();
    public Period? Range { get; init; }
    public DailyFocus[] Trend { get; init; } = [];
    public AppTotal[] Totals { get; init; } = [];
}

public static class Bridge
{
    // 本机看板内部轻量读命令，和原来的 Read 分开，避免每秒传输全天时段。
    internal const ActionId ReadCounters = (ActionId)0x80;

    public static readonly Guid CheckId = Guid.TryParseExact(
        Environment.GetEnvironmentVariable("ACTIVITYTRACKER_CHECK"), "N", out var id) ? id : Guid.Empty;
    public static readonly string Name = $"ActivityTracker.Preview.{WindowsIdentity.GetCurrent().User}.{CheckId:N}";
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    public static async Task<Snapshot> Send(ActionId action, int timeout = 4000, string[]? allowed = null,
        Period? range = null, DisplayOptions? display = null)
    {
        var payload = action switch
        {
            ActionId.SetAllowlist => JsonSerializer.SerializeToUtf8Bytes(Standby.Normalize(allowed ?? throw new ArgumentNullException(nameof(allowed)))),
            ActionId.Report => JsonSerializer.SerializeToUtf8Bytes(range),
            ActionId.SetDisplay or ActionId.Inspect => JsonSerializer.SerializeToUtf8Bytes(display),
            _ => null
        };
        if (payload?.Length > MaxSize(action)) throw new InvalidDataException("设置过长");
        using var limit = new CancellationTokenSource(timeout);
        using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.InOut, Options);
        await pipe.ConnectAsync(timeout, limit.Token);
        await pipe.WriteAsync(new byte[] { (byte)action }, limit.Token);
        if (payload != null)
        {
            await pipe.WriteAsync(BitConverter.GetBytes(payload.Length), limit.Token);
            await pipe.WriteAsync(payload, limit.Token);
        }
        return await JsonSerializer.DeserializeAsync<Snapshot>(pipe, cancellationToken: limit.Token)
            ?? throw new InvalidDataException();
    }

    private static int MaxSize(ActionId action) => action == ActionId.SetDisplay ? 2000000 : 65536;

    // 在托盘消息线程上继续执行，采样、读快照和暂停不会并发写入。
    public static async Task Serve(Func<ActionId, string[]?, Period?, DisplayOptions?, Snapshot> handle, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            using var pipe = new NamedPipeServerStream(Name, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, Options);
            try
            {
                await pipe.WaitForConnectionAsync(stop);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(3000);
                var command = new byte[1];
                await pipe.ReadExactlyAsync(command, limit.Token);
                var action = (ActionId)command[0];
                string[]? allowed = null;
                Period? range = null;
                DisplayOptions? display = null;
                if (action is ActionId.SetAllowlist or ActionId.Report or ActionId.SetDisplay or ActionId.Inspect)
                {
                    byte[] size = new byte[4];
                    await pipe.ReadExactlyAsync(size, limit.Token);
                    int length = BitConverter.ToInt32(size);
                    if (length < 2 || length > MaxSize(action)) continue;
                    byte[] json = new byte[length];
                    await pipe.ReadExactlyAsync(json, limit.Token);
                    try
                    {
                        if (action == ActionId.Report)
                        {
                            range = JsonSerializer.Deserialize<Period>(json);
                            if (range == null || range.First > range.Last || range.Last > DateOnly.FromDateTime(DateTime.Today)) continue;
                        }
                        else if (action is ActionId.SetDisplay or ActionId.Inspect)
                        {
                            display = JsonSerializer.Deserialize<DisplayOptions>(json);
                            if (display == null || !display.Valid()) continue;
                        }
                        else
                        {
                            var names = JsonSerializer.Deserialize<string[]>(json);
                            if (names == null) continue;
                            allowed = Standby.Normalize(names);
                        }
                    }
                    catch (Exception ex) when (ex is JsonException or ArgumentException) { continue; }
                }
                if (action is ActionId.Inspect or ActionId.SetDisplay or ActionId.Flush)
                    limit.CancelAfter(30000);
                var reply = handle(action, allowed, range, display);
                await JsonSerializer.SerializeAsync(pipe, reply, cancellationToken: limit.Token);
            }
            catch (IOException) { /* 窗口在读取前关闭 */ }
            catch (OperationCanceledException) { /* 客户端超时或退出 */ }
        }
    }
}
