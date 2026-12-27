namespace FolderUp.Abstractions.Icons;

/// <summary>
/// Supported outer frame silhouettes for composite folder icons.
/// </summary>
public enum IconContainerShape
{
    RoundedSquare,
    Squircle,
    Circle,
    Hexagon
}

/// <summary>
/// Color and geometry tokens describing the outer frame behind composite folder icons.
/// </summary>
public sealed record IconContainerThemeTokens(
    IconContainerShape Shape,
    string TopGradientHex,
    string BottomGradientHex,
    string BorderHex,
    string? RimHex,
    string EmptyFolderGlyphHex,
    float CornerRadiusRatio = 0.20f,
    float PaddingRatio = 0.045f,
    float BorderStrokeRatio = 0.015f);

/// <summary>
/// Extension contract for custom composite folder icon container themes (colors and shape).
/// </summary>
public interface IIconContainerThemeProvider
{
    /// <summary>Unique theme provider identifier (e.g. "default-frosted").</summary>
    string Id { get; }

    /// <summary>Display name shown in settings UI.</summary>
    string DisplayName { get; }

    /// <summary>Returns container tokens for either dark or light mode.</summary>
    IconContainerThemeTokens GetThemeTokens(bool isDarkTheme);
}
