using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FolderUp.Core.Ipc;
using FolderUp.Core.Models;
using FolderUp.Core.Storage;

namespace FolderUp.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private bool _suppressSettingsSave;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFoldersTab))]
    [NotifyPropertyChangedFor(nameof(IsOrphanedTab))]
    [NotifyPropertyChangedFor(nameof(IsSettingsTab))]
    [NotifyPropertyChangedFor(nameof(IsActivityTab))]
    [NotifyPropertyChangedFor(nameof(IsDonateTab))]
    private int _selectedNavIndex;

    [ObservableProperty]
    private string _statusText = "Tray host running";

    [ObservableProperty]
    private string _pipeName = IpcConstants.PipeName;

    [ObservableProperty]
    private string _configPath = AppPaths.ConfigFilePath;

    [ObservableProperty]
    private string _pluginsDirectory = AppPaths.PluginsDirectory;

    [ObservableProperty]
    private int _loadedPluginCount;

    [ObservableProperty]
    private int _managedFolderCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOrphanedFolders))]
    private int _orphanedFolderCount;

    [ObservableProperty]
    private bool _hasActiveFolders;

    [ObservableProperty]
    private bool _hasDesktopCandidates;

    [ObservableProperty]
    private string _lastScanSummary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScanButtonText))]
    private bool _isScanning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResetIconCacheButtonText))]
    private bool _isResettingIconCache;

    public string ScanButtonText => IsScanning ? "Scanning..." : "Scan Desktop";
    public string ResetIconCacheButtonText => IsResettingIconCache ? "Resetting..." : "Reset Icon Cache";

    [ObservableProperty]
    private AppThemeMode _selectedThemeMode = AppThemeMode.System;

    [ObservableProperty]
    private PopupIconSize _selectedIconSize = PopupIconSize.Medium;

    [ObservableProperty]
    private int _maxVisibleItems = 12;

    [ObservableProperty]
    private bool _startWithWindows;

    public bool IsFoldersTab => SelectedNavIndex == 0;
    public bool IsOrphanedTab => SelectedNavIndex == 1;
    public bool IsSettingsTab => SelectedNavIndex == 2;
    public bool IsActivityTab => SelectedNavIndex == 3;
    public bool IsDonateTab => SelectedNavIndex == 4;
    public bool HasOrphanedFolders => OrphanedFolderCount > 0;

    public IReadOnlyList<DonationOptionViewModel> DonationOptions { get; } =
    [
        new("Bitcoin", "BTC", "Native SegWit", "bc1qv82vc5tyrxtkqu6qyrfc9743u3wzxngk9f7nk9"),
        new("Ethereum", "ETH", "ERC-20", "0x165b5F7016a19079dc3DE36956157082A8D5284A"),
        new("Tether / BNB", "USDT", "BEP-20 (BSC) · ERC-20", "0x165b5F7016a19079dc3DE36956157082A8D5284A")
    ];

    public IReadOnlyList<AppThemeMode> AvailableThemeModes { get; } =
        [AppThemeMode.System, AppThemeMode.Light, AppThemeMode.Dark];

    public IReadOnlyList<PopupIconSize> AvailableIconSizes { get; } =
        [PopupIconSize.Small, PopupIconSize.Medium, PopupIconSize.Large];

    public ObservableCollection<ManagedFolderItemViewModel> ActiveFolders { get; } = [];
    public ObservableCollection<ManagedFolderItemViewModel> OrphanedFolders { get; } = [];
    public ObservableCollection<DesktopCandidateViewModel> DesktopCandidates { get; } = [];
    public ObservableCollection<string> IpcLogEntries { get; } = [];

    // Async action hooks wired by App.axaml.cs
    public Func<string, Task>? ConvertFolderHandler { get; set; }
    public Func<string, Task>? RefreshFolderIconHandler { get; set; }
    public Func<string, string, Task>? RenameFolderHandler { get; set; }
    public Func<string, Task>? RestoreFolderHandler { get; set; }
    public Func<string, Task>? RecreateShortcutHandler { get; set; }
    public Func<string, PopupIconSize, Task>? PreviewFolderHandler { get; set; }
    public Func<Task>? RestoreAllHandler { get; set; }
    public Func<AppSettings, Task>? SaveSettingsHandler { get; set; }
    public Func<bool, Task>? ToggleStartupHandler { get; set; }
    public Func<Task>? ScanDesktopHandler { get; set; }
    public Func<Task>? ResetIconCacheHandler { get; set; }

    public void LoadFromConfig(AppConfig config, bool isStartupEnabled)
    {
        ArgumentNullException.ThrowIfNull(config);

        _suppressSettingsSave = true;
        try
        {
            SelectedThemeMode = config.Settings.ThemeMode;
            SelectedIconSize = config.Settings.PopupIconSize;
            MaxVisibleItems = Math.Clamp(config.Settings.MaxVisibleItems, 4, 36);
            StartWithWindows = isStartupEnabled;
        }
        finally
        {
            _suppressSettingsSave = false;
        }

        ActiveFolders.Clear();
        OrphanedFolders.Clear();

        foreach (ManagedFolder folder in config.Folders.OrderBy(f => f.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            var item = new ManagedFolderItemViewModel(folder);
            if (item.IsOrphaned)
            {
                OrphanedFolders.Add(item);
            }
            else
            {
                ActiveFolders.Add(item);
            }
        }

        ManagedFolderCount = config.Folders.Count;
        OrphanedFolderCount = OrphanedFolders.Count;
        HasActiveFolders = ActiveFolders.Count > 0;
    }

    public void SetDesktopCandidates(IReadOnlyList<DesktopCandidateViewModel> candidates)
    {
        DesktopCandidates.Clear();
        foreach (DesktopCandidateViewModel candidate in candidates)
        {
            DesktopCandidates.Add(candidate);
        }

        HasDesktopCandidates = DesktopCandidates.Count > 0;
    }

    public AppSettings BuildCurrentSettings() => new()
    {
        ThemeMode = SelectedThemeMode,
        PopupIconSize = SelectedIconSize,
        MaxVisibleItems = Math.Clamp(MaxVisibleItems, 4, 36),
        StartWithWindows = StartWithWindows
    };

    public void RecordIpcEvent(IpcMessage message)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
        string details = message.Command switch
        {
            IpcCommandType.OpenPopup =>
                $"folder='{message.FolderId ?? "(none)"}' cursor=({message.CursorX}, {message.CursorY})",
            IpcCommandType.MoveFiles =>
                $"folder='{message.FolderId ?? "(none)"}' files={message.DroppedPaths?.Count ?? 0}",
            _ => $"cursor=({message.CursorX}, {message.CursorY})"
        };

        IpcLogEntries.Insert(0, $"[{timestamp}] {message.Command} — {details}");
        TrimLog();
    }

    public void RecordInfo(string text)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
        IpcLogEntries.Insert(0, $"[{timestamp}] INFO — {text}");
        TrimLog();
    }

    private void TrimLog()
    {
        const int maxEntries = 200;
        while (IpcLogEntries.Count > maxEntries)
        {
            IpcLogEntries.RemoveAt(IpcLogEntries.Count - 1);
        }
    }

    partial void OnSelectedThemeModeChanged(AppThemeMode value)
    {
        if (!_suppressSettingsSave && SaveSettingsHandler is not null)
        {
            _ = SaveSettingsHandler(BuildCurrentSettings());
        }
    }

    partial void OnSelectedIconSizeChanged(PopupIconSize value)
    {
        if (!_suppressSettingsSave && SaveSettingsHandler is not null)
        {
            _ = SaveSettingsHandler(BuildCurrentSettings());
        }
    }

    partial void OnMaxVisibleItemsChanged(int value)
    {
        if (!_suppressSettingsSave && SaveSettingsHandler is not null)
        {
            _ = SaveSettingsHandler(BuildCurrentSettings());
        }
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (!_suppressSettingsSave && ToggleStartupHandler is not null)
        {
            _ = ToggleStartupHandler(value);
        }
    }

    [RelayCommand]
    private void SelectTab(string indexText)
    {
        if (int.TryParse(indexText, out int idx))
        {
            SelectedNavIndex = idx;
        }
    }

    [RelayCommand]
    private void OpenOrphanedTab()
    {
        SelectedNavIndex = 1;
    }

    [RelayCommand]
    private void OpenDonateTab()
    {
        SelectedNavIndex = 4;
    }

    public void DisposeDonations()
    {
        foreach (DonationOptionViewModel option in DonationOptions)
        {
            option.Dispose();
        }
    }

    [RelayCommand]
    private async Task ScanDesktopAsync()
    {
        if (ScanDesktopHandler is not null)
        {
            await ScanDesktopHandler();
        }
    }

    [RelayCommand]
    private async Task ConvertCandidateAsync(DesktopCandidateViewModel? candidate)
    {
        if (candidate is not null && ConvertFolderHandler is not null)
        {
            await ConvertFolderHandler(candidate.FullPath);
        }
    }

    [RelayCommand]
    private async Task RefreshIconAsync(ManagedFolderItemViewModel? item)
    {
        if (item is not null && RefreshFolderIconHandler is not null)
        {
            await RefreshFolderIconHandler(item.Id);
        }
    }

    [RelayCommand]
    private async Task PreviewFolderAsync(ManagedFolderItemViewModel? item)
    {
        if (item is not null && PreviewFolderHandler is not null)
        {
            await PreviewFolderHandler(item.OriginalFolderPath, SelectedIconSize);
        }
    }

    [RelayCommand]
    private void BeginRename(ManagedFolderItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        item.EditableName = item.DisplayName;
        item.IsRenaming = true;
    }

    [RelayCommand]
    private void CancelRename(ManagedFolderItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        item.EditableName = item.DisplayName;
        item.IsRenaming = false;
    }

    [RelayCommand]
    private async Task CommitRenameAsync(ManagedFolderItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        string nextName = item.EditableName?.Trim() ?? string.Empty;
        item.IsRenaming = false;

        if (!string.IsNullOrWhiteSpace(nextName) &&
            !string.Equals(nextName, item.DisplayName, StringComparison.Ordinal) &&
            RenameFolderHandler is not null)
        {
            await RenameFolderHandler(item.Id, nextName);
        }
    }

    [RelayCommand]
    private async Task RestoreFolderAsync(ManagedFolderItemViewModel? item)
    {
        if (item is not null && RestoreFolderHandler is not null)
        {
            await RestoreFolderHandler(item.Id);
        }
    }

    [RelayCommand]
    private async Task RecreateShortcutAsync(ManagedFolderItemViewModel? item)
    {
        if (item is not null && RecreateShortcutHandler is not null)
        {
            await RecreateShortcutHandler(item.Id);
        }
    }

    [RelayCommand]
    private async Task ResetIconCacheAsync()
    {
        if (ResetIconCacheHandler is not null)
        {
            await ResetIconCacheHandler();
        }
    }

    [RelayCommand]
    private async Task RestoreAllAsync()
    {
        if (RestoreAllHandler is not null)
        {
            await RestoreAllHandler();
        }
    }

    [RelayCommand]
    private void ClearLog()
    {
        IpcLogEntries.Clear();
    }
}
