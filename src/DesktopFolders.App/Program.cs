using Avalonia;
using DesktopFolders.Core.Ipc;
using DesktopFolders.Win32.Services;

namespace DesktopFolders.App;

internal static class Program
{
    internal static CliParseResult InitialLaunchArgs { get; private set; } =
        new(null, null, [], false);

    [STAThread]
    public static int Main(string[] args)
    {
        var parsed = CliArgumentsParser.Parse(args);

        using var mutex = new Mutex(initiallyOwned: true, IpcConstants.MutexName, out bool createdNew);
        if (!createdNew)
        {
            var (cursorX, cursorY) = CursorService.GetCursorPosition();
            var message = new IpcMessage(
                Command: parsed.Command ?? IpcCommandType.ShowSettings,
                FolderId: parsed.FolderId,
                CursorX: cursorX,
                CursorY: cursorY,
                DroppedPaths: parsed.DroppedPaths.Count > 0 ? parsed.DroppedPaths : null);

            NamedPipeIpcClient.SendAsync(message).GetAwaiter().GetResult();
            return 0;
        }

        InitialLaunchArgs = parsed;

        int exitCode = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        GC.KeepAlive(mutex);
        return exitCode;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
