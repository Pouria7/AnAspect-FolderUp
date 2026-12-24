using DesktopFolders.Core.Services.Platform;
using Microsoft.Win32;

namespace DesktopFolders.Win32.Services;

/// <summary>
/// Registers and removes AnAspect FolderUp under <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>
/// so it starts silently in the System Tray without requiring UAC elevation.
/// </summary>
public sealed class RegistryStartupService : IStartupRegistrationService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private readonly string _valueName;

    public RegistryStartupService(string valueName = "AnAspectFolderUp")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valueName);
        _valueName = valueName;
    }

    public bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(_valueName) is string value && !string.IsNullOrWhiteSpace(value);
    }

    public void Enable(string executablePath, string arguments = "--minimized")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        string trimmedArgs = arguments?.Trim() ?? string.Empty;
        string command = string.IsNullOrEmpty(trimmedArgs)
            ? $"\"{executablePath}\""
            : $"\"{executablePath}\" {trimmedArgs}";

        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        key.SetValue(_valueName, command, RegistryValueKind.String);
    }

    public void Disable()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(_valueName, throwOnMissingValue: false);
    }
}
