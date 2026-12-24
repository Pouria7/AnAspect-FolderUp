using DesktopFolders.Abstractions.Theming;

namespace DesktopFolders.Core.Popup;

/// <summary>
/// Built-in Windows 11 Fluent dark/light theme provider for the dynamic folder popup.
/// </summary>
public sealed class DefaultFluentThemeProvider : IPopupThemeProvider
{
    public const string ProviderId = "default-fluent";

    public string Id => ProviderId;
    public string DisplayName => "Windows 11 Fluent";

    public PopupThemeTokens GetThemeTokens(bool isDarkMode) => isDarkMode
        ? new PopupThemeTokens(
            BackgroundHex: "#F01C1F27",
            BorderHex: "#48FFFFFF",
            TextPrimaryHex: "#F6F8FC",
            TextSecondaryHex: "#B8C0D0",
            HoverHex: "#24FFFFFF",
            CornerRadius: 16)
        : new PopupThemeTokens(
            BackgroundHex: "#F5F8F9FD",
            BorderHex: "#2E1C2230",
            TextPrimaryHex: "#181B22",
            TextSecondaryHex: "#586274",
            HoverHex: "#14181E2E",
            CornerRadius: 16);
}
