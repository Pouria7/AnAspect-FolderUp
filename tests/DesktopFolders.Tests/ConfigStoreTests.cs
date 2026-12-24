using DesktopFolders.Core.Models;
using DesktopFolders.Core.Storage;

namespace DesktopFolders.Tests;

public sealed class ConfigStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _configPath;

    public ConfigStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FolderUpTests_{Guid.NewGuid():N}");
        _configPath = Path.Combine(_tempDir, "config.json");
    }

    [Fact]
    public async Task LoadAsync_WhenFileDoesNotExist_ReturnsDefaultConfig()
    {
        using var store = new ConfigStore(_configPath);

        AppConfig config = await store.LoadAsync();

        Assert.Equal(1, config.SchemaVersion);
        Assert.Equal(AppThemeMode.System, config.Settings.ThemeMode);
        Assert.Equal(PopupIconSize.Medium, config.Settings.PopupIconSize);
        Assert.Equal(12, config.Settings.MaxVisibleItems);
        Assert.False(config.Settings.StartWithWindows);
        Assert.Empty(config.Folders);
    }

    [Fact]
    public async Task SaveAndLoadAsync_RoundTripsSettingsAndManagedFolders()
    {
        using var store = new ConfigStore(_configPath);
        var created = new DateTimeOffset(2026, 12, 24, 18, 0, 0, TimeSpan.Zero);

        var original = new AppConfig
        {
            SchemaVersion = 1,
            Settings = new AppSettings
            {
                ThemeMode = AppThemeMode.Dark,
                PopupIconSize = PopupIconSize.Large,
                MaxVisibleItems = 9,
                StartWithWindows = true,
                IconLayoutRendererId = "custom-grid",
                ThemeProviderId = "mica-dark"
            },
            Folders =
            [
                new ManagedFolder
                {
                    Id = "folder-abc",
                    DisplayName = "Projects",
                    OriginalFolderPath = @"C:\Users\Demo\Desktop\Projects",
                    ShortcutPath = @"C:\Users\Demo\Desktop\Projects.lnk",
                    CurrentIconPath = @"C:\Users\Demo\AppData\Local\AnAspectFolderUp\icons\folder-abc_deadbeef.ico",
                    Status = ManagedFolderStatus.Active,
                    CreatedAtUtc = created,
                    LastIconUpdatedUtc = created.AddMinutes(5)
                }
            ]
        };

        await store.SaveAsync(original);
        AppConfig reloaded = await store.LoadAsync();

        Assert.Equal(original.SchemaVersion, reloaded.SchemaVersion);
        Assert.Equal(AppThemeMode.Dark, reloaded.Settings.ThemeMode);
        Assert.Equal(PopupIconSize.Large, reloaded.Settings.PopupIconSize);
        Assert.Equal(9, reloaded.Settings.MaxVisibleItems);
        Assert.True(reloaded.Settings.StartWithWindows);
        Assert.Equal("custom-grid", reloaded.Settings.IconLayoutRendererId);
        Assert.Equal("mica-dark", reloaded.Settings.ThemeProviderId);

        ManagedFolder folder = Assert.Single(reloaded.Folders);
        Assert.Equal("folder-abc", folder.Id);
        Assert.Equal("Projects", folder.DisplayName);
        Assert.Equal(@"C:\Users\Demo\Desktop\Projects", folder.OriginalFolderPath);
        Assert.Equal(@"C:\Users\Demo\Desktop\Projects.lnk", folder.ShortcutPath);
        Assert.Equal(original.Folders[0].CurrentIconPath, folder.CurrentIconPath);
        Assert.Equal(ManagedFolderStatus.Active, folder.Status);
        Assert.Equal(created, folder.CreatedAtUtc);
        Assert.Equal(created.AddMinutes(5), folder.LastIconUpdatedUtc);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
