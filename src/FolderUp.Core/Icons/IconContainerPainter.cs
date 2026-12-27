using FolderUp.Abstractions.Icons;
using SkiaSharp;

namespace FolderUp.Core.Icons;

/// <summary>
/// Shared SkiaSharp drawing helpers for composite folder icon frames, empty glyphs,
/// and standard adaptive item placements so icon layout and theme plugins stay decoupled.
/// </summary>
public static class IconContainerPainter
{
    public const string DefaultThemeId = "default-frosted";

    private static readonly IconContainerThemeTokens DefaultDarkTheme = new(
        Shape: IconContainerShape.RoundedSquare,
        TopGradientHex: "#E83A4252",
        BottomGradientHex: "#EE222732",
        BorderHex: "#3EFFFFFF",
        RimHex: null,
        EmptyFolderGlyphHex: "#87AABAD6",
        CornerRadiusRatio: 0.20f,
        PaddingRatio: 0.045f,
        BorderStrokeRatio: 0.015f);

    private static readonly IconContainerThemeTokens DefaultLightTheme = new(
        Shape: IconContainerShape.RoundedSquare,
        TopGradientHex: "#ECF8FAFF",
        BottomGradientHex: "#EEDCE4F0",
        BorderHex: "#D2FFFFFF",
        RimHex: "#415A6C8A",
        EmptyFolderGlyphHex: "#91667A98",
        CornerRadiusRatio: 0.20f,
        PaddingRatio: 0.045f,
        BorderStrokeRatio: 0.015f);

    public static IconContainerThemeTokens GetDefaultThemeTokens(bool isDarkTheme) =>
        isDarkTheme ? DefaultDarkTheme : DefaultLightTheme;

    public static void DrawContainer(
        SKCanvas canvas,
        int size,
        bool isDarkTheme,
        IconContainerThemeTokens? theme = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        IconContainerThemeTokens fallback = GetDefaultThemeTokens(isDarkTheme);
        IconContainerThemeTokens tokens = theme ?? fallback;

        float padding = size * Math.Clamp(tokens.PaddingRatio, 0f, 0.2f);
        float radiusRatio = tokens.Shape == IconContainerShape.Squircle
            ? Math.Max(tokens.CornerRadiusRatio, 0.28f)
            : tokens.CornerRadiusRatio;
        float radius = size * Math.Clamp(radiusRatio, 0f, 0.5f);
        var rect = new SKRect(padding, padding, size - padding, size - padding);

        SKColor topColor = ParseColorOrDefault(tokens.TopGradientHex, ParseColorOrDefault(fallback.TopGradientHex, SKColors.DarkSlateGray));
        SKColor bottomColor = ParseColorOrDefault(tokens.BottomGradientHex, ParseColorOrDefault(fallback.BottomGradientHex, SKColors.Black));
        SKColor borderColor = ParseColorOrDefault(tokens.BorderHex, ParseColorOrDefault(fallback.BorderHex, SKColors.White));

        using SKPath outerPath = BuildContainerPath(rect, tokens.Shape, radius);
        using (var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill })
        using (var gradient = SKShader.CreateLinearGradient(
            new SKPoint(rect.MidX, rect.Top),
            new SKPoint(rect.MidX, rect.Bottom),
            [topColor, bottomColor],
            null,
            SKShaderTileMode.Clamp))
        {
            fillPaint.Shader = gradient;
            canvas.DrawPath(outerPath, fillPaint);
        }

        // Subtle outer border highlight
        float strokeWidth = Math.Max(1f, size * Math.Clamp(tokens.BorderStrokeRatio, 0.005f, 0.08f));
        var strokeRect = new SKRect(
            rect.Left + (strokeWidth * 0.5f),
            rect.Top + (strokeWidth * 0.5f),
            rect.Right - (strokeWidth * 0.5f),
            rect.Bottom - (strokeWidth * 0.5f));
        using SKPath strokePath = BuildContainerPath(strokeRect, tokens.Shape, Math.Max(1f, radius - strokeWidth * 0.5f));
        using var borderPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            Color = borderColor
        };
        canvas.DrawPath(strokePath, borderPaint);

        // Optional soft inner rim for light mode separation against bright wallpapers
        if (!string.IsNullOrWhiteSpace(tokens.RimHex) && SKColor.TryParse(tokens.RimHex, out SKColor rimColor))
        {
            using var rimPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(0.75f, size * 0.008f),
                Color = rimColor
            };
            canvas.DrawPath(outerPath, rimPaint);
        }
    }

    public static void DrawEmptyFolderGlyph(
        SKCanvas canvas,
        int size,
        bool isDarkTheme,
        IconContainerThemeTokens? theme = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        IconContainerThemeTokens fallback = GetDefaultThemeTokens(isDarkTheme);
        string glyphHex = theme?.EmptyFolderGlyphHex ?? fallback.EmptyFolderGlyphHex;
        SKColor glyphColor = ParseColorOrDefault(glyphHex, ParseColorOrDefault(fallback.EmptyFolderGlyphHex, SKColors.SlateGray));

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

        using var fillPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = glyphColor
        };
        canvas.DrawPath(path, fillPaint);
    }

    public static void DrawTwoItemSideBySide(SKCanvas canvas, int size, IReadOnlyList<IconSourceItem> items)
    {
        float cell = size * 0.35f;
        float gap = size * 0.07f;
        float totalW = (cell * 2f) + gap;
        float startX = (size - totalW) * 0.5f;
        float topY = (size - cell) * 0.5f;

        DrawItemInRect(canvas, items[0], SKRect.Create(startX, topY, cell, cell));
        DrawItemInRect(canvas, items[1], SKRect.Create(startX + cell + gap, topY, cell, cell));
    }

    public static void DrawThreeItemTriangle(SKCanvas canvas, int size, IReadOnlyList<IconSourceItem> items)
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

    public static void DrawFourItemGrid(SKCanvas canvas, int size, IReadOnlyList<IconSourceItem> items)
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

    public static SKRect CenteredSquare(int size, float fraction)
    {
        float side = size * fraction;
        float offset = (size - side) * 0.5f;
        return SKRect.Create(offset, offset, side, side);
    }

    public static void DrawItemInRect(SKCanvas canvas, IconSourceItem item, SKRect targetRect)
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

    private static SKPath BuildContainerPath(SKRect rect, IconContainerShape shape, float radius)
    {
        var path = new SKPath();
        switch (shape)
        {
            case IconContainerShape.Circle:
                path.AddOval(rect);
                break;

            case IconContainerShape.Hexagon:
                float cx = rect.MidX;
                float cy = rect.MidY;
                float rx = rect.Width * 0.5f;
                float ry = rect.Height * 0.5f;
                for (int i = 0; i < 6; i++)
                {
                    float angle = ((60f * i) - 30f) * (MathF.PI / 180f);
                    float x = cx + (rx * MathF.Cos(angle));
                    float y = cy + (ry * MathF.Sin(angle));
                    if (i == 0)
                    {
                        path.MoveTo(x, y);
                    }
                    else
                    {
                        path.LineTo(x, y);
                    }
                }
                path.Close();
                break;

            case IconContainerShape.Squircle:
            case IconContainerShape.RoundedSquare:
            default:
                using (var roundRect = new SKRoundRect(rect, radius, radius))
                {
                    path.AddRoundRect(roundRect);
                }
                break;
        }

        return path;
    }

    private static SKColor ParseColorOrDefault(string? hex, SKColor fallback) =>
        !string.IsNullOrWhiteSpace(hex) && SKColor.TryParse(hex, out SKColor parsed)
            ? parsed
            : fallback;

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
