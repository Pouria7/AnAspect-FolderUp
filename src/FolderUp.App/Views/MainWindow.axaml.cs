using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FolderUp.App.ViewModels;
using FolderUp.Core.Popup;
using FolderUp.Core.Storage;

namespace FolderUp.App.Views;

public partial class MainWindow : Window
{
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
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
}
