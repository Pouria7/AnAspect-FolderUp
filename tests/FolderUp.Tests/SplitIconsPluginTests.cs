using System.Security.Cryptography;
using FolderUp.Abstractions.Icons;
using FolderUp.Core.Icons;
using FolderUp.Core.Models;
using FolderUp.Core.Services.Platform;
using FolderUp.Plugins.SplitIcons;
using SkiaSharp;

namespace FolderUp.Tests;

public sealed class SplitIconsPluginTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void PluginMetadata_IsDisabledByDefaultWithExpectedRenderers()
    {
        var plugin = new SplitIconsPlugin();

        Assert.Equal("anaspect.split-icons", plugin.Id);
        Assert.False(plugin.EnabledByDefault);
        Assert.Equal(2, plugin.GetLayoutRenderers().Count);
        Assert.Empty(plugin.GetContainerThemes());
    }

    [Fact]
    public void AppSettings_IsPluginEnabled_RespectsDefaultsAndOverrides()
    {
        var settings = new AppSettings();

        Assert.False(settings.IsPluginEnabled(SplitIconsPlugin.PluginId, enabledByDefault: false));
        Assert.True(settings.IsPluginEnabled("anaspect.taskbar-groups", enabledByDefault: true));

        settings.EnabledPluginIds.Add(SplitIconsPlugin.PluginId);
        Assert.True(settings.IsPluginEnabled(SplitIconsPlugin.PluginId, enabledByDefault: false));

        settings.DisabledPluginIds.Add(SplitIconsPlugin.PluginId);
        Assert.False(settings.IsPluginEnabled(SplitIconsPlugin.PluginId, enabledByDefault: false));
    }

    [Theory]
    [InlineData(SplitIconStyle.Vertical, 256, true)]
    [InlineData(SplitIconStyle.Vertical, 64, true)]
    [InlineData(SplitIconStyle.Vertical, 48, false)]
    [InlineData(SplitIconStyle.Vertical, 32, false)]
    [InlineData(SplitIconStyle.Diagonal, 256, true)]
    [InlineData(SplitIconStyle.Diagonal, 64, true)]
    [InlineData(SplitIconStyle.Diagonal, 48, false)]
    [InlineData(SplitIconStyle.Diagonal, 32, false)]
    public void Render_TwoAndThreeItems_ProduceValidPngAtAllSizes(SplitIconStyle style, int size, bool isDark)
    {
        var renderer = new SplitIconLayoutRenderer(style);

        foreach (int count in new[] { 2, 3 })
        {
            var items = CreateSampleItems(count);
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
    }

    [Fact]
    public void Render_TwoItems_VerticalAndDiagonalClipWithCenterGap()
    {
        var items = new List<IconSourceItem>
        {
            CreateSolidItem(@"C:\mock\red.png", "red.png", 64, new SKColor(220, 40, 40)),
            CreateSolidItem(@"C:\mock\blue.png", "blue.png", 64, new SKColor(40, 80, 220))
        };

        var vertical = new SplitIconLayoutRenderer(SplitIconStyle.Vertical);
        using (var decoded = SKBitmap.Decode(vertical.Render(new IconLayoutRequest(256, items, IsDarkTheme: true)).PngBytes))
        {
            Assert.NotNull(decoded);
            SKColor leftPixel = decoded.GetPixel(80, 128);
            SKColor rightPixel = decoded.GetPixel(176, 128);
            SKColor centerPixel = decoded.GetPixel(128, 128);

            Assert.True(leftPixel.Red > 190 && leftPixel.Blue < 70, $"Expected red left pixel, got {leftPixel}");
            Assert.True(rightPixel.Blue > 190 && rightPixel.Red < 70, $"Expected blue right pixel, got {rightPixel}");
            Assert.True(centerPixel.Red < 100 && centerPixel.Blue < 120, $"Expected gap at center, got {centerPixel}");
        }

        var diagonal = new SplitIconLayoutRenderer(SplitIconStyle.Diagonal);
        using (var decoded = SKBitmap.Decode(diagonal.Render(new IconLayoutRequest(256, items, IsDarkTheme: true)).PngBytes))
        {
            Assert.NotNull(decoded);
            SKColor upperLeft = decoded.GetPixel(80, 80);
            SKColor lowerRight = decoded.GetPixel(176, 176);
            SKColor centerPixel = decoded.GetPixel(128, 128);

            Assert.True(upperLeft.Red > 190 && upperLeft.Blue < 70, $"Expected red upper-left pixel, got {upperLeft}");
            Assert.True(lowerRight.Blue > 190 && lowerRight.Red < 70, $"Expected blue lower-right pixel, got {lowerRight}");
            Assert.True(centerPixel.Red < 100 && centerPixel.Blue < 120, $"Expected gap at center, got {centerPixel}");
        }
    }

    [Theory]
    [InlineData(SplitIconStyle.Vertical)]
    [InlineData(SplitIconStyle.Diagonal)]
    public void Render_ThreeItems_ClipsThreeParallelDiagonalStripsWithGaps(SplitIconStyle style)
    {
        var items = new List<IconSourceItem>
        {
            CreateSolidItem(@"C:\mock\red.png", "red.png", 64, new SKColor(220, 40, 40)),
            CreateSolidItem(@"C:\mock\green.png", "green.png", 64, new SKColor(40, 200, 80)),
            CreateSolidItem(@"C:\mock\blue.png", "blue.png", 64, new SKColor(40, 80, 220))
        };

        var renderer = new SplitIconLayoutRenderer(style);
        using var decoded = SKBitmap.Decode(renderer.Render(new IconLayoutRequest(256, items, IsDarkTheme: true)).PngBytes);
        Assert.NotNull(decoded);

        SKColor band0 = decoded.GetPixel(65, 65);
        SKColor gap1 = decoded.GetPixel(111, 111);
        SKColor band1 = decoded.GetPixel(128, 128);
        SKColor gap2 = decoded.GetPixel(145, 145);
        SKColor band2 = decoded.GetPixel(191, 191);

        Assert.True(band0.Red > 190 && band0.Green < 70 && band0.Blue < 70, $"Expected red band 0, got {band0}");
        Assert.True(gap1.Red < 100 && gap1.Green < 110 && gap1.Blue < 120, $"Expected container gap 1, got {gap1}");
        Assert.True(band1.Green > 170 && band1.Red < 70 && band1.Blue < 110, $"Expected green band 1, got {band1}");
        Assert.True(gap2.Red < 100 && gap2.Green < 110 && gap2.Blue < 120, $"Expected container gap 2, got {gap2}");
        Assert.True(band2.Blue > 190 && band2.Red < 70 && band2.Green < 110, $"Expected blue band 2, got {band2}");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void Render_ZeroOneAndFourItems_MatchDefaultAdaptive(int count)
    {
        var items = CreateSampleItems(count);
        var defaultRenderer = new AdaptiveIconLayoutRenderer();
        var verticalRenderer = new SplitIconLayoutRenderer(SplitIconStyle.Vertical);
        var diagonalRenderer = new SplitIconLayoutRenderer(SplitIconStyle.Diagonal);

        string expected = ComputeHash(defaultRenderer.Render(new IconLayoutRequest(128, items, IsDarkTheme: true)).PngBytes);
        string vertical = ComputeHash(verticalRenderer.Render(new IconLayoutRequest(128, items, IsDarkTheme: true)).PngBytes);
        string diagonal = ComputeHash(diagonalRenderer.Render(new IconLayoutRequest(128, items, IsDarkTheme: true)).PngBytes);

        Assert.Equal(expected, vertical);
        Assert.Equal(expected, diagonal);
    }

    [Fact]
    public void DynamicIconService_UsesSplitPluginWhenProvidedAndFallsBackWhenDisabled()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"folderup_split_plugin_{Guid.NewGuid():N}");
        string folderDir = Path.Combine(tempRoot, "folder");
        string iconsDir = Path.Combine(tempRoot, "icons");
        Directory.CreateDirectory(folderDir);
        Directory.CreateDirectory(iconsDir);

        try
        {
            File.WriteAllText(Path.Combine(folderDir, "a.txt"), "a");
            File.WriteAllText(Path.Combine(folderDir, "b.txt"), "b");

            var plugin = new SplitIconsPlugin();
            IReadOnlyList<IIconLayoutRenderer> pluginRenderers = plugin.GetLayoutRenderers();

            var iconService = new DynamicIconService(
                new FakeIconExtractor(),
                new FakeShortcutService(),
                new FakeNotificationService(),
                iconsDirectory: iconsDir);

            // Disabled (plugin renderers omitted) -> falls back to default-adaptive
            var defaultFolder = new ManagedFolder { Id = "f-default", DisplayName = "Pair", OriginalFolderPath = folderDir };
            iconService.RefreshIcon(defaultFolder, new AppSettings { IconLayoutRendererId = AdaptiveIconLayoutRenderer.RendererId }, pluginRenderers: null, isDarkTheme: true, forceRefresh: true);
            string defaultHash = ComputeHash(File.ReadAllBytes(defaultFolder.CurrentIconPath!));

            var fallbackFolder = new ManagedFolder { Id = "f-fallback", DisplayName = "Pair", OriginalFolderPath = folderDir };
            iconService.RefreshIcon(fallbackFolder, new AppSettings { IconLayoutRendererId = SplitIconLayoutRenderer.DiagonalRendererId }, pluginRenderers: null, isDarkTheme: true, forceRefresh: true);
            string fallbackHash = ComputeHash(File.ReadAllBytes(fallbackFolder.CurrentIconPath!));
            Assert.Equal(defaultHash, fallbackHash);

            // Enabled (plugin renderers passed) -> produces distinct vertical & diagonal ICOs
            var verticalFolder = new ManagedFolder { Id = "f-vert", DisplayName = "Pair", OriginalFolderPath = folderDir };
            iconService.RefreshIcon(verticalFolder, new AppSettings { IconLayoutRendererId = SplitIconLayoutRenderer.VerticalRendererId }, pluginRenderers: pluginRenderers, isDarkTheme: true, forceRefresh: true);
            string verticalHash = ComputeHash(File.ReadAllBytes(verticalFolder.CurrentIconPath!));

            var diagonalFolder = new ManagedFolder { Id = "f-diag", DisplayName = "Pair", OriginalFolderPath = folderDir };
            iconService.RefreshIcon(diagonalFolder, new AppSettings { IconLayoutRendererId = SplitIconLayoutRenderer.DiagonalRendererId }, pluginRenderers: pluginRenderers, isDarkTheme: true, forceRefresh: true);
            string diagonalHash = ComputeHash(File.ReadAllBytes(diagonalFolder.CurrentIconPath!));

            Assert.Equal(3, new HashSet<string> { defaultHash, verticalHash, diagonalHash }.Count);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    private static string ComputeHash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static IconSourceItem CreateSolidItem(string path, string name, int size, SKColor color) =>
        new(path, name, CreateSolidSquarePng(size, color), size, size);

    private static List<IconSourceItem> CreateSampleItems(int count)
    {
        SKColor[] palette =
        [
            new(96, 185, 255),
            new(255, 196, 72),
            new(112, 224, 152),
            new(235, 118, 134)
        ];

        var items = new List<IconSourceItem>(count);
        for (int i = 0; i < count; i++)
        {
            items.Add(new IconSourceItem($@"C:\mock\item{i}.png", $"item{i}.png", CreateSolidSquarePng(64, palette[i % palette.Length]), 64, 64));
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

    private sealed class FakeIconExtractor : IShellIconExtractor
    {
        public ExtractedIconBitmap ExtractIcon(string itemPath, int size)
        {
            int px = 16;
            byte[] bgra = new byte[px * px * 4];
            bool isFirst = Path.GetFileName(itemPath).StartsWith("a", StringComparison.OrdinalIgnoreCase);
            byte b = isFirst ? (byte)40 : (byte)220;
            byte g = 60;
            byte r = isFirst ? (byte)220 : (byte)40;
            for (int i = 0; i < bgra.Length; i += 4)
            {
                bgra[i] = b;
                bgra[i + 1] = g;
                bgra[i + 2] = r;
                bgra[i + 3] = 255;
            }

            return new ExtractedIconBitmap(bgra, px, px);
        }
    }

    private sealed class FakeShortcutService : IShellShortcutService
    {
        public void CreateOrUpdateShortcut(ShortcutDescriptor descriptor) { }
        public void UpdateShortcutIcon(string shortcutPath, string iconPath, int iconIndex = 0) { }
    }

    private sealed class FakeNotificationService : IShellNotificationService
    {
        public void NotifyItemUpdated(string path) { }
        public void SoftRefreshDesktopIconCache() { }
    }
}
