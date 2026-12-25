using Avalonia;
using FolderUp.Core.Ipc;
using FolderUp.Win32.Services;

namespace FolderUp.App;

internal static class Program
{
    internal static CliParseResult InitialLaunchArgs { get; private set; } =
        new(null, null, [], false);

    [STAThread]
    public static int Main(string[] args)
    {
        var parsed = CliArgumentsParser.Parse(args);

        // Pin Helper mode runs as a dedicated short-lived process with its own AppUserModelID
        // so Windows Taskbar lets the user pin the specific FolderUp Taskbar group directly.
        if (!string.IsNullOrWhiteSpace(parsed.PinHelperGroupId))
        {
            TaskbarPinHelper.SetProcessAppUserModelId($"AnAspect.FolderUp.Taskbar.{parsed.PinHelperGroupId}");
            InitialLaunchArgs = parsed;
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        // Assign an explicit AppUserModelID to the main FolderUp host process so Windows Taskbar
        // never borrows a desktop folder shortcut's custom icon (e.g. Games.lnk) for the main app.
        TaskbarPinHelper.SetProcessAppUserModelId("AnAspect.FolderUp.Main");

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
