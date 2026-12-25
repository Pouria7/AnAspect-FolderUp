using System.Runtime.InteropServices;
using FolderUp.Core.Services.Platform;
using FolderUp.Win32.Native;

namespace FolderUp.Win32.Services;

/// <summary>
/// Discovers installed desktop apps (Start Menu shortcuts) and Windows 10/11 Store/UWP apps &amp; games
/// (<c>shell:AppsFolder</c>) for fast selection in the Taskbar Groups plugin.
/// </summary>
public sealed class InstalledAppsService : IInstalledAppsService
{
    private static readonly string[] IgnoredNameKeywords =
    [
        "uninstall",
        "readme",
        "help",
        "documentation",
        "license",
        "release notes",
        "website",
        "manual"
    ];

    private readonly object _cacheLock = new();
    private IReadOnlyList<InstalledAppInfo>? _cachedApps;

    public Task<IReadOnlyList<InstalledAppInfo>> GetInstalledAppsAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        if (!forceRefresh)
        {
            lock (_cacheLock)
            {
                if (_cachedApps is not null)
                {
                    return Task.FromResult(_cachedApps);
                }
            }
        }

        return Task.Run<IReadOnlyList<InstalledAppInfo>>(() =>
        {
            var byName = new Dictionary<string, InstalledAppInfo>(StringComparer.OrdinalIgnoreCase);

            // 1. Start Menu .lnk shortcuts (fast, clean Win32 icons & arguments)
            ScanStartMenuFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), byName, cancellationToken);
            ScanStartMenuFolder(Environment.GetFolderPath(Environment.SpecialFolder.Programs), byName, cancellationToken);

            // 2. Windows 10/11 shell:AppsFolder (adds Store/UWP apps & games not present in Start Menu .lnk)
            ScanShellAppsFolder(byName, cancellationToken);

            var sorted = byName.Values
                .OrderBy(app => app.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            lock (_cacheLock)
            {
                _cachedApps = sorted;
            }

            return sorted;
        }, cancellationToken);
    }

    private static void ScanStartMenuFolder(
        string rootFolder,
        Dictionary<string, InstalledAppInfo> results,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
        {
            return;
        }

        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
            };

            foreach (string lnkPath in Directory.EnumerateFiles(rootFolder, "*.lnk", options))
            {
                cancellationToken.ThrowIfCancellationRequested();

                string name = Path.GetFileNameWithoutExtension(lnkPath).Trim();
                if (string.IsNullOrWhiteSpace(name) || ShouldIgnoreAppName(name))
                {
                    continue;
                }

                if (!results.ContainsKey(name))
                {
                    results[name] = new InstalledAppInfo(
                        DisplayName: name,
                        LaunchTarget: lnkPath,
                        IsAppUserModelId: false,
                        Source: "Start Menu");
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Ignore restricted Start Menu subdirectories.
        }
    }

    private static void ScanShellAppsFolder(
        Dictionary<string, InstalledAppInfo> results,
        CancellationToken cancellationToken)
    {
        IShellItem? appsFolder = null;
        IEnumShellItems? enumerator = null;
        try
        {
            int hr = Shell32.SHGetKnownFolderItem(
                ShellComGuids.FolderIdAppsFolder,
                0,
                IntPtr.Zero,
                ShellComGuids.ShellItem,
                out appsFolder);

            if (hr < 0 || appsFolder is null)
            {
                return;
            }

            hr = appsFolder.BindToHandler(
                IntPtr.Zero,
                ShellComGuids.BhidEnumItems,
                ShellComGuids.EnumShellItems,
                out object enumObj);

            if (hr < 0 || enumObj is not IEnumShellItems enumItems)
            {
                return;
            }

            enumerator = enumItems;
            var buffer = new IShellItem[1];

            while (enumerator.Next(1, buffer, out uint fetched) == 0 && fetched == 1)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IShellItem item = buffer[0];
                try
                {
                    if (item.GetDisplayName(SIGDN.NORMALDISPLAY, out string? displayName) < 0 ||
                        string.IsNullOrWhiteSpace(displayName))
                    {
                        continue;
                    }

                    displayName = displayName.Trim();
                    if (ShouldIgnoreAppName(displayName) || results.ContainsKey(displayName))
                    {
                        continue;
                    }

                    if (item.GetDisplayName(SIGDN.DESKTOPABSOLUTEPARSING, out string? parsingName) < 0 ||
                        string.IsNullOrWhiteSpace(parsingName))
                    {
                        continue;
                    }

                    parsingName = parsingName.Trim();

                    // Desktop paths look like C:\...; UWP / Store / packaged apps look like PackageFamilyName!AppId.
                    bool isFilePath = Path.IsPathRooted(parsingName) && File.Exists(parsingName);
                    results[displayName] = new InstalledAppInfo(
                        DisplayName: displayName,
                        LaunchTarget: parsingName,
                        IsAppUserModelId: !isFilePath,
                        Source: isFilePath ? "Apps" : "Windows App");
                }
                finally
                {
                    if (Marshal.IsComObject(item))
                    {
                        Marshal.FinalReleaseComObject(item);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Fall back cleanly to Start Menu entries if shell:AppsFolder is unavailable.
        }
        finally
        {
            if (enumerator is not null && Marshal.IsComObject(enumerator))
            {
                Marshal.FinalReleaseComObject(enumerator);
            }

            if (appsFolder is not null && Marshal.IsComObject(appsFolder))
            {
                Marshal.FinalReleaseComObject(appsFolder);
            }
        }
    }

    private static bool ShouldIgnoreAppName(string name)
    {
        foreach (string keyword in IgnoredNameKeywords)
        {
            if (name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
