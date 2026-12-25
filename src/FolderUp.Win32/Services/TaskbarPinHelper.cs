using System.Runtime.InteropServices;
using FolderUp.Win32.Native;

namespace FolderUp.Win32.Services;

/// <summary>
/// Configures Windows Taskbar identity (<c>AppUserModelID</c>) and relaunch metadata on a process or window
/// so that right-clicking the window's Taskbar icon and choosing "Pin to taskbar" pins a dedicated FolderUp group.
/// </summary>
public static class TaskbarPinHelper
{
    public static bool SetProcessAppUserModelId(string appUserModelId)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId))
        {
            return false;
        }

        try
        {
            return Shell32.SetCurrentProcessExplicitAppUserModelID(appUserModelId) >= 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool ApplyWindowRelaunchProperties(
        IntPtr hwnd,
        string appUserModelId,
        string relaunchCommand,
        string displayName,
        string? iconPath)
    {
        if (hwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(appUserModelId))
        {
            return false;
        }

        IPropertyStore? store = null;
        try
        {
            int hr = Shell32.SHGetPropertyStoreForWindow(hwnd, ShellComGuids.PropertyStore, out store);
            if (hr < 0 || store is null)
            {
                return false;
            }

            SetStringProperty(store, PropertyKeys.AppUserModelId, appUserModelId);

            if (!string.IsNullOrWhiteSpace(relaunchCommand))
            {
                SetStringProperty(store, PropertyKeys.AppUserModelRelaunchCommand, relaunchCommand);
            }

            if (!string.IsNullOrWhiteSpace(displayName))
            {
                SetStringProperty(store, PropertyKeys.AppUserModelRelaunchDisplayNameResource, displayName);
            }

            if (!string.IsNullOrWhiteSpace(iconPath))
            {
                SetStringProperty(store, PropertyKeys.AppUserModelRelaunchIconResource, $"{iconPath},0");
            }

            return store.Commit() >= 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (store is not null && Marshal.IsComObject(store))
            {
                Marshal.FinalReleaseComObject(store);
            }
        }
    }

    private static void SetStringProperty(IPropertyStore store, PROPERTYKEY key, string value)
    {
        using var prop = PROPVARIANT.FromString(value);
        store.SetValue(key, prop);
    }
}
