using DesktopFolders.Core.Icons;
using DesktopFolders.Core.Models;
using DesktopFolders.Core.Services;
using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Core.Storage;
using DesktopFolders.Win32.Services;

namespace DesktopFolders.Tests;

public sealed class ManagedFolderRenameTests : IDisposable
{
    private readonly string _tempDir;

    public ManagedFolderRenameTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FolderUpRename_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task RenameFolderAsync_MovesShortcutUpdatesConfigAndSuppressesOrphanEvent()
    {
        string configPath = Path.Combine(_tempDir, "config.json");
        string iconsDir = Path.Combine(_tempDir, "icons");
        string desktopDir = Path.Combine(_tempDir, "desktop");
        string folderPath = Path.Combine(_tempDir, "OldName");

        Directory.CreateDirectory(desktopDir);
        Directory.CreateDirectory(folderPath);
        File.WriteAllText(Path.Combine(folderPath, "note.txt"), "hello");

        using var configStore = new ConfigStore(configPath);
        var visibility = new FolderVisibilityService();
        var shortcuts = new ShellShortcutService();
        var extractor = new ShellIconExtractor();
        var notifications = new NoOpNotificationService();
        var iconService = new DynamicIconService(extractor, shortcuts, notifications, iconsDirectory: iconsDir);
        var manager = new ManagedFolderService(configStore, visibility, shortcuts, iconService, notifications);

        string? suppressedPath = null;
        manager.ShortcutIntentionallyDeleted += (_, path) => suppressedPath = path;

        string fakeExe = Environment.ProcessPath ?? @"C:\Windows\explorer.exe";
        ManagedFolder created = await manager.ConvertFolderAsync(folderPath, desktopDir, fakeExe);
        string oldShortcutPath = created.ShortcutPath;

        bool renamed = await manager.RenameFolderAsync(created.Id, "RenamedWork");

        Assert.True(renamed);
        Assert.Equal(oldShortcutPath, suppressedPath);
        Assert.False(File.Exists(oldShortcutPath));

        string expectedNewShortcut = Path.Combine(desktopDir, "RenamedWork.lnk");
        Assert.True(File.Exists(expectedNewShortcut));

        AppConfig reloaded = await configStore.LoadAsync();
        ManagedFolder updated = Assert.Single(reloaded.Folders);
        Assert.Equal("RenamedWork", updated.DisplayName);
        Assert.Equal(expectedNewShortcut, updated.ShortcutPath);
        Assert.Equal(ManagedFolderStatus.Active, updated.Status);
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
                // Best-effort cleanup.
            }
        }
    }

    private sealed class NoOpNotificationService : IShellNotificationService
    {
        public void NotifyItemUpdated(string path) { }
        public void SoftRefreshDesktopIconCache() { }
    }
}
