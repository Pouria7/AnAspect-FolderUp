using DesktopFolders.Abstractions.Icons;
using SkiaSharp;

namespace DesktopFolders.Core.Icons;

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

        DrawFrostedContainer(canvas, size, request.IsDarkTheme);

        IReadOnlyList<IconSourceItem> items = request.Items;
        switch (items.Count)
        {
            case 0:
                DrawEmptyFolderGlyph(canvas, size, request.IsDarkTheme);
                break;
            case 1:
                DrawItemInRect(canvas, items[0], CenteredSquare(size, 0.58f));
                break;
            case 2:
                DrawTwoItemLayout(canvas, size, items);
                break;
            case 3:
                DrawThreeItemTriangleLayout(canvas, size, items);
                break;
            default:
                DrawFourItemGridLayout(canvas, size, items);
                break;
        }

        using var snapshot = surface.Snapshot();
        using var pngData = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        return new RenderedIconResult(pngData.ToArray(), size, size);
    }

    private static void DrawFrostedContainer(SKCanvas canvas, int size, bool isDarkTheme)
    {
        float padding = size * 0.045f;
        float radius = size * 0.20f;
        var rect = new SKRect(padding, padding, size - padding, size - padding);
        using var roundRect = new SKRoundRect(rect, radius, radius);

        SKColor topColor = isDarkTheme
            ? new SKColor(58, 66, 82, 232)
            : new SKColor(248, 250, 255, 236);
        SKColor bottomColor = isDarkTheme
            ? new SKColor(34, 39, 50, 238)
            : new SKColor(220, 228, 240, 238);

        using (var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill })
        using (var gradient = SKShader.CreateLinearGradient(
            new SKPoint(rect.MidX, rect.Top),
            new SKPoint(rect.MidX, rect.Bottom),
            [topColor, bottomColor],
            null,
            SKShaderTileMode.Clamp))
        {
            fillPaint.Shader = gradient;
            canvas.DrawRoundRect(roundRect, fillPaint);
        }

        // Subtle outer border highlight
        SKColor borderColor = isDarkTheme
            ? new SKColor(255, 255, 255, 62)
            : new SKColor(255, 255, 255, 210);
        float strokeWidth = Math.Max(1f, size * 0.015f);
        var strokeRect = new SKRect(
            rect.Left + (strokeWidth * 0.5f),
            rect.Top + (strokeWidth * 0.5f),
            rect.Right - (strokeWidth * 0.5f),
            rect.Bottom - (strokeWidth * 0.5f));
        using var strokeRoundRect = new SKRoundRect(strokeRect, Math.Max(1f, radius - strokeWidth * 0.5f));
        using var borderPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            Color = borderColor
        };
        canvas.DrawRoundRect(strokeRoundRect, borderPaint);

        // Soft inner bottom rim for light mode separation against bright wallpapers
        if (!isDarkTheme)
        {
            using var rimPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(0.75f, size * 0.008f),
                Color = new SKColor(90, 108, 138, 65)
            };
            canvas.DrawRoundRect(roundRect, rimPaint);
        }
    }

    private static void DrawEmptyFolderGlyph(SKCanvas canvas, int size, bool isDarkTheme)
    {
        float glyphW = size * 0.52f;
        float glyphH = size * 0.39f;
        float left = (size - glyphW) * 0.5f;
        float top = (size - glyphH) * 0.5f;
        float r = size * 0.045f;
        float tabW = glyphW * 0.42f;
        float tabH = glyphH * 0.22f;

        using var path = new SKPath();
        path.MoveTo(left + r, top);
        path.LineTo(left + tabW - r, top);
        path.QuadTo(left + tabW, top, left + tabW + tabH * 0.45f, top + tabH * 0.55f);
        path.LineTo(left + tabW + tabH * 0.7f, top + tabH);
        path.LineTo(left + glyphW - r, top + tabH);
        path.QuadTo(left + glyphW, top + tabH, left + glyphW, top + tabH + r);
        path.LineTo(left + glyphW, top + glyphH - r);
        path.QuadTo(left + glyphW, top + glyphH, left + glyphW - r, top + glyphH);
        path.LineTo(left + r, top + glyphH);
        path.QuadTo(left, top + glyphH, left, top + glyphH - r);
        path.LineTo(left, top + r);
        path.QuadTo(left, top, left + r, top);
        path.Close();

        SKColor glyphColor = isDarkTheme
            ? new SKColor(170, 186, 214, 135)
            : new SKColor(102, 122, 152, 145);

        using var fillPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = glyphColor
        };
        canvas.DrawPath(path, fillPaint);
    }

    private static void DrawTwoItemLayout(SKCanvas canvas, int size, IReadOnlyList<IconSourceItem> items)
    {
        float cell = size * 0.35f;
        float gap = size * 0.07f;
        float totalW = (cell * 2f) + gap;
        float startX = (size - totalW) * 0.5f;
        float topY = (size - cell) * 0.5f;

        DrawItemInRect(canvas, items[0], SKRect.Create(startX, topY, cell, cell));
        DrawItemInRect(canvas, items[1], SKRect.Create(startX + cell + gap, topY, cell, cell));
    }

    private static void DrawThreeItemTriangleLayout(SKCanvas canvas, int size, IReadOnlyList<IconSourceItem> items)
    {
        float cell = size * 0.34f;
        float hGap = size * 0.07f;
        float vGap = size * 0.055f;
        float totalH = (cell * 2f) + vGap;
        float topY = (size - totalH) * 0.5f;
        float bottomY = topY + cell + vGap;
        float bottomTotalW = (cell * 2f) + hGap;
        float bottomStartX = (size - bottomTotalW) * 0.5f;

        // Top centered
        DrawItemInRect(canvas, items[0], SKRect.Create((size - cell) * 0.5f, topY, cell, cell));
        // Bottom pair
        DrawItemInRect(canvas, items[1], SKRect.Create(bottomStartX, bottomY, cell, cell));
        DrawItemInRect(canvas, items[2], SKRect.Create(bottomStartX + cell + hGap, bottomY, cell, cell));
    }

    private static void DrawFourItemGridLayout(SKCanvas canvas, int size, IReadOnlyList<IconSourceItem> items)
    {
        float cell = size * 0.35f;
        float gap = size * 0.065f;
        float total = (cell * 2f) + gap;
        float start = (size - total) * 0.5f;

        DrawItemInRect(canvas, items[0], SKRect.Create(start, start, cell, cell));
        DrawItemInRect(canvas, items[1], SKRect.Create(start + cell + gap, start, cell, cell));
        DrawItemInRect(canvas, items[2], SKRect.Create(start, start + cell + gap, cell, cell));
        DrawItemInRect(canvas, items[3], SKRect.Create(start + cell + gap, start + cell + gap, cell, cell));
    }

    private static SKRect CenteredSquare(int size, float fraction)
    {
        float side = size * fraction;
        float offset = (size - side) * 0.5f;
        return SKRect.Create(offset, offset, side, side);
    }

    private static void DrawItemInRect(SKCanvas canvas, IconSourceItem item, SKRect targetRect)
    {
        if (item.PngBytes is null || item.PngBytes.Length == 0)
        {
            return;
        }

        using var bitmap = SKBitmap.Decode(item.PngBytes);
        if (bitmap is null || bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            return;
        }

        SKRect dest = FitAspectRatio(bitmap.Width, bitmap.Height, targetRect);
        using var image = SKImage.FromBitmap(bitmap);
        using var paint = new SKPaint { IsAntialias = true };
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        canvas.DrawImage(image, dest, sampling, paint);
    }

    private static SKRect FitAspectRatio(int sourceWidth, int sourceHeight, SKRect bounds)
    {
        float scale = Math.Min(bounds.Width / sourceWidth, bounds.Height / sourceHeight);
        float drawW = sourceWidth * scale;
        float drawH = sourceHeight * scale;
        float left = bounds.Left + ((bounds.Width - drawW) * 0.5f);
        float top = bounds.Top + ((bounds.Height - drawH) * 0.5f);
        return SKRect.Create(left, top, drawW, drawH);
    }
}
