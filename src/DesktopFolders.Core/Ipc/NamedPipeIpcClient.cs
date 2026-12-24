using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace DesktopFolders.Core.Ipc;

/// <summary>
/// Lightweight Named Pipe client used by secondary CLI invocations to signal the tray host.
/// </summary>
public static class NamedPipeIpcClient
{
    public static async Task<bool> SendAsync(
        IpcMessage message,
        string? pipeName = null,
        int timeoutMs = 1500,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        string targetPipe = string.IsNullOrWhiteSpace(pipeName) ? IpcConstants.PipeName : pipeName;

        try
        {
            await using var client = new NamedPipeClientStream(
                ".",
                targetPipe,
                PipeDirection.Out,
                PipeOptions.Asynchronous);

            await client.ConnectAsync(timeoutMs, cancellationToken).ConfigureAwait(false);

            string json = JsonSerializer.Serialize(message);
            await using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true);
            await writer.WriteLineAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
