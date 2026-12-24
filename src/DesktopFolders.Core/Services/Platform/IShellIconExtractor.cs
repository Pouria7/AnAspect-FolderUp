namespace DesktopFolders.Core.Services.Platform;

/// <summary>
/// Extracts shell icons or thumbnails for filesystem items.
/// </summary>
public interface IShellIconExtractor
{
    ExtractedIconBitmap? ExtractIcon(string itemPath, int size);
}
