using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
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
/// Supports click-outside, Esc, and focus-loss dismissal with zero-leak icon bitmap cleanup.
/// </summary>
public partial class PopupOverlayWindow : Window
{
    private readonly PopupViewModel _viewModel = new();
    private readonly ScaleTransform _cardScale = new(1, 1);
    private CancellationTokenSource? _iconLoadCts;
    private IReadOnlyList<IPopupItemAction> _pluginActions = [];
    private bool _isOpening;
    private bool _allowClose;

    public PopupOverlayWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        PopupCard.RenderTransform = _cardScale;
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

        CancelIconLoading();
        _pluginActions = pluginActions ?? [];
        _isOpening = true;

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

        PopupCard.Opacity = 0;
        _cardScale.ScaleX = 0.94;
        _cardScale.ScaleY = 0.94;

        if (!IsVisible)
        {
            Show();
        }

        Activate();
        Focus();
        PlayEntranceAnimation();

        // Guard against immediate focus-loss fired during Show/Activate.
        Dispatcher.UIThread.Post(() => _isOpening = false, DispatcherPriority.Background);

        StartIconLoading(iconExtractor, (int)Math.Ceiling(metrics.IconSize * scaling));
    }

    public void Dismiss()
    {
        CancelIconLoading();
        if (IsVisible)
        {
            Hide();
        }

        _viewModel.ClearAndDisposeItems();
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

        CancelIconLoading();
        _viewModel.Dispose();
        base.OnClosing(e);
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (!_isOpening && IsVisible)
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
        // Prevent clicks inside the card from bubbling to the transparent backdrop.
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

    private void PlayEntranceAnimation()
    {
        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(130),
            Easing = new CubicEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0),
                    Setters =
                    {
                        new Setter(OpacityProperty, 0.0),
                        new Setter(ScaleTransform.ScaleXProperty, 0.94),
                        new Setter(ScaleTransform.ScaleYProperty, 0.94)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1),
                    Setters =
                    {
                        new Setter(OpacityProperty, 1.0),
                        new Setter(ScaleTransform.ScaleXProperty, 1.0),
                        new Setter(ScaleTransform.ScaleYProperty, 1.0)
                    }
                }
            }
        };

        _ = animation.RunAsync(PopupCard);
        PopupCard.Opacity = 1.0;
        _cardScale.ScaleX = 1.0;
        _cardScale.ScaleY = 1.0;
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
                    if (token.IsCancellationRequested || !IsVisible)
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
