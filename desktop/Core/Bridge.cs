using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace ActivityTracker;

public enum ActionId : byte { Read, Pause, Resume, Show, Exit, SetAllowlist }

public record Snapshot(int Agent, int Window, bool Paused, bool SaveFailed, long Awake,
    long Focus, FocusSpan[] Spans)
{
    public BackgroundSpan[] Background { get; init; } = [];
    public string[] Allowed { get; init; } = [];
    public string AudioStatus { get; init; } = "初始化中";
    public string? SettingsError { get; init; }
}

public static class Bridge
{
    public static readonly Guid CheckId = Guid.TryParseExact(
        Environment.GetEnvironmentVariable("ACTIVITYTRACKER_CHECK"), "N", out var id) ? id : Guid.Empty;
    public static readonly string Name = $"ActivityTracker.Preview.{WindowsIdentity.GetCurrent().User}.{CheckId:N}";
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    public static async Task<Snapshot> Send(ActionId action, int timeout = 4000, string[]? allowed = null)
    {
        var payload = action == ActionId.SetAllowlist
            ? JsonSerializer.SerializeToUtf8Bytes(Standby.Normalize(allowed ?? throw new ArgumentNullException(nameof(allowed))))
            : null;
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

    // 在托盘消息线程上继续执行，采样、读快照和暂停不会并发写入。
    public static async Task Serve(Func<ActionId, string[]?, Snapshot> handle, CancellationToken stop)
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
                if (action == ActionId.SetAllowlist)
                {
                    byte[] size = new byte[4];
                    await pipe.ReadExactlyAsync(size, limit.Token);
                    int length = BitConverter.ToInt32(size);
                    if (length is < 2 or > 65536) continue;
                    byte[] json = new byte[length];
                    await pipe.ReadExactlyAsync(json, limit.Token);
                    try
                    {
                        var names = JsonSerializer.Deserialize<string[]>(json);
                        if (names == null) continue;
                        allowed = Standby.Normalize(names);
                    }
                    catch (Exception ex) when (ex is JsonException or ArgumentException) { continue; }
                }
                var reply = handle(action, allowed);
                await JsonSerializer.SerializeAsync(pipe, reply, cancellationToken: limit.Token);
            }
            catch (IOException) { /* 窗口在读取前关闭 */ }
            catch (OperationCanceledException) { /* 客户端超时或退出 */ }
        }
    }
}
