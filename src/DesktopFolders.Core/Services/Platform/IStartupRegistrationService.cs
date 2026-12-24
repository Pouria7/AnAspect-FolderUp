namespace DesktopFolders.Core.Services.Platform;

/// <summary>
/// Manages per-user automatic launch registration with Windows (no Administrator elevation required).
/// </summary>
public interface IStartupRegistrationService
{
    bool IsEnabled();

    void Enable(string executablePath, string arguments = "--minimized");

    void Disable();
}
