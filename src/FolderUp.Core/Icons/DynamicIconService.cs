using System.Security.Cryptography;
using FolderUp.Abstractions.Icons;
using FolderUp.Core.Models;
using FolderUp.Core.Services.Platform;
using FolderUp.Core.Storage;

namespace FolderUp.Core.Icons;

/// <summary>
/// Generates content-hashed multi-resolution <c>.ico</c> files, updates shortcut icon locations,
/// deletes stale icons, and notifies the Windows shell of the targeted item update.
/// </summary>
public sealed class DynamicIconService
{
    public static readonly int[] DefaultIconSizes = [256, 64, 48, 32];

    private static readonly HashSet<string> IgnoredFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "desktop.ini",
        "Thumbs.db"
    };

    private readonly IShellIconExtractor _iconExtractor;
    private readonly IShellShortcutService _shortcutService;
    private readonly IShellNotificationService _notificationService;
    private readonly IIconLayoutRenderer _defaultRenderer;
    private readonly string _iconsDirectory;

    public DynamicIconService(
        IShellIconExtractor iconExtractor,
        IShellShortcutService shortcutService,
        IShellNotificationService notificationService,
        IIconLayoutRenderer? defaultRenderer = null,
        string? iconsDirectory = null)
    {
        _iconExtractor = iconExtractor ?? throw new ArgumentNullException(nameof(iconExtractor));
        _shortcutService = shortcutService ?? throw new ArgumentNullException(nameof(shortcutService));
        _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
        _defaultRenderer = defaultRenderer ?? new AdaptiveIconLayoutRenderer();
        _iconsDirectory = string.IsNullOrWhiteSpace(iconsDirectory) ? AppPaths.IconsDirectory : iconsDirectory;
    }

    public bool RefreshIcon(
        ManagedFolder folder,
        AppSettings settings,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        bool isDarkTheme = true,
        bool forceRefresh = false,
        IReadOnlyList<IIconContainerThemeProvider>? containerThemeProviders = null,
        bool forceUniqueFileName = false)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(settings);

        List<IconSourceItem> sourceItems = CollectPreviewItems(folder.OriginalFolderPath, folder.CustomItemOrder);
        IIconLayoutRenderer renderer = ResolveRenderer(settings.IconLayoutRendererId, pluginRenderers);
        IconContainerThemeTokens? containerTheme = ResolveContainerTheme(
            settings.IconContainerThemeId,
            containerThemeProviders,
            isDarkTheme);

        var frames = new List<RenderedIconResult>(DefaultIconSizes.Length);
        foreach (int size in DefaultIconSizes)
        {
            var request = new IconLayoutRequest(size, sourceItems, isDarkTheme, containerTheme);
            frames.Add(renderer.Render(request));
        }

        byte[] icoBytes = IcoEncoder.Encode(frames);
        string hash = ComputeShortHash(icoBytes);
        string fileName = forceUniqueFileName
            ? $"{folder.Id}_{hash}_{Guid.NewGuid().ToString("N")[..6]}.ico"
            : $"{folder.Id}_{hash}.ico";
        string newIconPath = Path.Combine(_iconsDirectory, fileName);

        if (!forceRefresh &&
            string.Equals(folder.CurrentIconPath, newIconPath, StringComparison.OrdinalIgnoreCase) &&
            File.Exists(newIconPath))
        {
            return false;
        }

        Directory.CreateDirectory(_iconsDirectory);
        File.WriteAllBytes(newIconPath, icoBytes);

        string? previousIconPath = folder.CurrentIconPath;
        folder.CurrentIconPath = newIconPath;
        folder.LastIconUpdatedUtc = DateTimeOffset.UtcNow;

        if (!string.IsNullOrWhiteSpace(folder.ShortcutPath) && File.Exists(folder.ShortcutPath))
        {
            _shortcutService.UpdateShortcutIcon(folder.ShortcutPath, newIconPath, 0);
            _notificationService.NotifyItemUpdated(folder.ShortcutPath);
        }

        if (!string.IsNullOrWhiteSpace(previousIconPath) &&
            !string.Equals(previousIconPath, newIconPath, StringComparison.OrdinalIgnoreCase))
        {
            TryDeleteFile(previousIconPath);
        }

        return true;
    }

    private List<IconSourceItem> CollectPreviewItems(string folderPath, IReadOnlyList<string>? customItemOrder)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return [];
        }

        Dictionary<string, int>? rankMap = null;
        if (customItemOrder is not null && customItemOrder.Count > 0)
        {
            rankMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < customItemOrder.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(customItemOrder[i]))
                {
                    rankMap.TryAdd(customItemOrder[i], i);
                }
            }
        }

        var items = new List<IconSourceItem>(4);

        var entries = Directory.EnumerateFileSystemEntries(folderPath)
            .Where(IsVisiblePreviewEntry)
            .OrderBy(p =>
            {
                string name = Path.GetFileName(p);
                return rankMap is not null && rankMap.TryGetValue(name, out int rank) ? rank : int.MaxValue;
            })
            .ThenBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .Take(4);

        foreach (string entryPath in entries)
        {
            ExtractedIconBitmap? extracted = _iconExtractor.ExtractIcon(entryPath, 128);
            if (extracted is null)
            {
                continue;
            }

            byte[] pngBytes = BgraPngConverter.ToPngBytes(extracted);
            items.Add(new IconSourceItem(
                entryPath,
                Path.GetFileName(entryPath),
                pngBytes,
                extracted.Width,
                extracted.Height));
        }

        return items;
    }

    private static bool IsVisiblePreviewEntry(string path)
    {
        string name = Path.GetFileName(path);
        if (string.IsNullOrEmpty(name) || IgnoredFileNames.Contains(name))
        {
            return false;
        }

        try
        {
            FileAttributes attrs = File.GetAttributes(path);
            return (attrs & (FileAttributes.Hidden | FileAttributes.System)) == 0;
        }
        catch
        {
            return false;
        }
    }

    private IIconLayoutRenderer ResolveRenderer(string rendererId, IReadOnlyList<IIconLayoutRenderer>? pluginRenderers)
    {
        if (pluginRenderers is not null && !string.IsNullOrWhiteSpace(rendererId))
        {
            foreach (var candidate in pluginRenderers)
            {
                if (string.Equals(candidate.Id, rendererId, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
        }

        return _defaultRenderer;
    }

    private static IconContainerThemeTokens? ResolveContainerTheme(
        string themeId,
        IReadOnlyList<IIconContainerThemeProvider>? providers,
        bool isDarkTheme)
    {
        if (providers is not null && !string.IsNullOrWhiteSpace(themeId))
        {
            foreach (var candidate in providers)
            {
                if (string.Equals(candidate.Id, themeId, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate.GetThemeTokens(isDarkTheme);
                }
            }
        }

        return null;
    }

    private static string ComputeShortHash(byte[] data)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(data, hash);
        return Convert.ToHexStringLower(hash[..6]);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup errors if Explorer still holds a transient handle.
        }
    }
}
