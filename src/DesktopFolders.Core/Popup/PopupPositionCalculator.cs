namespace DesktopFolders.Core.Popup;

/// <summary>
/// Physical pixel rectangle matching monitor bounds or working area.
/// </summary>
public readonly record struct ScreenRect(int X, int Y, int Width, int Height);

/// <summary>
/// Calculated overlay-local DIP coordinates for placing the popup card.
/// </summary>
public readonly record struct PopupPlacement(double Left, double Top);

/// <summary>
/// Calculates cursor-anchored popup placement clamped safely inside the monitor's working area.
/// </summary>
public static class PopupPositionCalculator
{
    public static PopupPlacement Calculate(
        int cursorX,
        int cursorY,
        ScreenRect screenBounds,
        ScreenRect workingArea,
        double scaling,
        double cardWidth,
        double cardHeight,
        double edgeMargin = 12.0)
    {
        double safeScale = Math.Max(0.5, scaling);

        double localCursorX = (cursorX - screenBounds.X) / safeScale;
        double localCursorY = (cursorY - screenBounds.Y) / safeScale;

        double workLeft = (workingArea.X - screenBounds.X) / safeScale;
        double workTop = (workingArea.Y - screenBounds.Y) / safeScale;
        double workRight = workLeft + (workingArea.Width / safeScale);
        double workBottom = workTop + (workingArea.Height / safeScale);

        double desiredLeft = localCursorX - (cardWidth * 0.5);
        double desiredTop = localCursorY - (cardHeight * 0.5);

        double minLeft = workLeft + edgeMargin;
        double maxLeft = workRight - edgeMargin - cardWidth;
        double left = minLeft <= maxLeft
            ? Math.Clamp(desiredLeft, minLeft, maxLeft)
            : workLeft + ((workRight - workLeft - cardWidth) * 0.5);

        double minTop = workTop + edgeMargin;
        double maxTop = workBottom - edgeMargin - cardHeight;
        double top = minTop <= maxTop
            ? Math.Clamp(desiredTop, minTop, maxTop)
            : workTop + ((workBottom - workTop - cardHeight) * 0.5);

        return new PopupPlacement(Math.Round(left, 1), Math.Round(top, 1));
    }
}
