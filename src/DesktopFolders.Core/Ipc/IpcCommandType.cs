namespace DesktopFolders.Core.Ipc;

/// <summary>
/// Supported commands sent from short-lived CLI invocations to the resident tray host.
/// </summary>
public enum IpcCommandType
{
    OpenPopup,
    MoveFiles,
    ShowSettings,
    RestoreAll,
    Ping
}
