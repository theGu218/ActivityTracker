using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace ActivityTracker;

public enum ActionId : byte { Read, Pause, Resume, Show, Exit }

public record Snapshot(int Agent, int Window, bool Paused, bool SaveFailed, long Awake,
    long Focus, FocusSpan[] Spans);

public static class Bridge
{
    public static readonly Guid CheckId = Guid.TryParseExact(
        Environment.GetEnvironmentVariable("ACTIVITYTRACKER_CHECK"), "N", out var id) ? id : Guid.Empty;
    public static readonly string Name = $"ActivityTracker.Preview.{WindowsIdentity.GetCurrent().User}.{CheckId:N}";
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    public static async Task<Snapshot> Send(ActionId action, int timeout = 4000)
    {
        using var limit = new CancellationTokenSource(timeout);
        using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.InOut, Options);
        await pipe.ConnectAsync(timeout, limit.Token);
        await pipe.WriteAsync(new byte[] { (byte)action }, limit.Token);
        return await JsonSerializer.DeserializeAsync<Snapshot>(pipe, cancellationToken: limit.Token)
            ?? throw new InvalidDataException();
    }

    // 在托盘消息线程上继续执行，采样、读快照和暂停不会并发写入。
    public static async Task Serve(Func<ActionId, Snapshot> handle, CancellationToken stop)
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
                var reply = handle((ActionId)command[0]);
                await JsonSerializer.SerializeAsync(pipe, reply, cancellationToken: limit.Token);
            }
            catch (IOException) { /* 窗口在读取前关闭 */ }
            catch (OperationCanceledException) { /* 客户端超时或退出 */ }
        }
    }
}
