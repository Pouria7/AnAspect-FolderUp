namespace DesktopFolders.Abstractions.Theming;

/// <summary>
/// Color and geometry tokens describing a popup theme variant.
/// </summary>
public sealed record PopupThemeTokens(
    string BackgroundHex,
    string BorderHex,
    string TextPrimaryHex,
    string TextSecondaryHex,
    string HoverHex,
    double CornerRadius);

/// <summary>
/// Extension contract for custom popup visual themes.
/// </summary>
public interface IPopupThemeProvider
{
    /// <summary>Unique theme provider identifier (e.g. "default-fluent").</summary>
    string Id { get; }

    /// <summary>Display name shown in settings UI.</summary>
    string DisplayName { get; }

    /// <summary>Returns theme tokens for either dark or light mode.</summary>
    PopupThemeTokens GetThemeTokens(bool isDarkMode);
}
