namespace DesktopFolders.Core.Ipc;

/// <summary>
/// JSON-serializable payload transmitted over the Named Pipe IPC channel.
/// </summary>
public sealed record IpcMessage(
    IpcCommandType Command,
    string? FolderId = null,
    int CursorX = 0,
    int CursorY = 0,
    IReadOnlyList<string>? DroppedPaths = null);
