namespace DesktopFolders.Core.Services.Platform;

/// <summary>
/// Top-down 32-bit BGRA bitmap extracted from the Windows shell for a file or directory.
/// </summary>
public sealed record ExtractedIconBitmap(
    byte[] BgraPixels,
    int Width,
    int Height);
