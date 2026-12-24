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
            BackgroundHex: "#EC191C24",
            BorderHex: "#4AFFFFFF",
            TextPrimaryHex: "#F6F8FC",
            TextSecondaryHex: "#C2CAD8",
            HoverHex: "#26FFFFFF",
            CornerRadius: 16)
        : new PopupThemeTokens(
            BackgroundHex: "#F4F6F8FD",
            BorderHex: "#301C2230",
            TextPrimaryHex: "#181B22",
            TextSecondaryHex: "#505A6B",
            HoverHex: "#18181E2E",
            CornerRadius: 16);
}
