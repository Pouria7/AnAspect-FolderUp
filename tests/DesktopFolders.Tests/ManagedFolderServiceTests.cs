using DesktopFolders.Core.Icons;
using DesktopFolders.Core.Models;
using DesktopFolders.Core.Services;
using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Core.Storage;
using DesktopFolders.Win32.Services;

namespace DesktopFolders.Tests;

public sealed class ManagedFolderServiceTests : IDisposable
{
    private readonly string _tempDir;

    public ManagedFolderServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FolderUpOrchestration_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task ConvertRefreshAndRestoreAll_EndToEndFlow()
    {
        string configPath = Path.Combine(_tempDir, "config.json");
        string iconsDir = Path.Combine(_tempDir, "icons");
        string shortcutsDir = Path.Combine(_tempDir, "desktop");
        string folderPath = Path.Combine(_tempDir, "WorkFiles");

        Directory.CreateDirectory(shortcutsDir);
        Directory.CreateDirectory(folderPath);
        File.WriteAllText(Path.Combine(folderPath, "alpha.txt"), "hello");
        File.WriteAllText(Path.Combine(folderPath, "beta.log"), "world");

        using var configStore = new ConfigStore(configPath);
        var visibility = new FolderVisibilityService();
        var shortcuts = new ShellShortcutService();
        var extractor = new ShellIconExtractor();
        var notifications = new NoOpShellNotificationService();
        var iconService = new DynamicIconService(extractor, shortcuts, notifications, iconsDirectory: iconsDir);
        var service = new ManagedFolderService(configStore, visibility, shortcuts, iconService, notifications);

        string fakeExe = Environment.ProcessPath ?? @"C:\Windows\explorer.exe";

        // 1. Convert folder into dynamic shortcut folder
        ManagedFolder managed = await service.ConvertFolderAsync(folderPath, shortcutsDir, fakeExe);

        Assert.True(visibility.IsFolderHidden(folderPath));
        Assert.True(File.Exists(managed.ShortcutPath));
        Assert.NotNull(managed.CurrentIconPath);
        Assert.True(File.Exists(managed.CurrentIconPath));
        Assert.Equal(1, notifications.Count);

        string firstIconPath = managed.CurrentIconPath!;

        // 2. Refresh without content change -> cache hit (no new icon generated)
        bool refreshedUnchanged = await service.RefreshFolderIconAsync(managed.Id);
        Assert.False(refreshedUnchanged);
        Assert.True(File.Exists(firstIconPath));

        // 3. Add two more files -> refresh regenerates hashed icon and deletes old icon
        File.WriteAllText(Path.Combine(folderPath, "gamma.md"), "docs");
        File.WriteAllText(Path.Combine(folderPath, "delta.csv"), "a,b");

        bool refreshedChanged = await service.RefreshFolderIconAsync(managed.Id);
        Assert.True(refreshedChanged);

        AppConfig afterRefresh = await configStore.LoadAsync();
        string secondIconPath = Assert.Single(afterRefresh.Folders).CurrentIconPath!;
        Assert.NotEqual(firstIconPath, secondIconPath);
        Assert.True(File.Exists(secondIconPath));
        Assert.False(File.Exists(firstIconPath));
        Assert.Equal(2, notifications.Count);

        // 4. Restore all -> unhides folder, removes shortcut & icon, clears config
        int restoredCount = await service.RestoreAllFoldersAsync();
        Assert.Equal(1, restoredCount);
        Assert.False(visibility.IsFolderHidden(folderPath));
        Assert.False(File.Exists(managed.ShortcutPath));
        Assert.False(File.Exists(secondIconPath));

        AppConfig afterRestore = await configStore.LoadAsync();
        Assert.Empty(afterRestore.Folders);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try
            {
                foreach (string dir in Directory.EnumerateDirectories(_tempDir, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(dir, FileAttributes.Directory);
                }

                Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }

    private sealed class NoOpShellNotificationService : IShellNotificationService
    {
        public int Count { get; private set; }
        public void NotifyItemUpdated(string path) => Count++;
        public void SoftRefreshDesktopIconCache() { }
    }
}
