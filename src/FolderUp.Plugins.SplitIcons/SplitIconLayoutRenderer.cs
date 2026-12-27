using FolderUp.Abstractions.Icons;
using FolderUp.Core.Icons;
using SkiaSharp;

namespace FolderUp.Plugins.SplitIcons;

/// <summary>
/// Controls the split angle for 2-item folders inside <see cref="SplitIconLayoutRenderer"/>.
/// Three-item folders always use parallel diagonal strips (<c>///</c>).
/// </summary>
public enum SplitIconStyle
{
    Vertical,
    Diagonal
}

/// <summary>
/// Renders composite folder icons with split-half masks for 2 items and
/// equal-area parallel diagonal strips for 3 items.
/// </summary>
public sealed class SplitIconLayoutRenderer : IIconLayoutRenderer
{
    public const string VerticalRendererId = "split-icons-vertical";
    public const string DiagonalRendererId = "split-icons-diagonal";

    private readonly SplitIconStyle _style;

    public SplitIconLayoutRenderer(SplitIconStyle style)
    {
        _style = style;
        (Id, DisplayName) = style switch
        {
            SplitIconStyle.Diagonal => (DiagonalRendererId, "Split Icons (2 & 3 Diagonal)"),
            _ => (VerticalRendererId, "Split Icons (2 Vertical · 3 Diagonal)")
        };
    }

    public SplitIconStyle Style => _style;
    public string Id { get; }
    public string DisplayName { get; }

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
                if (_style == SplitIconStyle.Diagonal)
                {
                    DrawTwoItemSplitDiagonal(canvas, size, items);
                }
                else
                {
                    DrawTwoItemSplitVertical(canvas, size, items);
                }
                break;
            case 3:
                DrawThreeItemDiagonalStrips(canvas, size, items);
                break;
            default:
                IconContainerPainter.DrawFourItemGrid(canvas, size, items);
                break;
        }

        using var snapshot = surface.Snapshot();
        using var pngData = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        return new RenderedIconResult(pngData.ToArray(), size, size);
    }

    private static void DrawTwoItemSplitVertical(SKCanvas canvas, int size, IReadOnlyList<IconSourceItem> items)
    {
        SKRect composite = IconContainerPainter.CenteredSquare(size, 0.74f);
        float gap = Math.Clamp(size * (5f / 256f), 1.5f, 6f);
        float halfGap = gap * 0.5f;
        float midX = composite.MidX;

        canvas.Save();
        canvas.ClipRect(
            new SKRect(composite.Left, composite.Top, midX - halfGap, composite.Bottom),
            SKClipOperation.Intersect,
            antialias: true);
        IconContainerPainter.DrawItemInRect(canvas, items[0], composite);
        canvas.Restore();

        canvas.Save();
        canvas.ClipRect(
            new SKRect(midX + halfGap, composite.Top, composite.Right, composite.Bottom),
            SKClipOperation.Intersect,
            antialias: true);
        IconContainerPainter.DrawItemInRect(canvas, items[1], composite);
        canvas.Restore();
    }

    private static void DrawTwoItemSplitDiagonal(SKCanvas canvas, int size, IReadOnlyList<IconSourceItem> items)
    {
        SKRect composite = IconContainerPainter.CenteredSquare(size, 0.74f);
        float gap = Math.Clamp(size * (5f / 256f), 1.5f, 6f);
        float diagOffset = Math.Min((gap * 0.5f) * MathF.Sqrt(2f), composite.Width * 0.4f);

        using var upperLeft = new SKPath();
        upperLeft.MoveTo(composite.Left, composite.Top);
        upperLeft.LineTo(composite.Right - diagOffset, composite.Top);
        upperLeft.LineTo(composite.Left, composite.Bottom - diagOffset);
        upperLeft.Close();

        canvas.Save();
        canvas.ClipPath(upperLeft, SKClipOperation.Intersect, antialias: true);
        IconContainerPainter.DrawItemInRect(canvas, items[0], composite);
        canvas.Restore();

        using var lowerRight = new SKPath();
        lowerRight.MoveTo(composite.Right, composite.Bottom);
        lowerRight.LineTo(composite.Left + diagOffset, composite.Bottom);
        lowerRight.LineTo(composite.Right, composite.Top + diagOffset);
        lowerRight.Close();

        canvas.Save();
        canvas.ClipPath(lowerRight, SKClipOperation.Intersect, antialias: true);
        IconContainerPainter.DrawItemInRect(canvas, items[1], composite);
        canvas.Restore();
    }

    private static void DrawThreeItemDiagonalStrips(SKCanvas canvas, int size, IReadOnlyList<IconSourceItem> items)
    {
        SKRect composite = IconContainerPainter.CenteredSquare(size, 0.74f);
        float s = composite.Width;
        float gap = Math.Clamp(size * (5f / 256f), 1.5f, 6f);
        float d = Math.Min((gap * 0.5f) * MathF.Sqrt(2f), s * 0.08f);

        // Equal-area parallel diagonal cut lines (u + v = u1 and u + v = u2)
        float u1 = 0.8165f * s;
        float u2 = 1.1835f * s;

        float a = u1 - d;
        using var band0 = new SKPath();
        band0.MoveTo(composite.Left, composite.Top);
        band0.LineTo(composite.Left + a, composite.Top);
        band0.LineTo(composite.Left, composite.Top + a);
        band0.Close();

        canvas.Save();
        canvas.ClipPath(band0, SKClipOperation.Intersect, antialias: true);
        IconContainerPainter.DrawItemInRect(canvas, items[0], composite);
        canvas.Restore();

        float b1 = u1 + d;
        float b2 = u2 - d;
        using var band1 = new SKPath();
        band1.MoveTo(composite.Left + b1, composite.Top);
        band1.LineTo(composite.Right, composite.Top);
        band1.LineTo(composite.Right, composite.Top + (b2 - s));
        band1.LineTo(composite.Left + (b2 - s), composite.Bottom);
        band1.LineTo(composite.Left, composite.Bottom);
        band1.LineTo(composite.Left, composite.Top + b1);
        band1.Close();

        canvas.Save();
        canvas.ClipPath(band1, SKClipOperation.Intersect, antialias: true);
        IconContainerPainter.DrawItemInRect(canvas, items[1], composite);
        canvas.Restore();

        float c = (2f * s) - (u2 + d);
        using var band2 = new SKPath();
        band2.MoveTo(composite.Right, composite.Bottom);
        band2.LineTo(composite.Right - c, composite.Bottom);
        band2.LineTo(composite.Right, composite.Bottom - c);
        band2.Close();

        canvas.Save();
        canvas.ClipPath(band2, SKClipOperation.Intersect, antialias: true);
        IconContainerPainter.DrawItemInRect(canvas, items[2], composite);
        canvas.Restore();
    }
}
