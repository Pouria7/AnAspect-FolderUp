using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using DesktopFolders.Abstractions.Popup;
using DesktopFolders.Abstractions.Theming;
using DesktopFolders.App.ViewModels;
using DesktopFolders.Core.Icons;
using DesktopFolders.Core.Models;
using DesktopFolders.Core.Popup;
using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Win32.Services;

namespace DesktopFolders.App.Views;

/// <summary>
/// Card-sized borderless Windows 11 Acrylic backdrop window for dynamic folder popups.
/// Uses native DWM window-level rounded corners, smooth Stopwatch-driven open/close motion, and zero-leak icon cleanup.
/// </summary>
public partial class PopupOverlayWindow : Window
{
    private const double OpenDurationMs = 200.0;
    private const double CloseDurationMs = 110.0;

    private readonly PopupViewModel _viewModel = new();
    private readonly PopupBackdropWindow _backdropWindow = new();
    private readonly ScaleTransform _contentScale = new(1, 1);
    private readonly DispatcherTimer _animationTimer;
    private readonly Stopwatch _animationStopwatch = new();

    private CancellationTokenSource? _iconLoadCts;
    private IReadOnlyList<IPopupItemAction> _pluginActions = [];
    private AnimationMode _animationMode = AnimationMode.None;
    private int _targetPixelX;
    private int _targetPixelY;
    private double _activeScaling = 1.0;
    private double _animStartOpacity;
    private double _animStartScale = 1.0;
    private int _animStartPixelY;
    private bool _isOpening;
    private bool _isClosingAnimated;
    private bool _allowClose;

    private enum AnimationMode
    {
        None,
        Opening,
        Closing
    }

    public PopupOverlayWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        ContentHost.RenderTransform = _contentScale;

        _animationTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(8)
        };
        _animationTimer.Tick += OnAnimationTick;

        _backdropWindow.DismissRequested += (_, _) => Dismiss();
        Deactivated += OnWindowDeactivated;
    }

    public PopupViewModel ViewModel => _viewModel;

    public void AllowCloseForShutdown()
    {
        _allowClose = true;
    }

    public void ShowForFolder(
        FolderContentSnapshot snapshot,
        PopupIconSize iconSize,
        PopupThemeTokens tokens,
        int cursorX,
        int cursorY,
        IShellIconExtractor iconExtractor,
        IReadOnlyList<IPopupItemAction>? pluginActions = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(iconExtractor);

        StopAnimation();
        CancelIconLoading();
        _pluginActions = pluginActions ?? [];
        _isOpening = true;
        _isClosingAnimated = false;
        PopupCard.IsHitTestVisible = true;

        PopupSizeMetrics metrics = _viewModel.LoadSnapshot(snapshot, iconSize, tokens);
        Resources["PopupHoverBrush"] = _viewModel.HoverBrush;
        Width = metrics.CardWidth;

        Screen? screen = Screens.ScreenFromPoint(new PixelPoint(cursorX, cursorY)) ?? Screens.Primary;
        _activeScaling = screen?.Scaling ?? 1.0;
        var screenBounds = screen is not null
            ? new ScreenRect(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height)
            : new ScreenRect(0, 0, 1920, 1080);
        var workingArea = screen is not null
            ? new ScreenRect(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height)
            : screenBounds;

        double estimatedHeight = metrics.EstimateCardHeight(snapshot.VisibleItems.Count);
        PopupPlacement placement = PopupPositionCalculator.Calculate(
            cursorX,
            cursorY,
            screenBounds,
            workingArea,
            _activeScaling,
            metrics.CardWidth,
            estimatedHeight);

        _targetPixelX = screenBounds.X + (int)Math.Round(placement.Left * _activeScaling);
        _targetPixelY = screenBounds.Y + (int)Math.Round(placement.Top * _activeScaling);

        int startOffsetPx = (int)Math.Round(14.0 * _activeScaling);
        ApplyWindowFrame(opacity: 0.0, scale: 0.95, pixelY: _targetPixelY + startOffsetPx);

        // Show invisible click-catcher backdrop FIRST and underneath the popup window.
        _backdropWindow.ShowCoveringScreen(
            new PixelPoint(screenBounds.X, screenBounds.Y),
            screenBounds.Width / _activeScaling,
            screenBounds.Height / _activeScaling);

        if (!IsVisible)
        {
            Show(_backdropWindow);
        }

        ApplyNativeRoundedCorners();
        Activate();
        Focus();

        // Start animation on the next render tick so DWM presents frame 0 cleanly with blur active.
        Dispatcher.UIThread.Post(() =>
        {
            _isOpening = false;
            if (IsVisible && !_isClosingAnimated)
            {
                BeginOpenAnimation();
            }
        }, DispatcherPriority.Render);

        StartIconLoading(iconExtractor, (int)Math.Ceiling(metrics.IconSize * _activeScaling));
    }

    public void Dismiss(bool immediate = false)
    {
        if (!IsVisible)
        {
            StopAnimation();
            CancelIconLoading();
            _viewModel.ClearAndDisposeItems();
            return;
        }

        if (immediate)
        {
            CompleteDismiss();
            return;
        }

        if (_isClosingAnimated)
        {
            return;
        }

        BeginCloseAnimation();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismiss();
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Dismiss();
            return;
        }

        StopAnimation();
        CancelIconLoading();
        _backdropWindow.AllowCloseForShutdown();
        _backdropWindow.Close();
        _viewModel.Dispose();
        base.OnClosing(e);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ApplyNativeRoundedCorners();
    }

    private void ApplyNativeRoundedCorners()
    {
        IntPtr hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        WindowBackdropHelper.ApplyRoundedCorners(hwnd);
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (!_isOpening && !_isClosingAnimated && IsVisible && !_backdropWindow.IsActive)
        {
            Dismiss();
        }
    }

    private void OnItemButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: PopupItemViewModel item })
        {
            string targetPath = item.FullPath;
            Dismiss();
            try
            {
                ShellItemLauncher.OpenItem(targetPath);
            }
            catch
            {
                // Ignore launch failures for missing/unassociated items.
            }
        }
    }

    private void OnOpenExplorerClick(object? sender, RoutedEventArgs e)
    {
        string folderPath = _viewModel.FolderPath;
        Dismiss();
        try
        {
            ShellItemLauncher.OpenFolderInExplorer(folderPath);
        }
        catch
        {
            // Ignore explorer launch errors.
        }
    }

    private void OnItemContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not PopupItemViewModel item)
        {
            return;
        }

        var context = new PopupItemContext(_viewModel.FolderId, item.FullPath, item.DisplayName, item.IsDirectory);
        var menu = new ContextMenu();

        var openItem = new MenuItem { Header = "Open" };
        openItem.Click += (_, _) =>
        {
            string path = item.FullPath;
            Dismiss();
            ShellItemLauncher.OpenItem(path);
        };
        menu.Items.Add(openItem);

        foreach (IPopupItemAction action in _pluginActions)
        {
            if (!action.CanExecute(context))
            {
                continue;
            }

            IPopupItemAction captured = action;
            var menuItem = new MenuItem { Header = captured.DisplayName };
            menuItem.Click += async (_, _) =>
            {
                Dismiss();
                try
                {
                    await captured.ExecuteAsync(context);
                }
                catch
                {
                    // Isolate plugin action errors from the host.
                }
            };
            menu.Items.Add(menuItem);
        }

        control.ContextMenu = menu;
        menu.Open(control);
        e.Handled = true;
    }

    private void BeginOpenAnimation()
    {
        _animationMode = AnimationMode.Opening;
        _isClosingAnimated = false;
        _animStartOpacity = 0.0;
        _animStartScale = 0.95;
        _animStartPixelY = _targetPixelY + (int)Math.Round(14.0 * _activeScaling);
        ApplyWindowFrame(_animStartOpacity, _animStartScale, _animStartPixelY);
        _animationStopwatch.Restart();
        _animationTimer.Start();
    }

    private void BeginCloseAnimation()
    {
        _animationMode = AnimationMode.Closing;
        _isClosingAnimated = true;
        PopupCard.IsHitTestVisible = false;
        _backdropWindow.Hide();
        CancelIconLoading();

        _animStartOpacity = Opacity;
        _animStartScale = _contentScale.ScaleX;
        _animStartPixelY = Position.Y;
        _animationStopwatch.Restart();
        _animationTimer.Start();
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        double elapsed = _animationStopwatch.Elapsed.TotalMilliseconds;

        if (_animationMode == AnimationMode.Opening)
        {
            double t = Math.Clamp(elapsed / OpenDurationMs, 0.0, 1.0);
            double eased = EaseOutCubic(t);

            double opacity = Lerp(0.0, 1.0, eased);
            double scale = Lerp(0.95, 1.0, EaseOutBackSoft(t));
            int pixelY = (int)Math.Round(Lerp(_animStartPixelY, _targetPixelY, eased));

            ApplyWindowFrame(opacity, scale, pixelY);

            if (t >= 1.0)
            {
                ApplyWindowFrame(1.0, 1.0, _targetPixelY);
                StopAnimation();
            }
        }
        else if (_animationMode == AnimationMode.Closing)
        {
            double t = Math.Clamp(elapsed / CloseDurationMs, 0.0, 1.0);
            double eased = EaseInCubic(t);

            int dropTargetY = _animStartPixelY + (int)Math.Round(8.0 * _activeScaling);
            double opacity = Lerp(_animStartOpacity, 0.0, eased);
            double scale = Lerp(_animStartScale, 0.96, eased);
            int pixelY = (int)Math.Round(Lerp(_animStartPixelY, dropTargetY, eased));

            ApplyWindowFrame(opacity, scale, pixelY);

            if (t >= 1.0)
            {
                CompleteDismiss();
            }
        }
        else
        {
            StopAnimation();
        }
    }

    private void CompleteDismiss()
    {
        StopAnimation();
        CancelIconLoading();
        _isClosingAnimated = false;
        PopupCard.IsHitTestVisible = true;
        _backdropWindow.Hide();

        if (IsVisible)
        {
            Hide();
        }

        _viewModel.ClearAndDisposeItems();
    }

    private void StopAnimation()
    {
        _animationTimer.Stop();
        _animationStopwatch.Stop();
        _animationMode = AnimationMode.None;
    }

    private void ApplyWindowFrame(double opacity, double scale, int pixelY)
    {
        Opacity = Math.Clamp(opacity, 0.0, 1.0);
        _contentScale.ScaleX = scale;
        _contentScale.ScaleY = scale;
        Position = new PixelPoint(_targetPixelX, pixelY);
    }

    private static double Lerp(double from, double to, double t) => from + ((to - from) * t);

    private static double EaseOutCubic(double t)
    {
        double inv = 1.0 - t;
        return 1.0 - (inv * inv * inv);
    }

    private static double EaseInCubic(double t) => t * t * t;

    private static double EaseOutBackSoft(double t)
    {
        const double c1 = 0.75;
        const double c3 = c1 + 1.0;
        double u = t - 1.0;
        return 1.0 + (c3 * u * u * u) + (c1 * u * u);
    }

    private void StartIconLoading(IShellIconExtractor iconExtractor, int pixelSize)
    {
        var cts = new CancellationTokenSource();
        _iconLoadCts = cts;
        CancellationToken token = cts.Token;

        int extractSize = Math.Clamp(pixelSize, 32, 128);
        var items = _viewModel.Items.ToList();

        _ = Task.Run(() =>
        {
            foreach (PopupItemViewModel item in items)
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                ExtractedIconBitmap? extracted = iconExtractor.ExtractIcon(item.FullPath, extractSize);
                if (extracted is null || token.IsCancellationRequested)
                {
                    continue;
                }

                byte[] pngBytes = BgraPngConverter.ToPngBytes(extracted);
                if (token.IsCancellationRequested)
                {
                    return;
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested || !IsVisible || _isClosingAnimated)
                    {
                        return;
                    }

                    using var stream = new MemoryStream(pngBytes);
                    var bitmap = new Bitmap(stream);
                    Bitmap? previous = item.IconBitmap;
                    item.IconBitmap = bitmap;
                    previous?.Dispose();
                });
            }
        }, token);
    }

    private void CancelIconLoading()
    {
        CancellationTokenSource? cts = Interlocked.Exchange(ref _iconLoadCts, null);
        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }
    }
}
