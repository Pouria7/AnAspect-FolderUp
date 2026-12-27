using System.Security.Cryptography;
using FolderUp.Abstractions.Icons;
using FolderUp.Core.Icons;
using SkiaSharp;

namespace FolderUp.Tests;

public sealed class AdaptiveIconLayoutRendererTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Theory]
    [InlineData(256, true)]
    [InlineData(64, true)]
    [InlineData(48, false)]
    [InlineData(32, false)]
    public void Render_ProducesValidPngWithExpectedDimensions(int size, bool isDark)
    {
        var renderer = new AdaptiveIconLayoutRenderer();
        var items = CreateSampleItems(4);

        RenderedIconResult result = renderer.Render(new IconLayoutRequest(size, items, isDark));

        Assert.Equal(size, result.Width);
        Assert.Equal(size, result.Height);
        Assert.True(result.PngBytes.Length > PngSignature.Length);
        Assert.Equal(PngSignature, result.PngBytes.Take(PngSignature.Length));

        using var decoded = SKBitmap.Decode(result.PngBytes);
        Assert.NotNull(decoded);
        Assert.Equal(size, decoded.Width);
        Assert.Equal(size, decoded.Height);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Render_AdaptiveItemCounts_ProduceDistinctLayoutsAndHandleOverflow(bool isDark)
    {
        var renderer = new AdaptiveIconLayoutRenderer();
        var hashes = new Dictionary<int, string>();

        foreach (int count in new[] { 0, 1, 2, 3, 4, 6 })
        {
            var items = CreateSampleItems(count);
            RenderedIconResult result = renderer.Render(new IconLayoutRequest(128, items, isDark));
            string hash = Convert.ToHexStringLower(SHA256.HashData(result.PngBytes));
            hashes[count] = hash;
        }

        // 0, 1, 2, 3, and 4 items must each produce a distinct visual layout.
        var distinctCore = new[] { hashes[0], hashes[1], hashes[2], hashes[3], hashes[4] }.Distinct().Count();
        Assert.Equal(5, distinctCore);

        // 4 and 6 items both render the first 4 items in a 2x2 grid.
        Assert.Equal(hashes[4], hashes[6]);
    }

    [Fact]
    public void Render_WithCustomContainerThemeShapesAndColors_ProducesDistinctValidPngs()
    {
        var renderer = new AdaptiveIconLayoutRenderer();
        var items = CreateSampleItems(2);

        IconContainerThemeTokens[] themes =
        [
            IconContainerPainter.GetDefaultThemeTokens(true),
            new(
                Shape: IconContainerShape.Circle,
                TopGradientHex: "#FF2A1F3D",
                BottomGradientHex: "#FF110D1B",
                BorderHex: "#66C4B5FD",
                RimHex: null,
                EmptyFolderGlyphHex: "#FFC4B5FD"),
            new(
                Shape: IconContainerShape.Hexagon,
                TopGradientHex: "#FF183A37",
                BottomGradientHex: "#FF0E2120",
                BorderHex: "#775EEAD4",
                RimHex: "#4414B8A6",
                EmptyFolderGlyphHex: "#FF5EEAD4")
        ];

        var hashes = new HashSet<string>();
        foreach (IconContainerThemeTokens theme in themes)
        {
            RenderedIconResult result = renderer.Render(new IconLayoutRequest(128, items, IsDarkTheme: true, ContainerTheme: theme));
            Assert.Equal(128, result.Width);
            Assert.Equal(128, result.Height);
            Assert.Equal(PngSignature, result.PngBytes.Take(PngSignature.Length));
            hashes.Add(Convert.ToHexStringLower(SHA256.HashData(result.PngBytes)));
        }

        Assert.Equal(3, hashes.Count);
    }

    private static List<IconSourceItem> CreateSampleItems(int count)
    {
        SKColor[] palette =
        [
            new(96, 185, 255),
            new(255, 196, 72),
            new(112, 224, 152),
            new(235, 118, 134),
            new(178, 148, 255),
            new(255, 142, 92)
        ];

        var items = new List<IconSourceItem>(count);
        for (int i = 0; i < count; i++)
        {
            byte[] png = CreateSolidSquarePng(64, palette[i % palette.Length]);
            items.Add(new IconSourceItem($@"C:\mock\item{i}.png", $"item{i}.png", png, 64, 64));
        }

        return items;
    }

    private static byte[] CreateSolidSquarePng(int size, SKColor color)
    {
        var info = new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(color);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
