using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FolderUp.Abstractions.Icons;
using FolderUp.Core.Icons;
using FolderUp.Core.Ipc;
using FolderUp.Core.Models;
using FolderUp.Core.Services.Platform;
using FolderUp.Core.Storage;
using FolderUp.Plugins.SplitIcons;
using FolderUp.Plugins.Taskbar;

namespace FolderUp.App.ViewModels;

public sealed record IconLayoutOption(string Id, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed partial class MainWindowViewModel : ObservableObject
{
    private bool _suppressSettingsSave;
    private IReadOnlyList<InstalledAppInfo> _allInstalledApps = [];
    private readonly TaskbarPlugin _taskbarPlugin = new();
    private readonly SplitIconsPlugin _splitIconsPlugin = new();

    public MainWindowViewModel()
    {
        SetAvailableIconLayouts([new AdaptiveIconLayoutRenderer()]);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFoldersTab))]
    [NotifyPropertyChangedFor(nameof(IsOrphanedTab))]
    [NotifyPropertyChangedFor(nameof(IsSettingsTab))]
    [NotifyPropertyChangedFor(nameof(IsActivityTab))]
    [NotifyPropertyChangedFor(nameof(IsDonateTab))]
    [NotifyPropertyChangedFor(nameof(IsTaskbarTab))]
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
    private IconLayoutOption? _selectedIconLayout;

    [ObservableProperty]
    private int _maxVisibleItems = 12;

    [ObservableProperty]
    private bool _startWithWindows;

    [ObservableProperty]
    private bool _isTaskbarPluginEnabled = true;

    [ObservableProperty]
    private bool _isSplitIconsPluginEnabled;

    [ObservableProperty]
    private int _taskbarGroupCount;

    [ObservableProperty]
    private bool _hasTaskbarGroups;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedTaskbarGroup))]
    private TaskbarGroupItemViewModel? _selectedTaskbarGroup;

    [ObservableProperty]
    private string _newTaskbarGroupName = string.Empty;

    [ObservableProperty]
    private string _appSearchQuery = string.Empty;

    [ObservableProperty]
    private bool _isLoadingApps;

    [ObservableProperty]
    private string _installedAppsStatusText = "Loading installed apps...";

    public bool IsFoldersTab => SelectedNavIndex == 0;
    public bool IsOrphanedTab => SelectedNavIndex == 1;
    public bool IsSettingsTab => SelectedNavIndex == 2;
    public bool IsActivityTab => SelectedNavIndex == 3;
    public bool IsDonateTab => SelectedNavIndex == 4;
    public bool IsTaskbarTab => SelectedNavIndex == 5;
    public bool HasOrphanedFolders => OrphanedFolderCount > 0;
    public bool HasSelectedTaskbarGroup => SelectedTaskbarGroup is not null;

    public string TaskbarPluginName => _taskbarPlugin.Name;
    public string TaskbarPluginVersion => $"v{_taskbarPlugin.Version} · Built-in by {_taskbarPlugin.Author}";
    public string TaskbarPluginNavTitle => _taskbarPlugin.NavTitle;
    public string TaskbarPluginIconPath => _taskbarPlugin.IconPathData;

    public string SplitIconsPluginName => _splitIconsPlugin.Name;
    public string SplitIconsPluginVersion => $"v{_splitIconsPlugin.Version} · Built-in by {_splitIconsPlugin.Author}";
    public string SplitIconsPluginDescription => _splitIconsPlugin.Description;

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

    public ObservableCollection<IconLayoutOption> AvailableIconLayouts { get; } = [];

    public ObservableCollection<ManagedFolderItemViewModel> ActiveFolders { get; } = [];
    public ObservableCollection<ManagedFolderItemViewModel> OrphanedFolders { get; } = [];
    public ObservableCollection<DesktopCandidateViewModel> DesktopCandidates { get; } = [];
    public ObservableCollection<TaskbarGroupItemViewModel> TaskbarGroups { get; } = [];
    public ObservableCollection<InstalledAppInfo> FilteredInstalledApps { get; } = [];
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

    // Taskbar Groups plugin handlers
    public Func<string, Task>? CreateTaskbarGroupHandler { get; set; }
    public Func<string, Task>? DeleteTaskbarGroupHandler { get; set; }
    public Func<string, InstalledAppInfo, Task>? AddInstalledAppToGroupHandler { get; set; }
    public Func<string, string, Task>? AddCustomPathToGroupHandler { get; set; }
    public Func<string, string, Task>? RemoveTaskbarItemHandler { get; set; }
    public Func<string, Task>? PinTaskbarGroupHandler { get; set; }
    public Func<string, Task>? PreviewTaskbarGroupHandler { get; set; }
    public Func<string, Task>? RefreshTaskbarGroupIconHandler { get; set; }
    public Func<bool, Task<IReadOnlyList<InstalledAppInfo>>>? LoadInstalledAppsHandler { get; set; }

    public void SetAvailableIconLayouts(IReadOnlyList<IIconLayoutRenderer> renderers)
    {
        ArgumentNullException.ThrowIfNull(renderers);

        string? previousId = SelectedIconLayout?.Id;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        _suppressSettingsSave = true;
        try
        {
            AvailableIconLayouts.Clear();
            foreach (IIconLayoutRenderer renderer in renderers)
            {
                if (renderer is null || string.IsNullOrWhiteSpace(renderer.Id) || !seen.Add(renderer.Id))
                {
                    continue;
                }

                AvailableIconLayouts.Add(new IconLayoutOption(renderer.Id, renderer.DisplayName));
            }

            SelectedIconLayout = previousId is not null
                ? AvailableIconLayouts.FirstOrDefault(o => string.Equals(o.Id, previousId, StringComparison.OrdinalIgnoreCase))
                  ?? AvailableIconLayouts.FirstOrDefault()
                : AvailableIconLayouts.FirstOrDefault();
        }
        finally
        {
            _suppressSettingsSave = false;
        }
    }

    public void LoadFromConfig(AppConfig config, bool isStartupEnabled)
    {
        ArgumentNullException.ThrowIfNull(config);

        _suppressSettingsSave = true;
        try
        {
            SelectedThemeMode = config.Settings.ThemeMode;
            SelectedIconSize = config.Settings.PopupIconSize;
            SelectedIconLayout = AvailableIconLayouts.FirstOrDefault(
                o => string.Equals(o.Id, config.Settings.IconLayoutRendererId, StringComparison.OrdinalIgnoreCase))
                ?? AvailableIconLayouts.FirstOrDefault();
            MaxVisibleItems = Math.Clamp(config.Settings.MaxVisibleItems, 4, 36);
            StartWithWindows = isStartupEnabled;
            IsTaskbarPluginEnabled = config.Settings.IsPluginEnabled(
                TaskbarPlugin.PluginId,
                _taskbarPlugin.EnabledByDefault);
            IsSplitIconsPluginEnabled = config.Settings.IsPluginEnabled(
                SplitIconsPlugin.PluginId,
                _splitIconsPlugin.EnabledByDefault);
        }
        finally
        {
            _suppressSettingsSave = false;
        }

        if (!IsTaskbarPluginEnabled && SelectedNavIndex == 5)
        {
            SelectedNavIndex = 0;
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

    public AppSettings BuildCurrentSettings()
    {
        var enabled = new List<string>();
        var disabled = new List<string>();

        if (IsTaskbarPluginEnabled)
        {
            enabled.Add(TaskbarPlugin.PluginId);
        }
        else
        {
            disabled.Add(TaskbarPlugin.PluginId);
        }

        if (IsSplitIconsPluginEnabled)
        {
            enabled.Add(SplitIconsPlugin.PluginId);
        }
        else
        {
            disabled.Add(SplitIconsPlugin.PluginId);
        }

        return new AppSettings
        {
            ThemeMode = SelectedThemeMode,
            PopupIconSize = SelectedIconSize,
            MaxVisibleItems = Math.Clamp(MaxVisibleItems, 4, 36),
            StartWithWindows = StartWithWindows,
            IconLayoutRendererId = SelectedIconLayout?.Id ?? AdaptiveIconLayoutRenderer.RendererId,
            EnabledPluginIds = enabled,
            DisabledPluginIds = disabled
        };
    }

    public void SetTaskbarGroups(IReadOnlyList<TaskbarGroupItemViewModel> groups, string? preferredSelectedId = null)
    {
        string? targetId = preferredSelectedId ?? SelectedTaskbarGroup?.Id;

        TaskbarGroups.Clear();
        foreach (TaskbarGroupItemViewModel group in groups)
        {
            TaskbarGroups.Add(group);
        }

        TaskbarGroupCount = TaskbarGroups.Count;
        HasTaskbarGroups = TaskbarGroups.Count > 0;

        SelectedTaskbarGroup = targetId is not null
            ? TaskbarGroups.FirstOrDefault(g => string.Equals(g.Id, targetId, StringComparison.OrdinalIgnoreCase))
              ?? TaskbarGroups.FirstOrDefault()
            : TaskbarGroups.FirstOrDefault();
    }

    public void ApplyInstalledAppsFilter()
    {
        string query = AppSearchQuery?.Trim() ?? string.Empty;
        IEnumerable<InstalledAppInfo> matches = string.IsNullOrWhiteSpace(query)
            ? _allInstalledApps
            : _allInstalledApps.Where(a =>
                a.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                a.Source.Contains(query, StringComparison.OrdinalIgnoreCase));

        var limited = matches.Take(120).ToList();
        FilteredInstalledApps.Clear();
        foreach (InstalledAppInfo app in limited)
        {
            FilteredInstalledApps.Add(app);
        }

        InstalledAppsStatusText = _allInstalledApps.Count == 0
            ? "No installed apps found."
            : string.IsNullOrWhiteSpace(query)
                ? $"Showing {limited.Count} of {_allInstalledApps.Count} installed apps & games"
                : $"{limited.Count} match(es) for \"{query}\"";
    }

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

    partial void OnSelectedIconLayoutChanged(IconLayoutOption? value)
    {
        if (!_suppressSettingsSave && value is not null && SaveSettingsHandler is not null)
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

    partial void OnIsTaskbarPluginEnabledChanged(bool value)
    {
        if (!value && SelectedNavIndex == 5)
        {
            SelectedNavIndex = 0;
        }

        if (!_suppressSettingsSave && SaveSettingsHandler is not null)
        {
            _ = SaveSettingsHandler(BuildCurrentSettings());
        }
    }

    partial void OnIsSplitIconsPluginEnabledChanged(bool value)
    {
        if (!_suppressSettingsSave && SaveSettingsHandler is not null)
        {
            _ = SaveSettingsHandler(BuildCurrentSettings());
        }
    }

    partial void OnSelectedNavIndexChanged(int value)
    {
        if (value == 5 && _allInstalledApps.Count == 0 && !IsLoadingApps)
        {
            _ = LoadInstalledAppsAsync(forceRefresh: false);
        }
    }

    partial void OnAppSearchQueryChanged(string value)
    {
        ApplyInstalledAppsFilter();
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

    [RelayCommand]
    private async Task CreateTaskbarGroupAsync()
    {
        string name = NewTaskbarGroupName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name) || CreateTaskbarGroupHandler is null)
        {
            return;
        }

        NewTaskbarGroupName = string.Empty;
        await CreateTaskbarGroupHandler(name);
    }

    [RelayCommand]
    private async Task DeleteTaskbarGroupAsync(TaskbarGroupItemViewModel? group)
    {
        if (group is not null && DeleteTaskbarGroupHandler is not null)
        {
            await DeleteTaskbarGroupHandler(group.Id);
        }
    }

    [RelayCommand]
    private async Task PinTaskbarGroupAsync(TaskbarGroupItemViewModel? group)
    {
        if (group is not null && PinTaskbarGroupHandler is not null)
        {
            await PinTaskbarGroupHandler(group.Id);
        }
    }

    [RelayCommand]
    private async Task PreviewTaskbarGroupAsync(TaskbarGroupItemViewModel? group)
    {
        if (group is not null && PreviewTaskbarGroupHandler is not null)
        {
            await PreviewTaskbarGroupHandler(group.Id);
        }
    }

    [RelayCommand]
    private async Task RefreshTaskbarGroupIconAsync(TaskbarGroupItemViewModel? group)
    {
        if (group is not null && RefreshTaskbarGroupIconHandler is not null)
        {
            await RefreshTaskbarGroupIconHandler(group.Id);
        }
    }

    [RelayCommand]
    private async Task AddInstalledAppToSelectedGroupAsync(InstalledAppInfo? app)
    {
        if (app is not null && SelectedTaskbarGroup is not null && AddInstalledAppToGroupHandler is not null)
        {
            await AddInstalledAppToGroupHandler(SelectedTaskbarGroup.Id, app);
        }
    }

    [RelayCommand]
    private async Task RemoveTaskbarItemAsync(TaskbarEntryViewModel? entry)
    {
        if (entry is not null && SelectedTaskbarGroup is not null && RemoveTaskbarItemHandler is not null)
        {
            await RemoveTaskbarItemHandler(SelectedTaskbarGroup.Id, entry.FullPath);
        }
    }

    [RelayCommand]
    private async Task RefreshInstalledAppsAsync()
    {
        await LoadInstalledAppsAsync(forceRefresh: true);
    }

    public async Task LoadInstalledAppsAsync(bool forceRefresh)
    {
        if (LoadInstalledAppsHandler is null)
        {
            return;
        }

        IsLoadingApps = true;
        InstalledAppsStatusText = "Scanning Start Menu & Windows Apps...";
        try
        {
            _allInstalledApps = await LoadInstalledAppsHandler(forceRefresh);
            ApplyInstalledAppsFilter();
        }
        catch (Exception ex)
        {
            InstalledAppsStatusText = $"Failed to load apps: {ex.Message}";
        }
        finally
        {
            IsLoadingApps = false;
        }
    }
}
