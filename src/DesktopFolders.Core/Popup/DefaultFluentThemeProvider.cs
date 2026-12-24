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
            BackgroundHex: "#EB1F2229",
            BorderHex: "#44FFFFFF",
            TextPrimaryHex: "#F5F7FA",
            TextSecondaryHex: "#B5BCC9",
            HoverHex: "#26FFFFFF",
            CornerRadius: 12)
        : new PopupThemeTokens(
            BackgroundHex: "#F2F7F8FC",
            BorderHex: "#28000000",
            TextPrimaryHex: "#1A1D24",
            TextSecondaryHex: "#555E6E",
            HoverHex: "#14000000",
            CornerRadius: 12);
}
