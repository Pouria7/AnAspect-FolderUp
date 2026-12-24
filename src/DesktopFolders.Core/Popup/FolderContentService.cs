namespace DesktopFolders.Core.Popup;

/// <summary>
/// Reads and sorts visible folder entries for popup display, enforcing overflow limits.
/// </summary>
public sealed class FolderContentService
{
    private static readonly HashSet<string> IgnoredFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "desktop.ini",
        "Thumbs.db"
    };

    public FolderContentSnapshot LoadSnapshot(
        string folderId,
        string displayName,
        string folderPath,
        int maxVisibleItems,
        IReadOnlyList<string>? customItemOrder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        if (!Directory.Exists(folderPath))
        {
            return new FolderContentSnapshot(folderId, displayName, folderPath, 0, [], false);
        }

        int limit = Math.Max(1, maxVisibleItems);
        var entries = new List<(PopupItemInfo Info, string RawName)>();

        foreach (string path in Directory.EnumerateFileSystemEntries(folderPath))
        {
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name) || IgnoredFileNames.Contains(name))
            {
                continue;
            }

            FileAttributes attrs;
            try
            {
                attrs = File.GetAttributes(path);
            }
            catch
            {
                continue;
            }

            if ((attrs & (FileAttributes.Hidden | FileAttributes.System)) != 0)
            {
                continue;
            }

            bool isDirectory = attrs.HasFlag(FileAttributes.Directory);
            string displayLabel = !isDirectory && IsShortcutExtension(name)
                ? Path.GetFileNameWithoutExtension(name)
                : name;
            entries.Add((new PopupItemInfo(path, displayLabel, isDirectory), name));
        }

        Dictionary<string, int>? rankMap = BuildRankMap(customItemOrder);

        entries.Sort((a, b) =>
        {
            if (rankMap is not null)
            {
                int rankA = rankMap.TryGetValue(a.RawName, out int ra) ? ra : int.MaxValue;
                int rankB = rankMap.TryGetValue(b.RawName, out int rb) ? rb : int.MaxValue;
                if (rankA != rankB)
                {
                    return rankA.CompareTo(rankB);
                }
            }

            int dirCmp = b.Info.IsDirectory.CompareTo(a.Info.IsDirectory);
            return dirCmp != 0
                ? dirCmp
                : StringComparer.OrdinalIgnoreCase.Compare(a.Info.DisplayName, b.Info.DisplayName);
        });

        int totalCount = entries.Count;
        var visible = entries.Take(limit).Select(e => e.Info).ToList();
        return new FolderContentSnapshot(
            folderId,
            displayName,
            folderPath,
            totalCount,
            visible,
            HasOverflow: totalCount > visible.Count);
    }

    private static Dictionary<string, int>? BuildRankMap(IReadOnlyList<string>? customItemOrder)
    {
        if (customItemOrder is null || customItemOrder.Count == 0)
        {
            return null;
        }

        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < customItemOrder.Count; i++)
        {
            string name = customItemOrder[i];
            if (!string.IsNullOrWhiteSpace(name))
            {
                map.TryAdd(name, i);
            }
        }

        return map.Count > 0 ? map : null;
    }

    private static bool IsShortcutExtension(string fileName)
    {
        string ext = Path.GetExtension(fileName);
        return string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase);
    }
}
