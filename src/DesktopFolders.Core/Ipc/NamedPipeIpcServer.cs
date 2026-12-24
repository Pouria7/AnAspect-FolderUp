using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace DesktopFolders.Core.Ipc;

/// <summary>
/// Asynchronous Named Pipe server hosted by the resident System Tray process.
/// </summary>
public sealed class NamedPipeIpcServer : IAsyncDisposable, IDisposable
{
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private Task? _listenTask;
    private int _disposed;

    public NamedPipeIpcServer(string? pipeName = null)
    {
        _pipeName = string.IsNullOrWhiteSpace(pipeName) ? IpcConstants.PipeName : pipeName;
    }

    public string PipeName => _pipeName;

    public event EventHandler<IpcMessage>? MessageReceived;

    public void Start()
    {
        if (_listenTask is not null)
        {
            return;
        }

        _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    private async Task ListenLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

                using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                string? line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var message = JsonSerializer.Deserialize<IpcMessage>(line);
                if (message is not null)
                {
                    MessageReceived?.Invoke(this, message);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (IOException)
            {
                // Transient client disconnect; continue listening for the next invocation.
            }
            catch (JsonException)
            {
                // Ignore malformed payloads so the tray host stays resilient.
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _cts.Cancel();
        try
        {
            _listenTask?.Wait(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // Ignore shutdown cancellation/timeout exceptions.
        }

        _cts.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _cts.CancelAsync().ConfigureAwait(false);

        if (_listenTask is not null)
        {
            try
            {
                await _listenTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch
            {
                // Ignore shutdown cancellation/timeout exceptions.
            }
        }

        _cts.Dispose();
    }
}
