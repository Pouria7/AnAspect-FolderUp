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

    [ObservableProperty]
    private double _iconOpacity;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TileContentOpacity))]
    private bool _isBeingDragged;

    public double TileContentOpacity => IsBeingDragged ? 0.0 : 1.0;

    partial void OnIconBitmapChanged(Bitmap? value)
    {
        IconOpacity = value is null ? 0.0 : 1.0;
    }

    public void Dispose()
    {
        Bitmap? existing = IconBitmap;
        IconBitmap = null;
        IconOpacity = 0.0;
        existing?.Dispose();
    }
}
