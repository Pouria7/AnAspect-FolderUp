using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using FolderUp.Plugins.Taskbar.Models;
using FolderUp.Win32.Services;

namespace FolderUp.App.Views;

public partial class TaskbarPinWindow : Window
{
    private readonly TaskbarGroup _group;
    private readonly string _appExecutablePath;
    private Bitmap? _previewBitmap;

    public TaskbarPinWindow()
    {
        InitializeComponent();
        _group = new TaskbarGroup { Id = "tb-preview", Name = "Taskbar Group" };
        _appExecutablePath = Environment.ProcessPath ?? string.Empty;
    }

    public TaskbarPinWindow(TaskbarGroup group, string appExecutablePath)
    {
        InitializeComponent();
        _group = group ?? throw new ArgumentNullException(nameof(group));
        _appExecutablePath = appExecutablePath;

        Title = _group.Name;
        GroupNameText.Text = _group.Name;

        LoadGroupIcon();
    }

    private string? GetEffectiveIconPath()
    {
        if (!string.IsNullOrWhiteSpace(_group.PinnedIconPath) && File.Exists(_group.PinnedIconPath))
        {
            return _group.PinnedIconPath;
        }

        return _group.CurrentIconPath;
    }

    private void LoadGroupIcon()
    {
        string? iconPath = GetEffectiveIconPath();
        if (string.IsNullOrWhiteSpace(iconPath) || !File.Exists(iconPath))
        {
            return;
        }

        try
        {
            Icon = new WindowIcon(iconPath);
            using FileStream stream = File.OpenRead(iconPath);
            _previewBitmap = new Bitmap(stream);
            GroupIconImage.Source = _previewBitmap;
        }
        catch
        {
            // Keep default app icon if reading fails.
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        IntPtr hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (hwnd != IntPtr.Zero && !string.IsNullOrWhiteSpace(_appExecutablePath))
        {
            string relaunchCommand = $"\"{_appExecutablePath}\" --open \"{_group.Id}\"";
            TaskbarPinHelper.ApplyWindowRelaunchProperties(
                hwnd,
                _group.AppUserModelId,
                relaunchCommand,
                _group.Name,
                GetEffectiveIconPath());
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        base.OnClosed(e);
    }

    private void OnShowShortcutFolderClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_group.ShortcutPath) && File.Exists(_group.ShortcutPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{_group.ShortcutPath}\"",
                    UseShellExecute = true
                });
            }
        }
        catch
        {
            // Ignore shell launch errors.
        }
    }

    private void OnDoneClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
