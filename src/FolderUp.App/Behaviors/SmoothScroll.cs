using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace FolderUp.App.Behaviors;

/// <summary>
/// Provides frame-rate-independent smooth mouse-wheel scrolling for any <see cref="ScrollViewer"/>
/// via an attached property without introducing external dependencies.
/// </summary>
public static class SmoothScroll
{
    private const double PixelsPerWheelNotch = 72.0;
    private const double SmoothingSpeed = 14.0;
    private const double SnapThresholdPx = 0.35;

    private static readonly ConditionalWeakTable<ScrollViewer, ScrollController> Controllers = new();

    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<ScrollViewer, bool>("IsEnabled", typeof(SmoothScroll));

    static SmoothScroll()
    {
        IsEnabledProperty.Changed.AddClassHandler<ScrollViewer>(OnIsEnabledChanged);
    }

    public static bool GetIsEnabled(ScrollViewer element) => element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(ScrollViewer element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(ScrollViewer scrollViewer, AvaloniaPropertyChangedEventArgs e)
    {
        bool enabled = e.GetNewValue<bool>();
        if (enabled)
        {
            if (!Controllers.TryGetValue(scrollViewer, out ScrollController? existing))
            {
                var controller = new ScrollController(scrollViewer);
                Controllers.Add(scrollViewer, controller);
                controller.Attach();
            }
            else
            {
                existing.Attach();
            }
        }
        else if (Controllers.TryGetValue(scrollViewer, out ScrollController? controller))
        {
            controller.Detach();
            Controllers.Remove(scrollViewer);
        }
    }

    private sealed class ScrollController
    {
        private readonly ScrollViewer _scrollViewer;
        private readonly DispatcherTimer _timer;
        private readonly Stopwatch _stopwatch = new();

        private bool _attached;
        private double _targetY;

        public ScrollController(ScrollViewer scrollViewer)
        {
            _scrollViewer = scrollViewer;
            _timer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(8)
            };
            _timer.Tick += OnTick;
        }

        public void Attach()
        {
            if (_attached)
            {
                return;
            }

            _attached = true;
            _scrollViewer.AddHandler(InputElement.PointerWheelChangedEvent, OnWheelChanged, RoutingStrategies.Tunnel);
            _scrollViewer.DetachedFromVisualTree += OnDetached;
        }

        public void Detach()
        {
            if (!_attached)
            {
                return;
            }

            _attached = false;
            Stop();
            _scrollViewer.RemoveHandler(InputElement.PointerWheelChangedEvent, OnWheelChanged);
            _scrollViewer.DetachedFromVisualTree -= OnDetached;
        }

        private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            Stop();
        }

        private void OnWheelChanged(object? sender, PointerWheelEventArgs e)
        {
            if (Math.Abs(e.Delta.Y) < double.Epsilon ||
                e.KeyModifiers.HasFlag(KeyModifiers.Shift) ||
                _scrollViewer.ScrollBarMaximum.Y <= 0)
            {
                return;
            }

            if (!_timer.IsEnabled)
            {
                _targetY = _scrollViewer.Offset.Y;
                _stopwatch.Restart();
            }

            double nextTarget = _targetY - (e.Delta.Y * PixelsPerWheelNotch);
            _targetY = Math.Clamp(nextTarget, 0.0, _scrollViewer.ScrollBarMaximum.Y);
            e.Handled = true;

            if (!_timer.IsEnabled)
            {
                _timer.Start();
            }
        }

        private void OnTick(object? sender, EventArgs e)
        {
            double dt = Math.Clamp(_stopwatch.Elapsed.TotalSeconds, 0.001, 0.05);
            _stopwatch.Restart();

            double maxY = _scrollViewer.ScrollBarMaximum.Y;
            if (maxY <= 0)
            {
                Stop();
                return;
            }

            _targetY = Math.Clamp(_targetY, 0.0, maxY);
            double currentY = _scrollViewer.Offset.Y;
            double diff = _targetY - currentY;

            if (Math.Abs(diff) <= SnapThresholdPx)
            {
                _scrollViewer.Offset = new Vector(_scrollViewer.Offset.X, _targetY);
                Stop();
                return;
            }

            double alpha = 1.0 - Math.Exp(-SmoothingSpeed * dt);
            double nextY = currentY + (diff * alpha);
            _scrollViewer.Offset = new Vector(_scrollViewer.Offset.X, nextY);
        }

        private void Stop()
        {
            _timer.Stop();
            _stopwatch.Stop();
        }
    }
}
