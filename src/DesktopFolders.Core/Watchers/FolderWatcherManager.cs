using DesktopFolders.Core.Models;

namespace DesktopFolders.Core.Watchers;

/// <summary>
/// Manages debounced <see cref="FileSystemWatcher"/> instances for active managed folders
/// so rapid content changes coalesce into a single dynamic icon refresh.
/// </summary>
public sealed class FolderWatcherManager : IDisposable
{
    private static readonly HashSet<string> IgnoredFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "desktop.ini",
        "Thumbs.db"
    };

    private readonly TimeSpan _debounceInterval;
    private readonly object _gate = new();
    private readonly Dictionary<string, WatchEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public FolderWatcherManager(TimeSpan? debounceInterval = null)
    {
        _debounceInterval = debounceInterval ?? TimeSpan.FromMilliseconds(400);
    }

    public event EventHandler<string>? FolderContentChanged;

    public void SyncWatchers(IReadOnlyList<ManagedFolder> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var activeById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ManagedFolder folder in folders)
            {
                if (folder.Status == ManagedFolderStatus.Active &&
                    !string.IsNullOrWhiteSpace(folder.Id) &&
                    !string.IsNullOrWhiteSpace(folder.OriginalFolderPath) &&
                    Directory.Exists(folder.OriginalFolderPath))
                {
                    activeById[folder.Id] = Path.GetFullPath(folder.OriginalFolderPath);
                }
            }

            // Remove stale watchers.
            foreach (string existingId in _entries.Keys.ToList())
            {
                if (!activeById.TryGetValue(existingId, out string? desiredPath) ||
                    !string.Equals(_entries[existingId].FolderPath, desiredPath, StringComparison.OrdinalIgnoreCase))
                {
                    _entries[existingId].Dispose();
                    _entries.Remove(existingId);
                }
            }

            // Add missing watchers.
            foreach (var (folderId, folderPath) in activeById)
            {
                if (_entries.ContainsKey(folderId))
                {
                    continue;
                }

                try
                {
                    var watcher = new FileSystemWatcher(folderPath)
                    {
                        IncludeSubdirectories = false,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                        EnableRaisingEvents = true
                    };

                    string capturedId = folderId;
                    watcher.Created += (_, e) => OnFolderEvent(capturedId, e.Name);
                    watcher.Deleted += (_, e) => OnFolderEvent(capturedId, e.Name);
                    watcher.Changed += (_, e) => OnFolderEvent(capturedId, e.Name);
                    watcher.Renamed += (_, e) =>
                    {
                        if (!ShouldIgnore(e.Name) || !ShouldIgnore(e.OldName))
                        {
                            ScheduleDebounce(capturedId);
                        }
                    };

                    _entries[folderId] = new WatchEntry(folderPath, watcher);
                }
                catch
                {
                    // Skip unreadable/transient directories safely.
                }
            }
        }
    }

    private void OnFolderEvent(string folderId, string? name)
    {
        if (ShouldIgnore(name))
        {
            return;
        }

        ScheduleDebounce(folderId);
    }

    private void ScheduleDebounce(string folderId)
    {
        lock (_gate)
        {
            if (_disposed || !_entries.TryGetValue(folderId, out WatchEntry? entry))
            {
                return;
            }

            entry.DebounceTimer?.Dispose();
            entry.DebounceTimer = new Timer(
                static state =>
                {
                    var (self, id) = ((FolderWatcherManager, string))state!;
                    self.RaiseFolderChanged(id);
                },
                (this, folderId),
                _debounceInterval,
                Timeout.InfiniteTimeSpan);
        }
    }

    private void RaiseFolderChanged(string folderId)
    {
        lock (_gate)
        {
            if (_disposed || !_entries.ContainsKey(folderId))
            {
                return;
            }
        }

        FolderContentChanged?.Invoke(this, folderId);
    }

    private static bool ShouldIgnore(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        return IgnoredFileNames.Contains(Path.GetFileName(name));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (WatchEntry entry in _entries.Values)
            {
                entry.Dispose();
            }

            _entries.Clear();
        }
    }

    private sealed class WatchEntry : IDisposable
    {
        public WatchEntry(string folderPath, FileSystemWatcher watcher)
        {
            FolderPath = folderPath;
            Watcher = watcher;
        }

        public string FolderPath { get; }
        public FileSystemWatcher Watcher { get; }
        public Timer? DebounceTimer { get; set; }

        public void Dispose()
        {
            DebounceTimer?.Dispose();
            DebounceTimer = null;
            Watcher.EnableRaisingEvents = false;
            Watcher.Dispose();
        }
    }
}
