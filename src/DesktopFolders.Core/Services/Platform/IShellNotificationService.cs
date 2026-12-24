namespace DesktopFolders.Core.Services.Platform;

/// <summary>
/// Notifies the Windows shell of item updates to refresh individual desktop icons without full flicker.
/// </summary>
public interface IShellNotificationService
{
    void NotifyItemUpdated(string path);
}
