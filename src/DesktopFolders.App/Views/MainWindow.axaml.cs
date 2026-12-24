using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DesktopFolders.App.ViewModels;

namespace DesktopFolders.App.Views;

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

    private async void OnPreviewDesktopClick(object? sender, RoutedEventArgs e)
    {
        if (Application.Current is App app && DataContext is MainWindowViewModel vm)
        {
            string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            await app.PreviewFolderPopupAsync(desktopPath, vm.PreviewIconSize);
        }
    }

    private async void OnPreviewFolderClick(object? sender, RoutedEventArgs e)
    {
        if (Application.Current is not App app || DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose a folder to preview as a dynamic popup",
            AllowMultiple = false
        });

        string? selectedPath = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            await app.PreviewFolderPopupAsync(selectedPath, vm.PreviewIconSize);
        }
    }
}
