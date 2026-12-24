using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DesktopFolders.App.Services;
using DesktopFolders.App.ViewModels;
using DesktopFolders.App.Views;
using DesktopFolders.Core.Icons;
using DesktopFolders.Core.Ipc;
using DesktopFolders.Core.Plugins;
using DesktopFolders.Core.Services;
using DesktopFolders.Core.Storage;
using DesktopFolders.Win32.Services;

namespace DesktopFolders.App;

public partial class App : Application
{
    private readonly ConfigStore _configStore = new();
    private readonly MainWindowViewModel _mainViewModel = new();

    private ManagedFolderService? _managedFolderService;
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
        var iconExtractor = new ShellIconExtractor();
        var notificationService = new ShellNotificationService();
        var dynamicIconService = new DynamicIconService(iconExtractor, shortcutService, notificationService);
        _managedFolderService = new ManagedFolderService(
            _configStore,
            visibilityService,
            shortcutService,
            dynamicIconService,
            notificationService);

        PluginRegistry plugins = PluginLoader.LoadFromDirectory(AppPaths.PluginsDirectory);
        _mainViewModel.LoadedPluginCount = plugins.TotalExtensionCount;

        foreach (string error in plugins.LoadErrors)
        {
            _mainViewModel.RecordInfo(error);
        }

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
            var config = await _configStore.LoadAsync();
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
                _mainViewModel.StatusText = $"Popup requested for '{message.FolderId ?? "(none)"}' (Phase 3)";
                break;

            case IpcCommandType.MoveFiles:
                _mainViewModel.StatusText =
                    $"MoveFiles requested: {message.DroppedPaths?.Count ?? 0} item(s) → '{message.FolderId ?? "(none)"}' (Phase 4)";
                break;

            case IpcCommandType.Ping:
                _mainViewModel.StatusText = "Ping received";
                break;
        }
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
        _mainWindow?.AllowCloseForShutdown();
        _mainWindow?.Close();
        CleanupResources();
        desktop.Shutdown();
    }

    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        _isShuttingDown = true;
        _mainWindow?.AllowCloseForShutdown();
        CleanupResources();
    }

    private void CleanupResources()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _ipcServer?.Dispose();
        _ipcServer = null;

        _configStore.Dispose();
    }
}
