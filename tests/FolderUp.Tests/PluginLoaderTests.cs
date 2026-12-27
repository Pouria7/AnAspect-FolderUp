using FolderUp.Core.Plugins;

namespace FolderUp.Tests;

public sealed class PluginLoaderTests
{
    [Fact]
    public void LoadFromDirectory_WhenDirectoryMissing_ReturnsEmptyRegistryWithoutErrors()
    {
        string missingDir = Path.Combine(Path.GetTempPath(), $"FolderUpMissing_{Guid.NewGuid():N}");

        PluginRegistry registry = PluginLoader.LoadFromDirectory(missingDir);

        Assert.Empty(registry.IconRenderers);
        Assert.Empty(registry.PopupActions);
        Assert.Empty(registry.ThemeProviders);
        Assert.Empty(registry.IconContainerThemes);
        Assert.Empty(registry.LoadErrors);
        Assert.Equal(0, registry.TotalExtensionCount);
    }

    [Fact]
    public void LoadFromDirectory_WhenDirectoryEmpty_ReturnsEmptyRegistryWithoutErrors()
    {
        string emptyDir = Path.Combine(Path.GetTempPath(), $"FolderUpEmpty_{Guid.NewGuid():N}");
        Directory.CreateDirectory(emptyDir);
        try
        {
            PluginRegistry registry = PluginLoader.LoadFromDirectory(emptyDir);

            Assert.Empty(registry.IconRenderers);
            Assert.Empty(registry.PopupActions);
            Assert.Empty(registry.ThemeProviders);
            Assert.Empty(registry.IconContainerThemes);
            Assert.Empty(registry.LoadErrors);
        }
        finally
        {
            Directory.Delete(emptyDir, recursive: true);
        }
    }
}
