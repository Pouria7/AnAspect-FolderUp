using DesktopFolders.Abstractions.Theming;
using DesktopFolders.Core.Popup;

namespace DesktopFolders.Tests;

public sealed class DefaultFluentThemeProviderTests
{
    [Fact]
    public void GetThemeTokens_ReturnsDistinctValidDarkAndLightTokens()
    {
        var provider = new DefaultFluentThemeProvider();

        PopupThemeTokens dark = provider.GetThemeTokens(isDarkMode: true);
        PopupThemeTokens light = provider.GetThemeTokens(isDarkMode: false);

        Assert.Equal("default-fluent", provider.Id);
        Assert.NotEqual(dark.BackgroundHex, light.BackgroundHex);
        Assert.NotEqual(dark.TextPrimaryHex, light.TextPrimaryHex);
        Assert.StartsWith("#", dark.BackgroundHex);
        Assert.StartsWith("#", light.BackgroundHex);
        Assert.True(dark.CornerRadius > 0);
        Assert.True(light.CornerRadius > 0);
    }
}
