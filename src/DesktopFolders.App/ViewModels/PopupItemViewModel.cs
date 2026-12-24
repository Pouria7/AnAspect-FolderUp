using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DesktopFolders.App.ViewModels;

/// <summary>
/// ViewModel representing a single item tile inside the popup overlay.
/// Disposes its native icon bitmap cleanly when the popup closes or reloads.
/// </summary>
public sealed partial class PopupItemViewModel : ObservableObject, IDisposable
{
    public PopupItemViewModel(string fullPath, string displayName, bool isDirectory)
    {
        FullPath = fullPath;
        DisplayName = displayName;
        IsDirectory = isDirectory;
    }

    public string FullPath { get; }
    public string DisplayName { get; }
    public bool IsDirectory { get; }

    [ObservableProperty]
    private Bitmap? _iconBitmap;

    public void Dispose()
    {
        Bitmap? existing = IconBitmap;
        IconBitmap = null;
        existing?.Dispose();
    }
}
