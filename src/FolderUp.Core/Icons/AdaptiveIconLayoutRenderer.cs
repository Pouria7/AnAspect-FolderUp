using FolderUp.Abstractions.Icons;
using SkiaSharp;

namespace FolderUp.Core.Icons;

/// <summary>
/// Renders Windows 11-style frosted container icons using adaptive layouts for 0, 1, 2, 3, and 4+ items.
/// </summary>
public sealed class AdaptiveIconLayoutRenderer : IIconLayoutRenderer
{
    public const string RendererId = "default-adaptive";

    public string Id => RendererId;
    public string DisplayName => "Windows 11 Adaptive Grid";

    public RenderedIconResult Render(IconLayoutRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        int size = Math.Max(16, request.CanvasSize);
        var info = new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        IconContainerPainter.DrawContainer(canvas, size, request.IsDarkTheme, request.ContainerTheme);

        IReadOnlyList<IconSourceItem> items = request.Items;
        switch (items.Count)
        {
            case 0:
                IconContainerPainter.DrawEmptyFolderGlyph(canvas, size, request.IsDarkTheme, request.ContainerTheme);
                break;
            case 1:
                IconContainerPainter.DrawItemInRect(canvas, items[0], IconContainerPainter.CenteredSquare(size, 0.58f));
                break;
            case 2:
                IconContainerPainter.DrawTwoItemSideBySide(canvas, size, items);
                break;
            case 3:
                IconContainerPainter.DrawThreeItemTriangle(canvas, size, items);
                break;
            default:
                IconContainerPainter.DrawFourItemGrid(canvas, size, items);
                break;
        }

        using var snapshot = surface.Snapshot();
        using var pngData = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        return new RenderedIconResult(pngData.ToArray(), size, size);
    }
}
