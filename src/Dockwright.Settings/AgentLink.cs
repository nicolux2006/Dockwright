using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Dockwright.Core.DockWake;
using Dockwright.Core.Ipc;

namespace Dockwright.Settings;

/// <summary>Connection to the agent. The window has no settings of its own, it only shows the agent's state.</summary>
static class AgentLink
{
    const int ConnectTimeoutMs = 3000;
    static readonly SemaphoreSlim Gate = new(1);
    static NamedPipeClientStream? _pipe;

    /// <summary>Raised on a background thread.</summary>
    public static event Action<PipeState>? StateReceived;
    /// <summary>Raised on a background thread; false if there never was a connection.</summary>
    public static event Action<bool>? Closed;

    public static void Connect() => Task.Run(async () =>
    {
        var connected = false;
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName.For(Process.GetCurrentProcess().SessionId), PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(ConnectTimeoutMs);
            _pipe = pipe;
            connected = true;
            using var reader = new StreamReader(pipe);
            while (await reader.ReadLineAsync() is { } line)
                if (JsonSerializer.Deserialize(line, PipeJson.Default.PipeState) is { } state) StateReceived?.Invoke(state);
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { }
        Closed?.Invoke(connected);
    });

    public static void Send(PipeCommand command, string? id = null, string? text = null, bool? flag = null, int? minutes = null,
        DockWakeOptions? options = null, GeneralSettings? general = null, List<DockFingerprint>? devices = null)
        => _ = SendAsync(new() { Command = command, Id = id, Text = text, Flag = flag, Minutes = minutes, Options = options, General = general, Devices = devices });

    static async Task SendAsync(PipeRequest request)
    {
        var line = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, PipeJson.Default.PipeRequest) + "\n");
        // Keeps the order of requests.
        await Gate.WaitAsync();
        try { if (_pipe is { } p) await p.WriteAsync(line); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        finally { Gate.Release(); }
    }
}
