namespace FolderUp.Core.Ipc;

/// <summary>
/// Parsed command-line launch arguments for AnAspect FolderUp.
/// </summary>
public sealed record CliParseResult(
    IpcCommandType? Command,
    string? FolderId,
    IReadOnlyList<string> DroppedPaths,
    bool StartMinimized,
    string? PinHelperGroupId = null);

/// <summary>
/// Parses command-line arguments invoked directly or via managed desktop <c>.lnk</c> shortcuts.
/// </summary>
public static class CliArgumentsParser
{
    public static CliParseResult Parse(string[] args)
    {
        if (args is null || args.Length == 0)
        {
            return new CliParseResult(null, null, [], false);
        }

        bool startMinimized = false;
        IpcCommandType? command = null;
        string? folderId = null;
        string? pinHelperGroupId = null;
        List<string> droppedPaths = [];

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];

            if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(arg, "--tray", StringComparison.OrdinalIgnoreCase))
            {
                startMinimized = true;
            }
            else if (string.Equals(arg, "--pin-helper", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length)
                {
                    pinHelperGroupId = args[++i];
                }
            }
            else if (string.Equals(arg, "--settings", StringComparison.OrdinalIgnoreCase))
            {
                command = IpcCommandType.ShowSettings;
            }
            else if (string.Equals(arg, "--restore-all", StringComparison.OrdinalIgnoreCase))
            {
                command = IpcCommandType.RestoreAll;
            }
            else if (string.Equals(arg, "--open", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length)
                {
                    folderId = args[++i];
                    // Windows appends dropped file paths as trailing arguments after the shortcut target args.
                    while (i + 1 < args.Length)
                    {
                        droppedPaths.Add(args[++i]);
                    }

                    command = droppedPaths.Count > 0
                        ? IpcCommandType.MoveFiles
                        : IpcCommandType.OpenPopup;
                }
                else
                {
                    command = IpcCommandType.OpenPopup;
                }
            }
        }

        return new CliParseResult(command, folderId, droppedPaths, startMinimized, pinHelperGroupId);
    }
}
