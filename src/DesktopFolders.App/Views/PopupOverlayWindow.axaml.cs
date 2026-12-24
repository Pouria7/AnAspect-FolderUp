using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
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
/// Uses an invisible click-catcher backdrop underneath, native DWM rounded corners,
/// header refresh button, in-popup drag reordering, drop-in, and drag-out to Desktop/Explorer.
/// </summary>
public partial class PopupOverlayWindow : Window
{
    private const double OpenDurationMs = 200.0;
    private const double CloseDurationMs = 110.0;
    private const double DragThresholdPx = 8.0;

    private static readonly IBrush DropHighlightBrush = new SolidColorBrush(Color.Parse("#AA9B72FF"));

    private static readonly DataFormat<string> PopupItemFormat =
        DataFormat.CreateStringApplicationFormat("folderup-popup-item");

    private readonly PopupViewModel _viewModel = new();
    private readonly PopupBackdropWindow _backdropWindow = new();
    private readonly ScaleTransform _contentScale = new(1, 1);
    private readonly DispatcherTimer _animationTimer;
    private readonly Stopwatch _animationStopwatch = new();

    private CancellationTokenSource? _iconLoadCts;
    private IReadOnlyList<IPopupItemAction> _pluginActions = [];
    private AnimationMode _animationMode = AnimationMode.None;
    private ScreenRect _lastScreenBounds = new(0, 0, 1920, 1080);
    private int _targetPixelX;
    private int _targetPixelY;
    private double _activeScaling = 1.0;
    private double _animStartOpacity;
    private double _animStartScale = 1.0;
    private int _animStartPixelY;
    private bool _isOpening;
    private bool _isClosingAnimated;
    private bool _allowClose;

    // Drag & Drop state (tracked in-process because Windows OLE strips custom formats next to CF_HDROP)
    private Point? _dragStartPoint;
    private PointerPressedEventArgs? _dragStartEventArgs;
    private PopupItemViewModel? _dragCandidateItem;
    private string? _activeDraggedItemPath;
    private bool _isDragging;
    private bool _suppressNextClick;
    private bool _dropHandledInsidePopup;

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

        // Card-level drop handler catches external files dropped anywhere on the popup card.
        PopupCard.AddHandler(DragDrop.DragOverEvent, OnCardDragOver);
        PopupCard.AddHandler(DragDrop.DropEvent, OnCardDrop);
    }

    public PopupViewModel ViewModel => _viewModel;

    public Func<string, Task>? RefreshRequested { get; set; }
    public Func<string, string, string, IReadOnlyList<string>, Task>? ReorderRequested { get; set; }
    public Func<string, IReadOnlyList<string>, Task>? ExternalFilesDropped { get; set; }
    public Func<string, Task>? ItemDraggedOut { get; set; }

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
        _isDragging = false;
        _activeDraggedItemPath = null;
        _suppressNextClick = false;
        PopupCard.IsHitTestVisible = true;

        PopupSizeMetrics metrics = _viewModel.LoadSnapshot(snapshot, iconSize, tokens);
        Resources["PopupHoverBrush"] = _viewModel.HoverBrush;
        Width = metrics.CardWidth;

        Screen? screen = Screens.ScreenFromPoint(new PixelPoint(cursorX, cursorY)) ?? Screens.Primary;
        _activeScaling = screen?.Scaling ?? 1.0;
        _lastScreenBounds = screen is not null
            ? new ScreenRect(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height)
            : new ScreenRect(0, 0, 1920, 1080);
        var workingArea = screen is not null
            ? new ScreenRect(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height)
            : _lastScreenBounds;

        double estimatedHeight = metrics.EstimateCardHeight(snapshot.VisibleItems.Count);
        PopupPlacement placement = PopupPositionCalculator.Calculate(
            cursorX,
            cursorY,
            _lastScreenBounds,
            workingArea,
            _activeScaling,
            metrics.CardWidth,
            estimatedHeight);

        _targetPixelX = _lastScreenBounds.X + (int)Math.Round(placement.Left * _activeScaling);
        _targetPixelY = _lastScreenBounds.Y + (int)Math.Round(placement.Top * _activeScaling);

        int startOffsetPx = (int)Math.Round(14.0 * _activeScaling);
        ApplyWindowFrame(opacity: 0.0, scale: 0.95, pixelY: _targetPixelY + startOffsetPx);

        // Show invisible click-catcher backdrop FIRST and underneath the popup window.
        ShowBackdrop();

        if (!IsVisible)
        {
            Show(_backdropWindow);
        }

        ApplyNativeRoundedCorners();
        Activate();
        Focus();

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

    public void ReloadInPlace(
        FolderContentSnapshot snapshot,
        PopupIconSize iconSize,
        PopupThemeTokens tokens,
        IShellIconExtractor iconExtractor)
    {
        if (!IsVisible || _isClosingAnimated)
        {
            return;
        }

        CancelIconLoading();
        PopupSizeMetrics metrics = _viewModel.LoadSnapshot(snapshot, iconSize, tokens);
        Resources["PopupHoverBrush"] = _viewModel.HoverBrush;
        Width = metrics.CardWidth;
        StartIconLoading(iconExtractor, (int)Math.Ceiling(metrics.IconSize * _activeScaling));
    }

    public void Dismiss(bool immediate = false)
    {
        if (_isDragging)
        {
            return;
        }

        if (!IsVisible)
        {
            StopAnimation();
            CancelIconLoading();
            _backdropWindow.Hide();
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

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ApplyNativeRoundedCorners();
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

    private void ShowBackdrop()
    {
        _backdropWindow.ShowCoveringScreen(
            new PixelPoint(_lastScreenBounds.X, _lastScreenBounds.Y),
            _lastScreenBounds.Width / _activeScaling,
            _lastScreenBounds.Height / _activeScaling);
    }

    private void ApplyNativeRoundedCorners()
    {
        IntPtr hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        WindowBackdropHelper.ApplyRoundedCorners(hwnd);
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (!_isOpening && !_isClosingAnimated && !_isDragging && IsVisible && !_backdropWindow.IsActive)
        {
            Dismiss();
        }
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        if (RefreshRequested is not null && !string.IsNullOrWhiteSpace(_viewModel.FolderId))
        {
            await RefreshRequested(_viewModel.FolderId);
        }
    }

    private void OnTileLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button)
        {
            button.AddHandler(PointerPressedEvent, OnTilePointerPressed, RoutingStrategies.Tunnel);
            button.AddHandler(PointerMovedEvent, OnTilePointerMoved, RoutingStrategies.Tunnel);
            button.AddHandler(PointerReleasedEvent, OnTilePointerReleased, RoutingStrategies.Tunnel);
            button.AddHandler(DragDrop.DragOverEvent, OnTileDragOver);
            button.AddHandler(DragDrop.DragLeaveEvent, OnTileDragLeave);
            button.AddHandler(DragDrop.DropEvent, OnTileDrop);
        }
    }

    private void OnTileUnloaded(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button)
        {
            button.RemoveHandler(PointerPressedEvent, OnTilePointerPressed);
            button.RemoveHandler(PointerMovedEvent, OnTilePointerMoved);
            button.RemoveHandler(PointerReleasedEvent, OnTilePointerReleased);
            button.RemoveHandler(DragDrop.DragOverEvent, OnTileDragOver);
            button.RemoveHandler(DragDrop.DragLeaveEvent, OnTileDragLeave);
            button.RemoveHandler(DragDrop.DropEvent, OnTileDrop);
        }
    }

    private void OnTilePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: PopupItemViewModel item })
        {
            return;
        }

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragStartPoint = e.GetPosition(this);
            _dragStartEventArgs = e;
            _dragCandidateItem = item;
            _suppressNextClick = false;
        }
    }

    private async void OnTilePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isDragging || _dragStartPoint is null || _dragStartEventArgs is null || _dragCandidateItem is null)
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragStartPoint = null;
            _dragStartEventArgs = null;
            _dragCandidateItem = null;
            return;
        }

        Point current = e.GetPosition(this);
        Vector delta = current - _dragStartPoint.Value;
        if (Math.Abs(delta.X) < DragThresholdPx && Math.Abs(delta.Y) < DragThresholdPx)
        {
            return;
        }

        PopupItemViewModel item = _dragCandidateItem;
        PointerPressedEventArgs triggerEvent = _dragStartEventArgs;
        _dragStartPoint = null;
        _dragStartEventArgs = null;
        _dragCandidateItem = null;
        _isDragging = true;
        _activeDraggedItemPath = item.FullPath;
        _suppressNextClick = true;
        _dropHandledInsidePopup = false;

        // Hide backdrop during drag so user can drop straight onto Desktop or File Explorer.
        _backdropWindow.Hide();

        DragDropEffects result = DragDropEffects.None;
        try
        {
            // Do NOT wrap DataTransfer in `using`; Avalonia manages its lifecycle.
            var dragData = new DataTransfer();
            dragData.Add(DataTransferItem.Create(PopupItemFormat, item.FullPath));

            IStorageItem? storageItem = item.IsDirectory
                ? await StorageProvider.TryGetFolderFromPathAsync(item.FullPath)
                : await StorageProvider.TryGetFileFromPathAsync(item.FullPath);

            if (storageItem is not null)
            {
                dragData.Add(DataTransferItem.Create(DataFormat.File, storageItem));
            }

            result = await DragDrop.DoDragDropAsync(triggerEvent, dragData, DragDropEffects.Move | DragDropEffects.Copy);
        }
        catch
        {
            // Ignore platform drag cancellation/errors safely.
        }
        finally
        {
            _isDragging = false;
            _activeDraggedItemPath = null;

            if (IsVisible && !_isClosingAnimated)
            {
                ShowBackdrop();
                Activate();
            }
        }

        bool itemRemoved = !File.Exists(item.FullPath) && !Directory.Exists(item.FullPath);
        if (!_dropHandledInsidePopup &&
            (result == DragDropEffects.Move || itemRemoved) &&
            ItemDraggedOut is not null)
        {
            await ItemDraggedOut(_viewModel.FolderId);
        }
    }

    private void OnTilePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragStartPoint = null;
        _dragStartEventArgs = null;
        _dragCandidateItem = null;
    }

    private void OnTileDragOver(object? sender, DragEventArgs e)
    {
        if (_isDragging && !string.IsNullOrWhiteSpace(_activeDraggedItemPath))
        {
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;

            if (sender is Button tile &&
                tile.DataContext is PopupItemViewModel targetItem &&
                !string.Equals(targetItem.FullPath, _activeDraggedItemPath, StringComparison.OrdinalIgnoreCase))
            {
                tile.BorderBrush = DropHighlightBrush;
            }

            return;
        }

        if (e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
        }
    }

    private static void OnTileDragLeave(object? sender, DragEventArgs e)
    {
        if (sender is Button tile)
        {
            tile.ClearValue(BorderBrushProperty);
        }
    }

    private async void OnTileDrop(object? sender, DragEventArgs e)
    {
        if (sender is Button tile)
        {
            tile.ClearValue(BorderBrushProperty);
        }

        // Recognize internal drag directly in-process (Windows OLE drops custom formats next to CF_HDROP).
        if (_isDragging &&
            !string.IsNullOrWhiteSpace(_activeDraggedItemPath) &&
            sender is Control { DataContext: PopupItemViewModel targetItem })
        {
            e.Handled = true;
            _dropHandledInsidePopup = true;

            string draggedPath = _activeDraggedItemPath;
            if (!string.Equals(draggedPath, targetItem.FullPath, StringComparison.OrdinalIgnoreCase))
            {
                // Snapshot current names BEFORE in-place reorder.
                var currentNames = _viewModel.Items
                    .Select(i => Path.GetFileName(i.FullPath))
                    .Where(n => !string.IsNullOrEmpty(n))
                    .ToList();

                ReorderItemsInPlace(draggedPath, targetItem.FullPath);

                if (ReorderRequested is not null)
                {
                    string draggedName = Path.GetFileName(draggedPath);
                    string targetName = Path.GetFileName(targetItem.FullPath);
                    await ReorderRequested(_viewModel.FolderId, draggedName, targetName, currentNames);
                }
            }

            return;
        }

        await HandleExternalFileDropAsync(e);
    }

    private void ReorderItemsInPlace(string draggedPath, string targetPath)
    {
        int fromIndex = -1;
        int toIndex = -1;

        for (int i = 0; i < _viewModel.Items.Count; i++)
        {
            string p = _viewModel.Items[i].FullPath;
            if (fromIndex < 0 && string.Equals(p, draggedPath, StringComparison.OrdinalIgnoreCase))
            {
                fromIndex = i;
            }
            if (toIndex < 0 && string.Equals(p, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                toIndex = i;
            }
        }

        if (fromIndex >= 0 && toIndex >= 0 && fromIndex != toIndex)
        {
            _viewModel.Items.Move(fromIndex, toIndex);
        }
    }

    private void OnCardDragOver(object? sender, DragEventArgs e)
    {
        if ((_isDragging && !string.IsNullOrWhiteSpace(_activeDraggedItemPath)) ||
            e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
        }
    }

    private async void OnCardDrop(object? sender, DragEventArgs e)
    {
        if (_isDragging && !string.IsNullOrWhiteSpace(_activeDraggedItemPath))
        {
            // Dropped onto empty space inside the same popup — cancel external move cleanly.
            _dropHandledInsidePopup = true;
            e.Handled = true;
            return;
        }

        await HandleExternalFileDropAsync(e);
    }

    private async Task HandleExternalFileDropAsync(DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File) || ExternalFilesDropped is null)
        {
            return;
        }

        IStorageItem[]? files = e.DataTransfer.TryGetFiles();
        if (files is null || files.Length == 0)
        {
            return;
        }

        var localPaths = new List<string>(files.Length);
        foreach (IStorageItem file in files)
        {
            try
            {
                string? path = file.TryGetLocalPath();
                if (!string.IsNullOrWhiteSpace(path))
                {
                    localPaths.Add(path);
                }
            }
            finally
            {
                file.Dispose();
            }
        }

        if (localPaths.Count > 0)
        {
            e.Handled = true;
            await ExternalFilesDropped(_viewModel.FolderId, localPaths);
        }
    }

    private void OnItemButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_suppressNextClick)
        {
            _suppressNextClick = false;
            return;
        }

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
