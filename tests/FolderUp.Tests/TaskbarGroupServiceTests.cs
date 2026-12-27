using FolderUp.Core.Icons;
using FolderUp.Core.Ipc;
using FolderUp.Core.Models;
using FolderUp.Core.Services.Platform;
using FolderUp.Plugins.Taskbar;
using FolderUp.Plugins.Taskbar.Models;
using FolderUp.Plugins.Taskbar.Services;
using FolderUp.Plugins.Taskbar.Storage;

namespace FolderUp.Tests;

public sealed class TaskbarGroupServiceTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(
        Path.GetTempPath(),
        $"FolderUp_TaskbarTests_{Guid.NewGuid():N}");

    public TaskbarGroupServiceTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void TaskbarPlugin_HasExpectedBuiltInMetadata()
    {
        var plugin = new TaskbarPlugin();

        Assert.Equal("anaspect.taskbar-groups", plugin.Id);
        Assert.Equal("Taskbar", plugin.NavTitle);
        Assert.True(plugin.EnabledByDefault);
        Assert.False(string.IsNullOrWhiteSpace(plugin.IconPathData));
    }

    [Fact]
    public void CliArgumentsParser_ParsesPinHelperArgument()
    {
        CliParseResult parsed = CliArgumentsParser.Parse(["--pin-helper", "tb-123456"]);

        Assert.Equal("tb-123456", parsed.PinHelperGroupId);
        Assert.Null(parsed.Command);
    }

    [Fact]
    public async Task CreateAddOrderRemoveDelete_EndToEndLifecycle_WorksWithoutModifyingUserFiles()
    {
        string configPath = Path.Combine(_tempRoot, "taskbar-groups.json");
        string groupsDir = Path.Combine(_tempRoot, "taskbar");
        string shortcutsDir = Path.Combine(_tempRoot, "taskbar-shortcuts");
        string iconsDir = Path.Combine(_tempRoot, "icons");

        var shortcuts = new FakeShortcutService();
        var notifications = new FakeNotificationService();
        var extractor = new FakeIconExtractor();
        var iconService = new DynamicIconService(extractor, shortcuts, notifications, iconsDirectory: iconsDir);
        using var store = new TaskbarGroupStore(configPath);
        var service = new TaskbarGroupService(store, shortcuts, iconService, groupsDir, shortcutsDir);
        var settings = new AppSettings();

        // 1. Create group
        TaskbarGroup group = await service.CreateGroupAsync("Games", @"C:\Apps\FolderUp.exe", settings);

        Assert.True(TaskbarGroupService.IsTaskbarGroupId(group.Id));
        Assert.True(Directory.Exists(group.FolderPath));
        Assert.True(File.Exists(group.ShortcutPath));
        Assert.False(string.IsNullOrWhiteSpace(group.CurrentIconPath));
        Assert.True(File.Exists(group.CurrentIconPath));
        Assert.Contains(shortcuts.CreatedDescriptors, d =>
            string.Equals(d.ShortcutPath, group.ShortcutPath, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.AppUserModelId, group.AppUserModelId, StringComparison.Ordinal));

        // 2. Add custom file without moving/modifying original file
        string userFile = Path.Combine(_tempRoot, "MyGame.exe");
        await File.WriteAllTextAsync(userFile, "binary");
        string customLink = await service.AddCustomPathAsync(group.Id, userFile, settings);

        Assert.True(File.Exists(userFile));
        Assert.True(File.Exists(customLink));
        Assert.EndsWith(".lnk", customLink, StringComparison.OrdinalIgnoreCase);

        // 3. Add Windows Store / UWP app via AUMID
        var uwpApp = new InstalledAppInfo("Xbox", "Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App", true, "Windows App");
        string uwpLink = await service.AddInstalledAppAsync(group.Id, uwpApp, settings);

        Assert.True(File.Exists(uwpLink));
        Assert.Contains(shortcuts.CreatedDescriptors, d =>
            string.Equals(d.ShortcutPath, uwpLink, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.ShellParsingName, "shell:AppsFolder\\Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App", StringComparison.Ordinal) &&
            d.Arguments.Contains("shell:AppsFolder\\Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App", StringComparison.Ordinal));

        // 4. Save custom order and verify GetGroupItemPaths respects it
        string uwpName = Path.GetFileName(uwpLink);
        string customName = Path.GetFileName(customLink);
        Assert.True(await service.SaveCustomOrderAsync(group.Id, [uwpName, customName], settings));

        TaskbarGroup? reloaded = await service.GetGroupAsync(group.Id);
        Assert.NotNull(reloaded);
        IReadOnlyList<string> ordered = service.GetGroupItemPaths(reloaded);
        Assert.Equal([uwpLink, customLink], ordered);

        // 5. Remove single item
        Assert.True(await service.RemoveItemAsync(group.Id, customLink, settings));
        Assert.False(File.Exists(customLink));
        Assert.True(File.Exists(userFile)); // Original file still untouched!

        // 6. Delete group
        Assert.True(await service.DeleteGroupAsync(group.Id));
        Assert.False(Directory.Exists(group.FolderPath));
        Assert.False(File.Exists(group.ShortcutPath));
        Assert.Empty(await service.GetGroupsAsync());
    }

    [Fact]
    public async Task RefreshGroupIconAsync_WithForceUniqueIconFileName_GeneratesFreshFilenameAndCleansUpPrevious()
    {
        string configPath = Path.Combine(_tempRoot, "tb-unique.json");
        string groupsDir = Path.Combine(_tempRoot, "tb-unique-groups");
        string shortcutsDir = Path.Combine(_tempRoot, "tb-unique-shortcuts");
        string iconsDir = Path.Combine(_tempRoot, "tb-unique-icons");

        var shortcuts = new FakeShortcutService();
        var notifications = new FakeNotificationService();
        var extractor = new FakeIconExtractor();
        var iconService = new DynamicIconService(extractor, shortcuts, notifications, iconsDirectory: iconsDir);
        using var store = new TaskbarGroupStore(configPath);
        var service = new TaskbarGroupService(store, shortcuts, iconService, groupsDir, shortcutsDir);
        var settings = new AppSettings();

        TaskbarGroup group = await service.CreateGroupAsync("Work", @"C:\Apps\FolderUp.exe", settings);

        Assert.True(await service.RefreshGroupIconAsync(
            group.Id,
            settings,
            isDarkTheme: true,
            pluginRenderers: null,
            forceRefresh: true,
            forceUniqueIconFileName: true));
        TaskbarGroup? afterFirst = await service.GetGroupAsync(group.Id);
        Assert.NotNull(afterFirst);
        string? firstIconPath = afterFirst.CurrentIconPath;
        Assert.NotNull(firstIconPath);
        Assert.True(File.Exists(firstIconPath));

        Assert.True(await service.RefreshGroupIconAsync(
            group.Id,
            settings,
            isDarkTheme: true,
            pluginRenderers: null,
            forceRefresh: true,
            forceUniqueIconFileName: true));
        TaskbarGroup? afterSecond = await service.GetGroupAsync(group.Id);
        Assert.NotNull(afterSecond);
        string? secondIconPath = afterSecond.CurrentIconPath;
        Assert.NotNull(secondIconPath);
        Assert.True(File.Exists(secondIconPath));

        Assert.NotEqual(firstIconPath, secondIconPath);
        Assert.False(File.Exists(firstIconPath));
    }

    [Fact]
    public async Task PrepareForPinAsync_CreatesPersistentGuidFolderIconAndBumpsPinRevision()
    {
        string configPath = Path.Combine(_tempRoot, "tb-pin.json");
        string groupsDir = Path.Combine(_tempRoot, "tb-pin-groups");
        string shortcutsDir = Path.Combine(_tempRoot, "tb-pin-shortcuts");
        string iconsDir = Path.Combine(_tempRoot, "tb-pin-icons");
        string pinnedIconsDir = Path.Combine(_tempRoot, "tb-pinned-icons");

        var shortcuts = new FakeShortcutService();
        var notifications = new FakeNotificationService();
        var extractor = new FakeIconExtractor();
        var iconService = new DynamicIconService(extractor, shortcuts, notifications, iconsDirectory: iconsDir);
        using var store = new TaskbarGroupStore(configPath);
        var service = new TaskbarGroupService(store, shortcuts, iconService, groupsDir, shortcutsDir, pinnedIconsDir);
        var settings = new AppSettings();

        TaskbarGroup created = await service.CreateGroupAsync("Dev", @"C:\Apps\FolderUp.exe", settings);
        string initialAumid = created.AppUserModelId;

        TaskbarGroup firstPin = await service.PrepareForPinAsync(created.Id, settings);
        Assert.Equal(1, firstPin.PinRevision);
        Assert.NotEqual(initialAumid, firstPin.AppUserModelId);
        Assert.EndsWith(".r1", firstPin.AppUserModelId, StringComparison.Ordinal);
        Assert.NotNull(firstPin.PinnedIconPath);
        Assert.True(File.Exists(firstPin.PinnedIconPath));
        Assert.StartsWith(Path.GetFullPath(pinnedIconsDir), Path.GetFullPath(firstPin.PinnedIconPath), StringComparison.OrdinalIgnoreCase);

        // Subsequent icon refreshes must NOT delete the persistent pinned icon snapshot.
        await service.RefreshGroupIconAsync(created.Id, settings, forceRefresh: true, forceUniqueIconFileName: true);
        Assert.True(File.Exists(firstPin.PinnedIconPath));

        // Second re-pin creates a new GUID folder and increments PinRevision.
        TaskbarGroup secondPin = await service.PrepareForPinAsync(created.Id, settings);
        Assert.Equal(2, secondPin.PinRevision);
        Assert.EndsWith(".r2", secondPin.AppUserModelId, StringComparison.Ordinal);
        Assert.NotNull(secondPin.PinnedIconPath);
        Assert.True(File.Exists(secondPin.PinnedIconPath));
        Assert.NotEqual(Path.GetDirectoryName(firstPin.PinnedIconPath), Path.GetDirectoryName(secondPin.PinnedIconPath));
        Assert.True(File.Exists(firstPin.PinnedIconPath));
    }

    [Fact]
    public async Task CleanupUnusedPinnedIconsAsync_DeletesOnlyUnreferencedFoldersAndPreservesPinnedOnes()
    {
        string configPath = Path.Combine(_tempRoot, "tb-gc.json");
        string groupsDir = Path.Combine(_tempRoot, "tb-gc-groups");
        string shortcutsDir = Path.Combine(_tempRoot, "tb-gc-shortcuts");
        string iconsDir = Path.Combine(_tempRoot, "tb-gc-icons");
        string pinnedIconsDir = Path.Combine(_tempRoot, "tb-gc-pinned-icons");
        string fakeUserPinnedDir = Path.Combine(_tempRoot, "fake-user-pinned");
        Directory.CreateDirectory(fakeUserPinnedDir);

        var shortcuts = new FakeShortcutService();
        var notifications = new FakeNotificationService();
        var extractor = new FakeIconExtractor();
        var iconService = new DynamicIconService(extractor, shortcuts, notifications, iconsDirectory: iconsDir);
        using var store = new TaskbarGroupStore(configPath);
        var service = new TaskbarGroupService(store, shortcuts, iconService, groupsDir, shortcutsDir, pinnedIconsDir);
        var settings = new AppSettings();

        TaskbarGroup group = await service.CreateGroupAsync("Media", @"C:\Apps\FolderUp.exe", settings);

        // Pin #1 (will be kept because Windows User Pinned\TaskBar shortcut references it)
        TaskbarGroup pin1 = await service.PrepareForPinAsync(group.Id, settings);
        string pin1Dir = Path.GetDirectoryName(pin1.PinnedIconPath!)!;
        string windowsPinnedLnk = Path.Combine(fakeUserPinnedDir, "Media.lnk");
        await File.WriteAllTextAsync(windowsPinnedLnk, string.Empty);
        shortcuts.IconPaths[windowsPinnedLnk] = pin1.PinnedIconPath!;

        // Pin #2 (orphan — neither referenced by Windows shortcut nor current PinnedIconPath)
        TaskbarGroup pin2 = await service.PrepareForPinAsync(group.Id, settings);
        string pin2Dir = Path.GetDirectoryName(pin2.PinnedIconPath!)!;

        // Pin #3 (active PinnedIconPath on group)
        TaskbarGroup pin3 = await service.PrepareForPinAsync(group.Id, settings);
        string pin3Dir = Path.GetDirectoryName(pin3.PinnedIconPath!)!;

        int deleted = await service.CleanupUnusedPinnedIconsAsync(fakeUserPinnedDir, minAge: TimeSpan.Zero);

        Assert.Equal(1, deleted);
        Assert.True(Directory.Exists(pin1Dir));
        Assert.False(Directory.Exists(pin2Dir));
        Assert.True(Directory.Exists(pin3Dir));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort temp cleanup.
        }
    }

    private sealed class FakeShortcutService : IShellShortcutService
    {
        public List<ShortcutDescriptor> CreatedDescriptors { get; } = [];
        public Dictionary<string, string> IconPaths { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void CreateOrUpdateShortcut(ShortcutDescriptor descriptor)
        {
            CreatedDescriptors.Add(descriptor);
            string? dir = Path.GetDirectoryName(descriptor.ShortcutPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(descriptor.ShortcutPath, descriptor.Arguments ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(descriptor.IconPath))
            {
                IconPaths[descriptor.ShortcutPath] = descriptor.IconPath;
            }
        }

        public void UpdateShortcutIcon(string shortcutPath, string iconPath, int iconIndex = 0)
        {
            IconPaths[shortcutPath] = iconPath;
        }

        public string? GetShortcutIconPath(string shortcutPath)
        {
            return IconPaths.TryGetValue(shortcutPath, out string? iconPath) ? iconPath : null;
        }
    }

    private sealed class FakeNotificationService : IShellNotificationService
    {
        public void NotifyItemUpdated(string path) { }
        public void NotifyAssociationsChanged() { }
        public void SoftRefreshDesktopIconCache() { }
    }

    private sealed class FakeIconExtractor : IShellIconExtractor
    {
        public ExtractedIconBitmap? ExtractIcon(string path, int size)
        {
            byte[] pixels = new byte[16 * 16 * 4];
            Array.Fill(pixels, (byte)200);
            return new ExtractedIconBitmap(pixels, 16, 16);
        }
    }
}
