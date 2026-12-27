namespace FolderUp.Abstractions.Icons;

/// <summary>
/// Represents an extracted source icon or thumbnail passed to an <see cref="IIconLayoutRenderer"/>.
/// </summary>
public sealed record IconSourceItem(
    string ItemPath,
    string DisplayName,
    byte[] PngBytes,
    int Width,
    int Height);

/// <summary>
/// Input parameters for rendering a composite folder icon frame.
/// </summary>
public sealed record IconLayoutRequest(
    int CanvasSize,
    IReadOnlyList<IconSourceItem> Items,
    bool IsDarkTheme,
    IconContainerThemeTokens? ContainerTheme = null);

/// <summary>
/// Output PNG image produced by an <see cref="IIconLayoutRenderer"/>.
/// </summary>
public sealed record RenderedIconResult(
    byte[] PngBytes,
    int Width,
    int Height);

/// <summary>
/// Extension contract for custom adaptive folder icon layouts and styles.
/// </summary>
public interface IIconLayoutRenderer
{
    /// <summary>Unique renderer identifier (e.g. "default-adaptive").</summary>
    string Id { get; }

    /// <summary>Display name shown in settings UI.</summary>
    string DisplayName { get; }

    /// <summary>Renders a single square PNG frame for the requested canvas size and items.</summary>
    RenderedIconResult Render(IconLayoutRequest request);
}
