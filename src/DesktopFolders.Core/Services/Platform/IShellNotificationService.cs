namespace DesktopFolders.Core.Services.Platform;

/// <summary>
/// Notifies the Windows shell of item updates to refresh individual desktop icons without full flicker.
/// </summary>
public interface IShellNotificationService
{
    void NotifyItemUpdated(string path);

    /// <summary>
    /// Performs a non-disruptive soft reset of the Windows shell icon cache
    /// (<c>ie4uinit.exe -show</c> + <c>SHChangeNotify(SHCNE_ASSOCCHANGED)</c>) without restarting Explorer.
    /// </summary>
    void SoftRefreshDesktopIconCache();
}
