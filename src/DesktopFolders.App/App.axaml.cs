using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using DesktopFolders.Abstractions.Theming;
using DesktopFolders.App.Services;
using DesktopFolders.App.ViewModels;
using DesktopFolders.App.Views;
using DesktopFolders.Core.Icons;
using DesktopFolders.Core.Ipc;
using DesktopFolders.Core.Models;
using DesktopFolders.Core.Plugins;
using DesktopFolders.Core.Popup;
using DesktopFolders.Core.Services;
using DesktopFolders.Core.Storage;
using DesktopFolders.Core.Watchers;
using DesktopFolders.Win32.Services;

namespace DesktopFolders.App;

public partial class App : Application
{
    private readonly ConfigStore _configStore = new();
    private readonly MainWindowViewModel _mainViewModel = new();
    private readonly FolderContentService _folderContentService = new();
    private readonly DefaultFluentThemeProvider _defaultThemeProvider = new();
    private readonly FileDropService _fileDropService = new();
    private readonly FolderWatcherManager _folderWatchers = new();
    private readonly ShortcutWatcherService _shortcutWatcher = new();

    private ShellIconExtractor? _iconExtractor;
    private ManagedFolderService? _managedFolderService;
    private PluginRegistry _pluginRegistry = PluginRegistry.Empty;
    private PopupOverlayWindow? _popupWindow;
    private NamedPipeIpcServer? _ipcServer;
    private TrayIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private bool _isShuttingDown;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.ShutdownRequested += OnShutdownRequested;

            InitializeHostServices(desktop);
            InitializeTrayIcon(desktop);
            HandleInitialLaunchArgs();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void InitializeHostServices(IClassicDesktopStyleApplicationLifetime desktop)
    {
        AppPaths.EnsureDirectoriesExist();
        _mainViewModel.ConfigPath = _configStore.ConfigFilePath;

        var visibilityService = new FolderVisibilityService();
        var shortcutService = new ShellShortcutService();
        _iconExtractor = new ShellIconExtractor();
        var notificationService = new ShellNotificationService();
        var dynamicIconService = new DynamicIconService(_iconExtractor, shortcutService, notificationService);
        _managedFolderService = new ManagedFolderService(
            _configStore,
            visibilityService,
            shortcutService,
            dynamicIconService,
            notificationService);
        _managedFolderService.ShortcutIntentionallyDeleted += (_, path) =>
            _shortcutWatcher.SuppressPathBriefly(path);

        _folderWatchers.FolderContentChanged += (_, folderId) =>
            _ = HandleWatchedFolderChangedAsync(folderId);
        _shortcutWatcher.ManagedShortcutRemoved += (_, folderId) =>
            _ = HandleManagedShortcutRemovedAsync(folderId);

        _pluginRegistry = PluginLoader.LoadFromDirectory(AppPaths.PluginsDirectory);
        _mainViewModel.LoadedPluginCount = _pluginRegistry.TotalExtensionCount;

        foreach (string error in _pluginRegistry.LoadErrors)
        {
            _mainViewModel.RecordInfo(error);
        }

        // Pre-warm reusable popup overlay window for instant opens.
        _popupWindow = new PopupOverlayWindow();

        _ = LoadConfigSummaryAsync();

        _ipcServer = new NamedPipeIpcServer(IpcConstants.PipeName);
        _ipcServer.MessageReceived += (_, message) =>
        {
            Dispatcher.UIThread.Post(() => HandleIpcMessage(message));
        };
        _ipcServer.Start();
        _mainViewModel.RecordInfo($"Listening on Named Pipe '{_ipcServer.PipeName}'");
    }

    private async Task LoadConfigSummaryAsync()
    {
        try
        {
            if (_managedFolderService is not null)
            {
                IReadOnlyList<ManagedFolder> orphaned = await _managedFolderService.ReconcileOrphanedFoldersAsync();
                foreach (ManagedFolder folder in orphaned)
                {
                    Dispatcher.UIThread.Post(() =>
                        _mainViewModel.RecordInfo(
                            $"ORPHANED — Shortcut missing for '{folder.DisplayName}'. Original folder is still hidden at '{folder.OriginalFolderPath}'."));
                }
            }

            var config = await _configStore.LoadAsync();
            SyncWatchers(config.Folders);

            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.ManagedFolderCount = config.Folders.Count;
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.RecordInfo($"Failed to load config: {ex.Message}");
            });
        }
    }

    private void SyncWatchers(IReadOnlyList<ManagedFolder> folders)
    {
        _folderWatchers.SyncWatchers(folders);
        _shortcutWatcher.SyncWatchers(folders);
    }

    private async Task HandleWatchedFolderChangedAsync(string folderId)
    {
        if (_managedFolderService is null || _isShuttingDown)
        {
            return;
        }

        try
        {
            var config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            bool updated = await _managedFolderService.RefreshFolderIconAsync(
                folderId,
                _pluginRegistry.IconRenderers,
                isDark);

            if (updated)
            {
                Dispatcher.UIThread.Post(() =>
                    _mainViewModel.RecordInfo($"Refreshed dynamic icon for folder '{folderId}'."));
            }
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Icon refresh failed for '{folderId}': {ex.Message}"));
        }
    }

    private async Task HandleManagedShortcutRemovedAsync(string folderId)
    {
        if (_managedFolderService is null || _isShuttingDown)
        {
            return;
        }

        try
        {
            bool marked = await _managedFolderService.MarkFolderOrphanedAsync(folderId);
            if (!marked)
            {
                return;
            }

            var config = await _configStore.LoadAsync();
            SyncWatchers(config.Folders);

            ManagedFolder? folder = config.Folders.FirstOrDefault(
                f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));
            string name = folder?.DisplayName ?? folderId;

            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Shortcut removed for '{name}' — original folder kept hidden (Orphaned)";
                _mainViewModel.RecordInfo(
                    $"ORPHANED — Shortcut removed for '{name}'. Original folder preserved at '{folder?.OriginalFolderPath}'.");
                if (_trayIcon is not null)
                {
                    _trayIcon.ToolTipText = $"AnAspect FolderUp — '{name}' shortcut removed (orphaned)";
                }
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Orphan handling failed for '{folderId}': {ex.Message}"));
        }
    }

    private async Task HandleMoveFilesAsync(string? folderId, IReadOnlyList<string>? droppedPaths)
    {
        if (string.IsNullOrWhiteSpace(folderId) || droppedPaths is null || droppedPaths.Count == 0)
        {
            return;
        }

        var config = await _configStore.LoadAsync();
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"MoveFiles failed: unknown folder '{folderId}'."));
            return;
        }

        FileDropResult result = await Task.Run(() =>
            _fileDropService.MoveItems(folder.OriginalFolderPath, droppedPaths));

        if (result.MovedCount > 0 && _managedFolderService is not null)
        {
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            await _managedFolderService.RefreshFolderIconAsync(folder.Id, _pluginRegistry.IconRenderers, isDark);
        }

        Dispatcher.UIThread.Post(() =>
        {
            _mainViewModel.StatusText =
                $"Moved {result.MovedCount} item(s) into '{folder.DisplayName}'" +
                (result.FailedCount > 0 ? $" ({result.FailedCount} failed)" : string.Empty);
            _mainViewModel.RecordInfo(_mainViewModel.StatusText);

            foreach (string err in result.Errors)
            {
                _mainViewModel.RecordInfo(err);
            }
        });
    }

    private void InitializeTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var openSettingsItem = new NativeMenuItem("Open Settings");
        openSettingsItem.Click += (_, _) => ShowMainWindow();

        var restoreAllItem = new NativeMenuItem("Restore All Folders");
        restoreAllItem.Click += (_, _) => HandleRestoreAll();

        var exitItem = new NativeMenuItem("Exit");
        exitItem.Click += (_, _) => ShutdownApp(desktop);

        var menu = new NativeMenu();
        menu.Items.Add(openSettingsItem);
        menu.Items.Add(restoreAllItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new TrayIcon
        {
            ToolTipText = "AnAspect FolderUp",
            Icon = TrayIconFactory.CreateDefaultIcon(),
            Menu = menu,
            IsVisible = true
        };
        _trayIcon.Clicked += (_, _) => ShowMainWindow();

        TrayIcon.SetIcons(this, [_trayIcon]);
    }

    private void HandleInitialLaunchArgs()
    {
        var launch = Program.InitialLaunchArgs;

        if (!launch.StartMinimized && launch.Command is null or IpcCommandType.ShowSettings)
        {
            ShowMainWindow();
            return;
        }

        if (launch.Command is IpcCommandType.OpenPopup or IpcCommandType.MoveFiles or IpcCommandType.RestoreAll)
        {
            var (x, y) = CursorService.GetCursorPosition();
            HandleIpcMessage(new IpcMessage(
                Command: launch.Command.Value,
                FolderId: launch.FolderId,
                CursorX: x,
                CursorY: y,
                DroppedPaths: launch.DroppedPaths.Count > 0 ? launch.DroppedPaths : null));
        }
    }

    private void HandleIpcMessage(IpcMessage message)
    {
        _mainViewModel.RecordIpcEvent(message);

        switch (message.Command)
        {
            case IpcCommandType.ShowSettings:
                ShowMainWindow();
                break;

            case IpcCommandType.RestoreAll:
                HandleRestoreAll();
                break;

            case IpcCommandType.OpenPopup:
                _ = OpenManagedFolderPopupAsync(message.FolderId, message.CursorX, message.CursorY);
                break;

            case IpcCommandType.MoveFiles:
                _ = HandleMoveFilesAsync(message.FolderId, message.DroppedPaths);
                break;

            case IpcCommandType.Ping:
                _mainViewModel.StatusText = "Ping received";
                break;
        }
    }

    public async Task PreviewFolderPopupAsync(string folderPath, PopupIconSize iconSize)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return;
        }

        var config = await _configStore.LoadAsync();
        var (cursorX, cursorY) = CursorService.GetCursorPosition();
        string title = new DirectoryInfo(folderPath).Name;

        Dispatcher.UIThread.Post(() =>
        {
            ShowPopupForDirectory(
                folderId: "preview",
                displayName: string.IsNullOrWhiteSpace(title) ? folderPath : title,
                folderPath: folderPath,
                settings: config.Settings,
                iconSizeOverride: iconSize,
                cursorX: cursorX,
                cursorY: cursorY);
            _mainViewModel.StatusText = $"Previewing popup for '{title}'";
        });
    }

    private async Task OpenManagedFolderPopupAsync(string? folderId, int cursorX, int cursorY)
    {
        if (string.IsNullOrWhiteSpace(folderId))
        {
            _mainViewModel.StatusText = "OpenPopup ignored: missing FolderId";
            return;
        }

        var config = await _configStore.LoadAsync();
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Folder '{folderId}' not found in config";
                _mainViewModel.RecordInfo($"OpenPopup failed: unknown folder '{folderId}'.");
            });
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            ShowPopupForDirectory(
                folder.Id,
                folder.DisplayName,
                folder.OriginalFolderPath,
                config.Settings,
                iconSizeOverride: null,
                cursorX: cursorX,
                cursorY: cursorY);
            _mainViewModel.StatusText = $"Opened popup for '{folder.DisplayName}'";
        });
    }

    private void ShowPopupForDirectory(
        string folderId,
        string displayName,
        string folderPath,
        AppSettings settings,
        PopupIconSize? iconSizeOverride,
        int cursorX,
        int cursorY)
    {
        if (_isShuttingDown || _iconExtractor is null)
        {
            return;
        }

        _popupWindow ??= new PopupOverlayWindow();
        FolderContentSnapshot snapshot = _folderContentService.LoadSnapshot(
            folderId,
            displayName,
            folderPath,
            settings.MaxVisibleItems);

        bool isDark = ResolveIsDarkMode(settings.ThemeMode);
        IPopupThemeProvider themeProvider = ResolveThemeProvider(settings.ThemeProviderId);
        PopupThemeTokens tokens = themeProvider.GetThemeTokens(isDark);

        _popupWindow.ShowForFolder(
            snapshot,
            iconSizeOverride ?? settings.PopupIconSize,
            tokens,
            cursorX,
            cursorY,
            _iconExtractor,
            _pluginRegistry.PopupActions);
    }

    private bool ResolveIsDarkMode(AppThemeMode themeMode) => themeMode switch
    {
        AppThemeMode.Dark => true,
        AppThemeMode.Light => false,
        _ => ActualThemeVariant == ThemeVariant.Dark
    };

    private IPopupThemeProvider ResolveThemeProvider(string providerId)
    {
        foreach (IPopupThemeProvider candidate in _pluginRegistry.ThemeProviders)
        {
            if (string.Equals(candidate.Id, providerId, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return _defaultThemeProvider;
    }

    private void HandleRestoreAll()
    {
        _ = RestoreAllFoldersAsync();
    }

    private async Task RestoreAllFoldersAsync()
    {
        if (_managedFolderService is null)
        {
            return;
        }

        try
        {
            int restored = await _managedFolderService.RestoreAllFoldersAsync();
            var config = await _configStore.LoadAsync();
            SyncWatchers(config.Folders);
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.ManagedFolderCount = config.Folders.Count;
                _mainViewModel.StatusText = restored > 0
                    ? $"Restored {restored} folder(s)"
                    : "No managed folders to restore";
                _mainViewModel.RecordInfo($"Restore All Folders completed ({restored} restored).");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Restore All failed";
                _mainViewModel.RecordInfo($"Restore All error: {ex.Message}");
            });
        }
    }

    private void ShowMainWindow()
    {
        if (_isShuttingDown)
        {
            return;
        }

        if (_mainWindow is null)
        {
            _mainWindow = new MainWindow
            {
                DataContext = _mainViewModel
            };
        }

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.Activate();
    }

    private void ShutdownApp(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _isShuttingDown = true;
        _popupWindow?.AllowCloseForShutdown();
        _popupWindow?.Close();
        _mainWindow?.AllowCloseForShutdown();
        _mainWindow?.Close();
        CleanupResources();
        desktop.Shutdown();
    }

    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        _isShuttingDown = true;
        _popupWindow?.AllowCloseForShutdown();
        _mainWindow?.AllowCloseForShutdown();
        CleanupResources();
    }

    private void CleanupResources()
    {
        if (_popupWindow is not null)
        {
            _popupWindow.AllowCloseForShutdown();
            _popupWindow.Close();
            _popupWindow = null;
        }

        if (_trayIcon is not null)
        {
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _folderWatchers.Dispose();
        _shortcutWatcher.Dispose();

        _ipcServer?.Dispose();
        _ipcServer = null;

        _configStore.Dispose();
    }
}
