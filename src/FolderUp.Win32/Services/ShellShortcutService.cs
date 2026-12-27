using System.Runtime.InteropServices;
using System.Text;
using FolderUp.Core.Services.Platform;
using FolderUp.Win32.Native;

namespace FolderUp.Win32.Services;

/// <summary>
/// Creates and updates Windows <c>.lnk</c> shortcuts using <see cref="IShellLinkW"/> and <see cref="IPersistFile"/>.
/// </summary>
public sealed class ShellShortcutService : IShellShortcutService
{
    private const uint STGM_READ = 0x00000000;
    private const uint STGM_READWRITE = 0x00000002;

    public void CreateOrUpdateShortcut(ShortcutDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.ShortcutPath);
        if (string.IsNullOrWhiteSpace(descriptor.ShellParsingName))
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.TargetPath);
        }

        string? directory = Path.GetDirectoryName(descriptor.ShortcutPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        object? comObject = null;
        try
        {
            comObject = new ShellLink();
            var link = (IShellLinkW)comObject;
            bool usedPidl = false;

            if (!string.IsNullOrWhiteSpace(descriptor.ShellParsingName))
            {
                int hr = Shell32.SHParseDisplayName(descriptor.ShellParsingName, IntPtr.Zero, out IntPtr pidl, 0, out _);
                if (hr >= 0 && pidl != IntPtr.Zero)
                {
                    try
                    {
                        link.SetIDList(pidl);
                        usedPidl = true;
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(pidl);
                    }
                }
            }

            if (!usedPidl)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.TargetPath);
                link.SetPath(descriptor.TargetPath);
                link.SetArguments(descriptor.Arguments ?? string.Empty);

                if (!string.IsNullOrWhiteSpace(descriptor.WorkingDirectory))
                {
                    link.SetWorkingDirectory(descriptor.WorkingDirectory);
                }
            }

            if (!string.IsNullOrWhiteSpace(descriptor.Description))
            {
                link.SetDescription(descriptor.Description);
            }

            if (!string.IsNullOrWhiteSpace(descriptor.IconPath))
            {
                link.SetIconLocation(descriptor.IconPath, descriptor.IconIndex);
            }

            if (!string.IsNullOrWhiteSpace(descriptor.AppUserModelId) && comObject is IPropertyStore propertyStore)
            {
                using var value = PROPVARIANT.FromString(descriptor.AppUserModelId);
                propertyStore.SetValue(PropertyKeys.AppUserModelId, value);
                propertyStore.Commit();
            }

            var persistFile = (IPersistFile)comObject;
            persistFile.Save(descriptor.ShortcutPath, fRemember: true);
        }
        finally
        {
            ReleaseComObject(comObject);
        }
    }

    public void UpdateShortcutIcon(string shortcutPath, string iconPath, int iconIndex = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shortcutPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(iconPath);

        if (!File.Exists(shortcutPath))
        {
            throw new FileNotFoundException("Shortcut file not found.", shortcutPath);
        }

        object? comObject = null;
        try
        {
            comObject = new ShellLink();
            var persistFile = (IPersistFile)comObject;
            persistFile.Load(shortcutPath, STGM_READWRITE);

            var link = (IShellLinkW)comObject;
            link.SetIconLocation(iconPath, iconIndex);

            persistFile.Save(shortcutPath, fRemember: true);
        }
        finally
        {
            ReleaseComObject(comObject);
        }
    }

    public string? GetShortcutIconPath(string shortcutPath)
    {
        if (string.IsNullOrWhiteSpace(shortcutPath) || !File.Exists(shortcutPath))
        {
            return null;
        }

        object? comObject = null;
        try
        {
            comObject = new ShellLink();
            var persistFile = (IPersistFile)comObject;
            persistFile.Load(shortcutPath, STGM_READ);

            var link = (IShellLinkW)comObject;
            var buffer = new StringBuilder(1024);
            link.GetIconLocation(buffer, buffer.Capacity, out _);

            string iconPath = buffer.ToString().Trim();
            return string.IsNullOrWhiteSpace(iconPath) ? null : iconPath;
        }
        catch
        {
            return null;
        }
        finally
        {
            ReleaseComObject(comObject);
        }
    }

    private static void ReleaseComObject(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            Marshal.FinalReleaseComObject(comObject);
        }
    }
}
