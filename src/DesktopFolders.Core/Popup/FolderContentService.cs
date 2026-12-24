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
        int maxVisibleItems)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        if (!Directory.Exists(folderPath))
        {
            return new FolderContentSnapshot(folderId, displayName, folderPath, 0, [], false);
        }

        int limit = Math.Max(1, maxVisibleItems);
        var entries = new List<PopupItemInfo>();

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
            entries.Add(new PopupItemInfo(path, displayLabel, isDirectory));
        }

        entries.Sort(static (a, b) =>
        {
            int dirCmp = b.IsDirectory.CompareTo(a.IsDirectory);
            return dirCmp != 0
                ? dirCmp
                : StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
        });

        int totalCount = entries.Count;
        List<PopupItemInfo> visible = totalCount > limit ? entries.GetRange(0, limit) : entries;
        return new FolderContentSnapshot(
            folderId,
            displayName,
            folderPath,
            totalCount,
            visible,
            HasOverflow: totalCount > visible.Count);
    }

    private static bool IsShortcutExtension(string fileName)
    {
        string ext = Path.GetExtension(fileName);
        return string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase);
    }
}
