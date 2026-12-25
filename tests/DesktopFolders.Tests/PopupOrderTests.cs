using DesktopFolders.Core.Icons;
using DesktopFolders.Core.Models;
using DesktopFolders.Core.Popup;
using DesktopFolders.Core.Services;
using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Core.Storage;
using DesktopFolders.Win32.Services;

namespace DesktopFolders.Tests;

public sealed class PopupOrderTests : IDisposable
{
    private readonly string _tempDir;

    public PopupOrderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FolderUpOrder_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void LoadSnapshot_RespectsCustomItemOrder_AndAppendsNewItems()
    {
        File.WriteAllText(Path.Combine(_tempDir, "alpha.txt"), "a");
        File.WriteAllText(Path.Combine(_tempDir, "beta.txt"), "b");
        File.WriteAllText(Path.Combine(_tempDir, "gamma.txt"), "c");
        File.WriteAllText(Path.Combine(_tempDir, "delta.txt"), "d");

        var service = new FolderContentService();
        FolderContentSnapshot snapshot = service.LoadSnapshot(
            "id-1",
            "Ordered",
            _tempDir,
            maxVisibleItems: 12,
            customItemOrder: ["gamma.txt", "alpha.txt"]);

        Assert.Equal(
            ["gamma.txt", "alpha.txt", "beta.txt", "delta.txt"],
            snapshot.VisibleItems.Select(i => i.DisplayName));
    }

    [Fact]
    public async Task ReorderItemAsync_PersistsCustomOrderInConfig()
    {
        string configPath = Path.Combine(_tempDir, "config.json");
        string iconsDir = Path.Combine(_tempDir, "icons");
        string desktopDir = Path.Combine(_tempDir, "desktop");
        string folderPath = Path.Combine(_tempDir, "ReorderMe");

        Directory.CreateDirectory(desktopDir);
        Directory.CreateDirectory(folderPath);
        File.WriteAllText(Path.Combine(folderPath, "a.txt"), "a");
        File.WriteAllText(Path.Combine(folderPath, "b.txt"), "b");
        File.WriteAllText(Path.Combine(folderPath, "c.txt"), "c");

        using var configStore = new ConfigStore(configPath);
        var visibility = new FolderVisibilityService();
        var shortcuts = new ShellShortcutService();
        var extractor = new ShellIconExtractor();
        var notifications = new NoOpNotificationService();
        var iconService = new DynamicIconService(extractor, shortcuts, notifications, iconsDirectory: iconsDir);
        var manager = new ManagedFolderService(configStore, visibility, shortcuts, iconService, notifications);

        string fakeExe = Environment.ProcessPath ?? @"C:\Windows\explorer.exe";
        ManagedFolder created = await manager.ConvertFolderAsync(folderPath, desktopDir, fakeExe);

        bool reordered = await manager.ReorderItemAsync(
            created.Id,
            draggedFileName: "c.txt",
            targetFileName: "a.txt",
            currentOrderedNames: ["a.txt", "b.txt", "c.txt"]);

        Assert.True(reordered);

        AppConfig reloaded = await configStore.LoadAsync();
        ManagedFolder updated = Assert.Single(reloaded.Folders);
        Assert.Equal(["c.txt", "a.txt", "b.txt"], updated.CustomItemOrder);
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
