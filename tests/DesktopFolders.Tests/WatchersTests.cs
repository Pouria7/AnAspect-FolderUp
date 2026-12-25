using DesktopFolders.Core.Icons;
using DesktopFolders.Core.Models;
using DesktopFolders.Core.Services;
using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Core.Storage;
using DesktopFolders.Core.Watchers;
using DesktopFolders.Win32.Services;

namespace DesktopFolders.Tests;

public sealed class WatchersTests : IDisposable
{
    private readonly string _tempDir;

    public WatchersTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FolderUpWatchers_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task FolderWatcherManager_DebouncesRapidFileChanges()
    {
        string watchedFolder = Path.Combine(_tempDir, "Watched");
        Directory.CreateDirectory(watchedFolder);

        using var manager = new FolderWatcherManager(TimeSpan.FromMilliseconds(150));
        int notificationCount = 0;
        var notifiedTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        manager.FolderContentChanged += (_, folderId) =>
        {
            Interlocked.Increment(ref notificationCount);
            notifiedTcs.TrySetResult(folderId);
        };

        manager.SyncWatchers([
            new ManagedFolder
            {
                Id = "watch-1",
                DisplayName = "Watched",
                OriginalFolderPath = watchedFolder,
                ShortcutPath = Path.Combine(_tempDir, "Watched.lnk"),
                Status = ManagedFolderStatus.Active
            }
        ]);

        // Burst of 5 file creations should coalesce into one debounced callback.
        for (int i = 0; i < 5; i++)
        {
            File.WriteAllText(Path.Combine(watchedFolder, $"file{i}.txt"), "data");
            await Task.Delay(20);
        }

        string receivedId = await notifiedTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Task.Delay(250);

        Assert.Equal("watch-1", receivedId);
        Assert.Equal(1, Volatile.Read(ref notificationCount));
    }

    [Fact]
    public async Task ShortcutWatcherAndRecovery_FlagsOrphanAndRecreatesShortcutWithoutDataLoss()
    {
        string configPath = Path.Combine(_tempDir, "config.json");
        string iconsDir = Path.Combine(_tempDir, "icons");
        string desktopDir = Path.Combine(_tempDir, "desktop");
        string folderPath = Path.Combine(_tempDir, "Docs");

        Directory.CreateDirectory(desktopDir);
        Directory.CreateDirectory(folderPath);
        File.WriteAllText(Path.Combine(folderPath, "important.txt"), "keep me");

        using var configStore = new ConfigStore(configPath);
        var visibility = new FolderVisibilityService();
        var shortcuts = new ShellShortcutService();
        var extractor = new ShellIconExtractor();
        var notifications = new NoOpNotificationService();
        var iconService = new DynamicIconService(extractor, shortcuts, notifications, iconsDirectory: iconsDir);
        var manager = new ManagedFolderService(configStore, visibility, shortcuts, iconService, notifications);

        string fakeExe = Environment.ProcessPath ?? @"C:\Windows\explorer.exe";
        ManagedFolder created = await manager.ConvertFolderAsync(folderPath, desktopDir, fakeExe);

        using var shortcutWatcher = new ShortcutWatcherService();
        var removedTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        shortcutWatcher.ManagedShortcutRemoved += (_, id) => removedTcs.TrySetResult(id);
        shortcutWatcher.SyncWatchers([created]);

        // Simulate user deleting the desktop shortcut.
        File.Delete(created.ShortcutPath);

        string orphanedId = await removedTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(created.Id, orphanedId);

        bool marked = await manager.MarkFolderOrphanedAsync(orphanedId);
        Assert.True(marked);
        Assert.True(Directory.Exists(folderPath));
        Assert.True(visibility.IsFolderHidden(folderPath));
        Assert.True(File.Exists(Path.Combine(folderPath, "important.txt")));

        // Recreate shortcut should restore Active status and .lnk file.
        bool recreated = await manager.RecreateShortcutAsync(created.Id, fakeExe);
        Assert.True(recreated);
        Assert.True(File.Exists(created.ShortcutPath));

        AppConfig reloaded = await configStore.LoadAsync();
        Assert.Equal(ManagedFolderStatus.Active, Assert.Single(reloaded.Folders).Status);
    }

    [Fact]
    public async Task ReconcileOrphanedFoldersAsync_DetectsMissingShortcutOnStartup()
    {
        string configPath = Path.Combine(_tempDir, "config.json");
        string folderPath = Path.Combine(_tempDir, "HiddenData");
        Directory.CreateDirectory(folderPath);

        using var configStore = new ConfigStore(configPath);
        await configStore.SaveAsync(new AppConfig
        {
            Folders =
            [
                new ManagedFolder
                {
                    Id = "offline-1",
                    DisplayName = "HiddenData",
                    OriginalFolderPath = folderPath,
                    ShortcutPath = Path.Combine(_tempDir, "missing.lnk"),
                    Status = ManagedFolderStatus.Active
                }
            ]
        });

        var visibility = new FolderVisibilityService();
        var shortcuts = new ShellShortcutService();
        var extractor = new ShellIconExtractor();
        var notifications = new NoOpNotificationService();
        var iconService = new DynamicIconService(extractor, shortcuts, notifications, iconsDirectory: Path.Combine(_tempDir, "icons"));
        var manager = new ManagedFolderService(configStore, visibility, shortcuts, iconService, notifications);

        IReadOnlyList<ManagedFolder> orphaned = await manager.ReconcileOrphanedFoldersAsync();

        Assert.Single(orphaned);
        Assert.Equal("offline-1", orphaned[0].Id);
        AppConfig after = await configStore.LoadAsync();
        Assert.Equal(ManagedFolderStatus.Orphaned, Assert.Single(after.Folders).Status);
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
