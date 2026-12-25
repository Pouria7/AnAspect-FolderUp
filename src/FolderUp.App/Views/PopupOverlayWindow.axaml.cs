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
using Avalonia.VisualTree;
using FolderUp.Abstractions.Popup;
using FolderUp.Abstractions.Theming;
using FolderUp.App.ViewModels;
using FolderUp.Core.Icons;
using FolderUp.Core.Models;
using FolderUp.Core.Popup;
using FolderUp.Core.Services.Platform;
using FolderUp.Win32.Services;

namespace FolderUp.App.Views;

/// <summary>
/// Card-sized borderless Windows 11 Acrylic backdrop window for dynamic folder popups.
/// Uses a two-stage drag system: pure pointer reordering while inside the popup bounds,
/// escalating to Windows OLE drag-out only when dragged past the popup edges.
/// </summary>
public partial class PopupOverlayWindow : Window
{
    private const double OpenDurationMs = 300.0;
    private const double CloseDurationMs = 220.0;
    private const double MinScale = 0.10;
    private const double FullOpacityScale = 0.50;
    private const double DragThresholdPx = 8.0;
    private const double DragOutExitMarginPx = 12.0;

    private static readonly IReadOnlyList<WindowTransparencyLevel> TransparentHint =
        [WindowTransparencyLevel.Transparent];

    private static readonly IReadOnlyList<WindowTransparencyLevel> AcrylicHint =
        [WindowTransparencyLevel.AcrylicBlur];

    private readonly PopupViewModel _viewModel = new();
    private readonly PopupBackdropWindow _backdropWindow = new();
    private readonly ScaleTransform _contentScale = new(1, 1);
    private readonly DispatcherTimer _animationTimer;
    private readonly Stopwatch _animationStopwatch = new();

    private CancellationTokenSource? _iconLoadCts;
    private IReadOnlyList<IPopupItemAction> _pluginActions = [];
    private AnimationMode _animationMode = AnimationMode.None;
    private ScreenRect _lastScreenBounds = new(0, 0, 1920, 1080);
    private ScreenRect _lastWorkingArea = new(0, 0, 1920, 1040);
    private int _lastCursorX;
    private int _lastCursorY;
    private int _targetPixelX;
    private int _targetPixelY;
    private double _activeScaling = 1.0;
    private double _animStartOpacity;
    private double _animStartScale = 1.0;
    private bool _isOpening;
    private bool _isClosingAnimated;
    private bool _allowClose;

    // Two-stage drag state:
    // Stage 1 (_isInternalReordering): floating ghost tile follows pointer while items live-shift to open/close gaps.
    // Stage 2 (_isOsDragging): native Windows OLE DoDragDropAsync once pointer leaves popup bounds.
    private Point? _dragStartPoint;
    private Point _dragPointerOffset;
    private PointerPressedEventArgs? _dragStartEventArgs;
    private PopupItemViewModel? _dragCandidateItem;
    private int _dragInitialIndex = -1;
    private bool _orderChangedDuringDrag;
    private bool _isInternalReordering;
    private bool _isOsDragging;
    private bool _suppressNextClick;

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
        PopupCard.RenderTransform = _contentScale;

        _animationTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(8)
        };
        _animationTimer.Tick += OnAnimationTick;

        _backdropWindow.DismissRequested += (_, _) => Dismiss();
        Deactivated += OnWindowDeactivated;

        // Tunnel handlers guarantee Esc works regardless of which child has focus,
        // and window-level pointer tracking keeps in-popup drag reordering smooth.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnWindowPointerMoved, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnWindowPointerReleased, RoutingStrategies.Tunnel);

        // Card-level drop handler catches external files dropped from Explorer/Desktop into the popup.
        PopupCard.AddHandler(DragDrop.DragOverEvent, OnCardDragOver);
        PopupCard.AddHandler(DragDrop.DropEvent, OnCardDrop);
    }

    public PopupViewModel ViewModel => _viewModel;

    public Func<string, Task>? RefreshRequested { get; set; }
    public Func<string, IReadOnlyList<string>, Task>? OrderSavedRequested { get; set; }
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
        ResetDragState();
        _pluginActions = pluginActions ?? [];
        _isOpening = true;
        _isClosingAnimated = false;
        PopupCard.IsHitTestVisible = true;

        PopupSizeMetrics metrics = _viewModel.LoadSnapshot(snapshot, iconSize, tokens);
        Resources["PopupHoverBrush"] = _viewModel.HoverBrush;
        Width = metrics.CardWidth;

        Screen? screen = Screens.ScreenFromPoint(new PixelPoint(cursorX, cursorY)) ?? Screens.Primary;
        _activeScaling = screen?.Scaling ?? 1.0;
        _lastCursorX = cursorX;
        _lastCursorY = cursorY;
        _lastScreenBounds = screen is not null
            ? new ScreenRect(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height)
            : new ScreenRect(0, 0, 1920, 1080);
        _lastWorkingArea = screen is not null
            ? new ScreenRect(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height)
            : _lastScreenBounds;

        // Dynamically clamp window & scroll area to the monitor's working area so bottom never clips.
        double workHeightDips = _lastWorkingArea.Height / _activeScaling;
        double maxWindowHeight = Math.Max(260.0, workHeightDips - 24.0);
        MaxHeight = maxWindowHeight;
        ItemsScrollViewer.MaxHeight = PopupSizeMetrics.ComputeMaxScrollHeight(workHeightDips);

        double estimatedHeight = Math.Min(
            maxWindowHeight,
            metrics.EstimateCardHeight(snapshot.VisibleItems.Count, ItemsScrollViewer.MaxHeight));
        UpdateTargetPosition(metrics.CardWidth, estimatedHeight);

        SetBackdropMode(acrylicEnabled: false);
        ApplyWindowFrame(opacity: 0.0, scale: MinScale, pixelY: _targetPixelY);

        // Show invisible click-catcher backdrop FIRST and underneath the popup window.
        ShowBackdrop();

        if (!IsVisible)
        {
            Show(_backdropWindow);
        }

        Activate();
        PopupCard.Focus();

        // After layout resolves actual height, re-clamp Y strictly inside working area before animating.
        Dispatcher.UIThread.Post(() =>
        {
            _isOpening = false;
            if (!IsVisible || _isClosingAnimated)
            {
                return;
            }

            double actualHeight = Bounds.Height > 10 ? Bounds.Height : DesiredSize.Height;
            if (actualHeight > 10)
            {
                UpdateTargetPosition(metrics.CardWidth, Math.Min(maxWindowHeight, actualHeight));
            }

            PopupCard.Focus();
            BeginOpenAnimation();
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
        ResetDragState();
        PopupSizeMetrics metrics = _viewModel.LoadSnapshot(snapshot, iconSize, tokens);
        Resources["PopupHoverBrush"] = _viewModel.HoverBrush;
        Width = metrics.CardWidth;

        double workHeightDips = _lastWorkingArea.Height / _activeScaling;
        double maxWindowHeight = Math.Max(260.0, workHeightDips - 24.0);
        MaxHeight = maxWindowHeight;
        ItemsScrollViewer.MaxHeight = PopupSizeMetrics.ComputeMaxScrollHeight(workHeightDips);

        Dispatcher.UIThread.Post(() =>
        {
            if (!IsVisible || _isClosingAnimated)
            {
                return;
            }

            double actualHeight = Bounds.Height > 10 ? Bounds.Height : DesiredSize.Height;
            if (actualHeight > 10)
            {
                UpdateTargetPosition(metrics.CardWidth, Math.Min(maxWindowHeight, actualHeight));
                Position = new PixelPoint(_targetPixelX, _targetPixelY);
            }
        }, DispatcherPriority.Render);

        StartIconLoading(iconExtractor, (int)Math.Ceiling(metrics.IconSize * _activeScaling));
    }

    public void Dismiss(bool immediate = false)
    {
        if (_isOsDragging)
        {
            return;
        }

        ResetDragState();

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
        if (_animationMode == AnimationMode.None && IsVisible)
        {
            ApplyNativeRoundedCorners();
        }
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
        ResetDragState();
        _backdropWindow.AllowCloseForShutdown();
        _backdropWindow.Close();
        _viewModel.Dispose();
        base.OnClosing(e);
    }

    private void UpdateTargetPosition(double cardWidth, double cardHeight)
    {
        PopupPlacement placement = PopupPositionCalculator.Calculate(
            _lastCursorX,
            _lastCursorY,
            _lastScreenBounds,
            _lastWorkingArea,
            _activeScaling,
            cardWidth,
            cardHeight);

        _targetPixelX = _lastScreenBounds.X + (int)Math.Round(placement.Left * _activeScaling);
        _targetPixelY = _lastScreenBounds.Y + (int)Math.Round(placement.Top * _activeScaling);

        // Pin RenderTransformOrigin directly to the cursor's relative point on the popup card
        // so it blooms out of (and collapses back into) the exact mouse/shortcut location.
        double cursorLocalX = (_lastCursorX - _targetPixelX) / _activeScaling;
        double cursorLocalY = (_lastCursorY - _targetPixelY) / _activeScaling;
        double originX = Math.Clamp(cursorLocalX / Math.Max(1.0, cardWidth), 0.0, 1.0);
        double originY = Math.Clamp(cursorLocalY / Math.Max(1.0, cardHeight), 0.0, 1.0);
        PopupCard.RenderTransformOrigin = new RelativePoint(originX, originY, RelativeUnit.Relative);
    }

    private void ShowBackdrop()
    {
        _backdropWindow.IsHitTestVisible = true;
        _backdropWindow.ShowCoveringScreen(
            new PixelPoint(_lastScreenBounds.X, _lastScreenBounds.Y),
            _lastScreenBounds.Width / _activeScaling,
            _lastScreenBounds.Height / _activeScaling);
    }

    private void SetBackdropMode(bool acrylicEnabled)
    {
        IntPtr hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

        if (acrylicEnabled)
        {
            PopupCard.CornerRadius = new CornerRadius(0);
            TransparencyLevelHint = AcrylicHint;
            ApplyNativeRoundedCorners();
        }
        else
        {
            TransparencyLevelHint = TransparentHint;
            WindowBackdropHelper.DisableAcrylicBackdrop(hwnd);
            PopupCard.CornerRadius = new CornerRadius(12);
        }
    }

    private void ApplyNativeRoundedCorners()
    {
        IntPtr hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        WindowBackdropHelper.ApplyRoundedCorners(hwnd);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismiss();
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (!_isOpening && !_isClosingAnimated && !_isOsDragging && IsVisible && !_backdropWindow.IsActive)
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

        PopupCard.Focus();
    }

    private void OnTileLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button)
        {
            button.AddHandler(PointerPressedEvent, OnTilePointerPressed, RoutingStrategies.Tunnel);
        }
    }

    private void OnTileUnloaded(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button)
        {
            button.RemoveHandler(PointerPressedEvent, OnTilePointerPressed);
        }
    }

    private void OnTilePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not PopupItemViewModel item)
        {
            return;
        }

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragStartPoint = e.GetPosition(this);
            _dragPointerOffset = e.GetPosition(button);
            _dragStartEventArgs = e;
            _dragCandidateItem = item;
            _dragInitialIndex = _viewModel.Items.IndexOf(item);
            _orderChangedDuringDrag = false;
            _suppressNextClick = false;
        }
    }

    private async void OnWindowPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isOsDragging || _dragCandidateItem is null)
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (_isInternalReordering)
            {
                await FinishInternalReorderAsync();
            }
            else
            {
                ResetDragState();
            }

            return;
        }

        Point pos = e.GetPosition(this);

        if (!_isInternalReordering)
        {
            if (_dragStartPoint is null)
            {
                return;
            }

            Vector delta = pos - _dragStartPoint.Value;
            if (Math.Abs(delta.X) < DragThresholdPx && Math.Abs(delta.Y) < DragThresholdPx)
            {
                return;
            }

            // Enter Stage 1: hide original tile into a soft placeholder slot & show floating ghost tile.
            _isInternalReordering = true;
            _suppressNextClick = true;
            _dragCandidateItem.IsBeingDragged = true;

            DragGhostImage.Source = _dragCandidateItem.IconBitmap;
            DragGhostLabel.Text = _dragCandidateItem.DisplayName;
            DragGhostCard.IsVisible = true;
        }

        // Move floating ghost tile smoothly with the mouse pointer.
        Point ghostLayerPos = e.GetPosition(DragGhostLayer);
        Canvas.SetLeft(DragGhostCard, ghostLayerPos.X - _dragPointerOffset.X);
        Canvas.SetTop(DragGhostCard, ghostLayerPos.Y - _dragPointerOffset.Y);

        // Check if pointer exited the popup bounds -> escalate to Stage 2: native OS drag-out!
        bool exitedPopup =
            pos.X < -DragOutExitMarginPx ||
            pos.Y < -DragOutExitMarginPx ||
            pos.X > Bounds.Width + DragOutExitMarginPx ||
            pos.Y > Bounds.Height + DragOutExitMarginPx;

        if (exitedPopup && _dragStartEventArgs is not null)
        {
            await EscalateToOsDragOutAsync(_dragCandidateItem, _dragStartEventArgs);
            return;
        }

        // Stage 1: live-shift items so a gap opens under the ghost and closes behind it!
        Button? hoveredTile = FindTileUnderPointer(pos);
        if (hoveredTile?.DataContext is PopupItemViewModel targetItem &&
            !ReferenceEquals(targetItem, _dragCandidateItem))
        {
            int fromIndex = _viewModel.Items.IndexOf(_dragCandidateItem);
            int toIndex = _viewModel.Items.IndexOf(targetItem);
            if (fromIndex >= 0 && toIndex >= 0 && fromIndex != toIndex)
            {
                _viewModel.Items.Move(fromIndex, toIndex);
                _orderChangedDuringDrag = true;
            }
        }
    }

    private async void OnWindowPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isInternalReordering)
        {
            e.Handled = true;
            await FinishInternalReorderAsync();
            return;
        }

        ResetDragState();
    }

    private async Task FinishInternalReorderAsync()
    {
        bool changed = _orderChangedDuringDrag;
        int initialIndex = _dragInitialIndex;
        PopupItemViewModel? draggedItem = _dragCandidateItem;

        ResetDragState();

        if (!changed || draggedItem is null)
        {
            return;
        }

        int finalIndex = _viewModel.Items.IndexOf(draggedItem);
        if (finalIndex == initialIndex)
        {
            return;
        }

        if (OrderSavedRequested is not null)
        {
            var orderedNames = _viewModel.Items
                .Select(i => Path.GetFileName(i.FullPath))
                .Where(n => !string.IsNullOrEmpty(n))
                .ToList();

            await OrderSavedRequested(_viewModel.FolderId, orderedNames);
        }
    }

    private async Task EscalateToOsDragOutAsync(PopupItemViewModel item, PointerPressedEventArgs triggerEvent)
    {
        ResetDragState();
        _isOsDragging = true;
        _suppressNextClick = true;

        // Hide backdrop so the user can drop directly onto Desktop or File Explorer.
        _backdropWindow.Hide();

        DragDropEffects result = DragDropEffects.None;
        try
        {
            // Do NOT wrap DataTransfer in `using`; Avalonia manages its lifecycle.
            var dragData = new DataTransfer();

            IStorageItem? storageItem = item.IsDirectory
                ? await StorageProvider.TryGetFolderFromPathAsync(item.FullPath)
                : await StorageProvider.TryGetFileFromPathAsync(item.FullPath);

            if (storageItem is not null)
            {
                dragData.Add(DataTransferItem.Create(DataFormat.File, storageItem));
                result = await DragDrop.DoDragDropAsync(triggerEvent, dragData, DragDropEffects.Move | DragDropEffects.Copy);
            }
        }
        catch
        {
            // Ignore platform drag cancellation/errors safely.
        }
        finally
        {
            _isOsDragging = false;

            if (IsVisible && !_isClosingAnimated)
            {
                ShowBackdrop();
                Activate();
                PopupCard.Focus();
            }
        }

        bool itemRemoved = !File.Exists(item.FullPath) && !Directory.Exists(item.FullPath);
        if ((result == DragDropEffects.Move || itemRemoved) && ItemDraggedOut is not null)
        {
            await ItemDraggedOut(_viewModel.FolderId);
        }
    }

    private Button? FindTileUnderPointer(Point windowPoint)
    {
        IInputElement? hit = this.InputHitTest(windowPoint);
        if (hit is not Visual visual)
        {
            return null;
        }

        Visual? current = visual;
        while (current is not null)
        {
            if (current is Button button && button.DataContext is PopupItemViewModel)
            {
                return button;
            }

            current = current.GetVisualParent();
        }

        return null;
    }

    private void ResetDragState()
    {
        if (_dragCandidateItem is not null)
        {
            _dragCandidateItem.IsBeingDragged = false;
        }

        DragGhostCard.IsVisible = false;
        DragGhostImage.Source = null;

        _dragStartPoint = null;
        _dragStartEventArgs = null;
        _dragCandidateItem = null;
        _dragInitialIndex = -1;
        _orderChangedDuringDrag = false;
        _isInternalReordering = false;
    }

    private void OnCardDragOver(object? sender, DragEventArgs e)
    {
        if (!_isOsDragging && e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
        }
    }

    private async void OnCardDrop(object? sender, DragEventArgs e)
    {
        if (_isOsDragging)
        {
            e.Handled = true;
            return;
        }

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
        SetBackdropMode(acrylicEnabled: false);
        _animStartOpacity = 0.0;
        _animStartScale = MinScale;
        ApplyWindowFrame(_animStartOpacity, _animStartScale, _targetPixelY);
        _animationStopwatch.Restart();
        _animationTimer.Start();
    }

    private void BeginCloseAnimation()
    {
        _animationMode = AnimationMode.Closing;
        _isClosingAnimated = true;
        PopupCard.IsHitTestVisible = false;
        // Keep _backdropWindow visible until CompleteDismiss()!
        // Because _backdropWindow is the Win32 owner of PopupOverlayWindow, hiding it early
        // would instantly hide PopupOverlayWindow before the close animation can render.
        _backdropWindow.IsHitTestVisible = false;
        CancelIconLoading();

        // Switch off DWM Acrylic before shrinking so the full-size blur box doesn't linger.
        SetBackdropMode(acrylicEnabled: false);

        _animStartOpacity = Opacity;
        _animStartScale = _contentScale.ScaleX;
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

            double scale = Lerp(MinScale, 1.0, eased);
            double opacity = ComputeOpacityForScale(scale);

            ApplyWindowFrame(opacity, scale, _targetPixelY);

            if (t >= 1.0)
            {
                ApplyWindowFrame(1.0, 1.0, _targetPixelY);
                StopAnimation();
                SetBackdropMode(acrylicEnabled: true);
            }
        }
        else if (_animationMode == AnimationMode.Closing)
        {
            double t = Math.Clamp(elapsed / CloseDurationMs, 0.0, 1.0);
            double eased = EaseInCubic(t);

            double scale = Lerp(_animStartScale, MinScale, eased);
            double opacity = Math.Min(_animStartOpacity, ComputeOpacityForScale(scale));

            ApplyWindowFrame(opacity, scale, _targetPixelY);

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

    private static double ComputeOpacityForScale(double scale) =>
        Math.Clamp((scale - MinScale) / (FullOpacityScale - MinScale), 0.0, 1.0);

    private void CompleteDismiss()
    {
        StopAnimation();
        CancelIconLoading();
        ResetDragState();
        _isClosingAnimated = false;
        PopupCard.IsHitTestVisible = true;

        if (IsVisible)
        {
            Hide();
        }

        _backdropWindow.IsHitTestVisible = true;
        _backdropWindow.Hide();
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
