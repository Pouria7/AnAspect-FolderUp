using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FolderUp.App.ViewModels;
using FolderUp.Core.Popup;
using FolderUp.Core.Storage;
using FolderUp.Win32.Services;

namespace FolderUp.App.Views;

public partial class MainWindow : Window
{
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        IntPtr hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        string? exePath = Environment.ProcessPath;
        if (hwnd != IntPtr.Zero && !string.IsNullOrWhiteSpace(exePath))
        {
            TaskbarPinHelper.ApplyWindowRelaunchProperties(
                hwnd,
                "AnAspect.FolderUp.Main",
                $"\"{exePath}\"",
                "AnAspect FolderUp",
                exePath);
        }
    }

    public void AllowCloseForShutdown()
    {
        _allowClose = true;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private async void OnConvertAnyFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || vm.ConvertFolderHandler is null)
        {
            return;
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose a folder to turn into a dynamic desktop folder",
            AllowMultiple = false
        });

        string? selectedPath = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            await vm.ConvertFolderHandler(selectedPath);
        }
    }

    private async void OnPreviewDesktopClick(object? sender, RoutedEventArgs e)
    {
        if (Application.Current is App app && DataContext is MainWindowViewModel vm)
        {
            string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            await app.PreviewFolderPopupAsync(desktopPath, vm.SelectedIconSize);
        }
    }

    private void OnOpenPluginsFolderClick(object? sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(AppPaths.PluginsDirectory);
        ShellItemLauncher.OpenFolderInExplorer(AppPaths.PluginsDirectory);
    }

    private async void OnCopyDonationAddressClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: DonationOptionViewModel option })
        {
            return;
        }

        if (Clipboard is not null)
        {
            await Clipboard.SetTextAsync(option.Address);
            await option.MarkCopiedAsync();
        }
    }

    private void OnNewTaskbarGroupKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is MainWindowViewModel vm)
        {
            vm.CreateTaskbarGroupCommand.Execute(null);
            e.Handled = true;
        }
    }

    private async void OnBrowseFileForTaskbarGroupClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm ||
            vm.SelectedTaskbarGroup is null ||
            vm.AddCustomPathToGroupHandler is null)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Add app or file to '{vm.SelectedTaskbarGroup.Name}'",
            AllowMultiple = true
        });

        foreach (IStorageFile file in files)
        {
            string? localPath = file.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(localPath))
            {
                await vm.AddCustomPathToGroupHandler(vm.SelectedTaskbarGroup.Id, localPath);
            }
        }
    }

    private async void OnBrowseFolderForTaskbarGroupClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm ||
            vm.SelectedTaskbarGroup is null ||
            vm.AddCustomPathToGroupHandler is null)
        {
            return;
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = $"Add folder shortcut to '{vm.SelectedTaskbarGroup.Name}'",
            AllowMultiple = false
        });

        string? localPath = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(localPath))
        {
            await vm.AddCustomPathToGroupHandler(vm.SelectedTaskbarGroup.Id, localPath);
        }
    }
}
