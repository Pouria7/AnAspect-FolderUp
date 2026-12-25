using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DesktopFolders.App.Views;

/// <summary>
/// Full-screen invisible hit-testable backdrop window displayed directly underneath the
/// native Acrylic popup window so clicking anywhere outside immediately dismisses the popup.
/// </summary>
public sealed class PopupBackdropWindow : Window
{
    private bool _allowClose;

    public PopupBackdropWindow()
    {
        Title = "FolderUp Backdrop";
        WindowDecorations = WindowDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        // Alpha = 1 keeps it visually invisible while guaranteeing Win32 hit-testing.
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        CanResize = false;
        Focusable = false;
        WindowStartupLocation = WindowStartupLocation.Manual;

        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0))
        };

        AddHandler(KeyDownEvent, OnBackdropKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnBackdropKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            DismissRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? DismissRequested;

    public void AllowCloseForShutdown()
    {
        _allowClose = true;
    }

    public void ShowCoveringScreen(PixelPoint screenPosition, double widthDips, double heightDips)
    {
        Position = screenPosition;
        Width = widthDips;
        Height = heightDips;

        if (!IsVisible)
        {
            Show();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        e.Handled = true;
        DismissRequested?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            DismissRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        base.OnKeyDown(e);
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
}
