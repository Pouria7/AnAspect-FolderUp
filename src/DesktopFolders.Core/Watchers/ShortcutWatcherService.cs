using DesktopFolders.Core.Models;

namespace DesktopFolders.Core.Watchers;

/// <summary>
/// Watches Desktop (and any shortcut parent directory) for deleted or moved managed <c>.lnk</c> files
/// so hidden original folders can be safely flagged as <see cref="ManagedFolderStatus.Orphaned"/>.
/// </summary>
public sealed class ShortcutWatcherService : IDisposable
{
    private readonly TimeSpan _suppressionWindow = TimeSpan.FromSeconds(2);
    private readonly object _gate = new();
    private readonly Dictionary<string, string> _shortcutToFolderId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileSystemWatcher> _dirWatchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _suppressedUntil = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public event EventHandler<string>? ManagedShortcutRemoved;

    public void SuppressPathBriefly(string shortcutPath)
    {
        if (string.IsNullOrWhiteSpace(shortcutPath))
        {
            return;
        }

        lock (_gate)
        {
            _suppressedUntil[NormalizePath(shortcutPath)] = DateTimeOffset.UtcNow.Add(_suppressionWindow);
        }
    }

    public void SyncWatchers(IReadOnlyList<ManagedFolder> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _shortcutToFolderId.Clear();
            var requiredDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (ManagedFolder folder in folders)
            {
                if (folder.Status != ManagedFolderStatus.Active ||
                    string.IsNullOrWhiteSpace(folder.ShortcutPath) ||
                    string.IsNullOrWhiteSpace(folder.Id))
                {
                    continue;
                }

                string normalizedShortcut = NormalizePath(folder.ShortcutPath);
                _shortcutToFolderId[normalizedShortcut] = folder.Id;

                string? parentDir = Path.GetDirectoryName(normalizedShortcut);
                if (!string.IsNullOrEmpty(parentDir) && Directory.Exists(parentDir))
                {
                    requiredDirs.Add(parentDir);
                }
            }

            foreach (string existingDir in _dirWatchers.Keys.ToList())
            {
                if (!requiredDirs.Contains(existingDir))
                {
                    _dirWatchers[existingDir].EnableRaisingEvents = false;
                    _dirWatchers[existingDir].Dispose();
                    _dirWatchers.Remove(existingDir);
                }
            }

            foreach (string dir in requiredDirs)
            {
                if (_dirWatchers.ContainsKey(dir))
                {
                    continue;
                }

                try
                {
                    var watcher = new FileSystemWatcher(dir, "*.lnk")
                    {
                        IncludeSubdirectories = false,
                        NotifyFilter = NotifyFilters.FileName,
                        EnableRaisingEvents = true
                    };

                    watcher.Deleted += (_, e) => HandleShortcutRemoved(e.FullPath);
                    watcher.Renamed += (_, e) => HandleShortcutRemoved(e.OldFullPath);
                    _dirWatchers[dir] = watcher;
                }
                catch
                {
                    // Skip directories that cannot be watched.
                }
            }
        }
    }

    private void HandleShortcutRemoved(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return;
        }

        string normalized = NormalizePath(fullPath);
        string? folderId;

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            PruneExpiredSuppressions();

            if (_suppressedUntil.ContainsKey(normalized))
            {
                return;
            }

            if (!_shortcutToFolderId.TryGetValue(normalized, out folderId))
            {
                return;
            }

            _shortcutToFolderId.Remove(normalized);
        }

        ManagedShortcutRemoved?.Invoke(this, folderId);
    }

    private void PruneExpiredSuppressions()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach (string key in _suppressedUntil.Keys.ToList())
        {
            if (_suppressedUntil[key] <= now)
            {
                _suppressedUntil.Remove(key);
            }
        }
    }

    private static string NormalizePath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (FileSystemWatcher watcher in _dirWatchers.Values)
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }

            _dirWatchers.Clear();
            _shortcutToFolderId.Clear();
            _suppressedUntil.Clear();
        }
    }
}
