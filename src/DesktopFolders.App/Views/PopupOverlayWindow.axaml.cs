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

namespace DesktopFolders.App.Views;

/// <summary>
/// Full-screen transparent overlay window hosting the instant dynamic folder popup card.
/// Uses a deterministic, interruptible Stopwatch-driven animation loop for smooth open/close motion.
/// </summary>
public partial class PopupOverlayWindow : Window
{
    private const double OpenDurationMs = 210.0;
    private const double CloseDurationMs = 115.0;

    private readonly PopupViewModel _viewModel = new();
    private readonly ScaleTransform _cardScale = new(1, 1);
    private readonly TranslateTransform _cardTranslate = new(0, 0);
    private readonly DispatcherTimer _animationTimer;
    private readonly Stopwatch _animationStopwatch = new();

    private CancellationTokenSource? _iconLoadCts;
    private IReadOnlyList<IPopupItemAction> _pluginActions = [];
    private AnimationMode _animationMode = AnimationMode.None;
    private double _animStartOpacity;
    private double _animStartScale = 1.0;
    private double _animStartOffsetY;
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

        PopupCard.RenderTransform = new TransformGroup
        {
            Children = { _cardScale, _cardTranslate }
        };

        _animationTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(8)
        };
        _animationTimer.Tick += OnAnimationTick;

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

        Screen? screen = Screens.ScreenFromPoint(new PixelPoint(cursorX, cursorY)) ?? Screens.Primary;
        double scaling = screen?.Scaling ?? 1.0;
        var screenBounds = screen is not null
            ? new ScreenRect(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height)
            : new ScreenRect(0, 0, 1920, 1080);
        var workingArea = screen is not null
            ? new ScreenRect(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height)
            : screenBounds;

        Position = new PixelPoint(screenBounds.X, screenBounds.Y);
        Width = screenBounds.Width / scaling;
        Height = screenBounds.Height / scaling;

        double estimatedHeight = metrics.EstimateCardHeight(snapshot.VisibleItems.Count);
        PopupPlacement placement = PopupPositionCalculator.Calculate(
            cursorX,
            cursorY,
            screenBounds,
            workingArea,
            scaling,
            metrics.CardWidth,
            estimatedHeight);

        Canvas.SetLeft(PopupCard, placement.Left);
        Canvas.SetTop(PopupCard, placement.Top);

        // Prepare initial frame BEFORE Show() so the first rendered frame starts cleanly.
        ApplyCardTransform(opacity: 0.0, scale: 0.88, offsetY: 16.0);

        if (!IsVisible)
        {
            Show();
        }

        Activate();
        Focus();

        // Start animation on the next render cycle so DWM presents frame 0 smoothly.
        Dispatcher.UIThread.Post(() =>
        {
            _isOpening = false;
            if (IsVisible && !_isClosingAnimated)
            {
                BeginOpenAnimation();
            }
        }, DispatcherPriority.Render);

        StartIconLoading(iconExtractor, (int)Math.Ceiling(metrics.IconSize * scaling));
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
        _viewModel.Dispose();
        base.OnClosing(e);
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (!_isOpening && !_isClosingAnimated && IsVisible)
        {
            Dismiss();
        }
    }

    private void OnBackdropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Dismiss();
    }

    private void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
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
        _animStartScale = 0.88;
        _animStartOffsetY = 16.0;
        ApplyCardTransform(_animStartOpacity, _animStartScale, _animStartOffsetY);
        _animationStopwatch.Restart();
        _animationTimer.Start();
    }

    private void BeginCloseAnimation()
    {
        _animationMode = AnimationMode.Closing;
        _isClosingAnimated = true;
        PopupCard.IsHitTestVisible = false;
        CancelIconLoading();

        _animStartOpacity = PopupCard.Opacity;
        _animStartScale = _cardScale.ScaleX;
        _animStartOffsetY = _cardTranslate.Y;
        _animationStopwatch.Restart();
        _animationTimer.Start();
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        double elapsed = _animationStopwatch.Elapsed.TotalMilliseconds;

        if (_animationMode == AnimationMode.Opening)
        {
            double t = Math.Clamp(elapsed / OpenDurationMs, 0.0, 1.0);
            double easedOpacity = EaseOutCubic(t);
            double easedMotion = EaseOutBackSoft(t);

            double opacity = Lerp(0.0, 1.0, easedOpacity);
            double scale = Lerp(0.88, 1.0, easedMotion);
            double offsetY = Lerp(16.0, 0.0, easedMotion);

            ApplyCardTransform(opacity, scale, offsetY);

            if (t >= 1.0)
            {
                ApplyCardTransform(1.0, 1.0, 0.0);
                StopAnimation();
            }
        }
        else if (_animationMode == AnimationMode.Closing)
        {
            double t = Math.Clamp(elapsed / CloseDurationMs, 0.0, 1.0);
            double eased = EaseInCubic(t);

            double opacity = Lerp(_animStartOpacity, 0.0, eased);
            double scale = Lerp(_animStartScale, 0.93, eased);
            double offsetY = Lerp(_animStartOffsetY, 8.0, eased);

            ApplyCardTransform(opacity, scale, offsetY);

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

    private void ApplyCardTransform(double opacity, double scale, double offsetY)
    {
        PopupCard.Opacity = Math.Clamp(opacity, 0.0, 1.0);
        _cardScale.ScaleX = scale;
        _cardScale.ScaleY = scale;
        _cardTranslate.Y = offsetY;
    }

    private static double Lerp(double from, double to, double t) => from + ((to - from) * t);

    private static double EaseOutCubic(double t)
    {
        double inv = 1.0 - t;
        return 1.0 - (inv * inv * inv);
    }

    private static double EaseInCubic(double t) => t * t * t;

    // Gentle overshoot (~1.015 peak) for a snappy Windows 11-style pop-in feel.
    private static double EaseOutBackSoft(double t)
    {
        const double c1 = 0.85;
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
