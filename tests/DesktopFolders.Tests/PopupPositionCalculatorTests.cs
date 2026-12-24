using DesktopFolders.Core.Popup;

namespace DesktopFolders.Tests;

public sealed class PopupPositionCalculatorTests
{
    [Fact]
    public void Calculate_CenterOfPrimaryMonitor_CentersOnCursor()
    {
        var bounds = new ScreenRect(0, 0, 1920, 1080);
        var workArea = new ScreenRect(0, 0, 1920, 1032);

        PopupPlacement placement = PopupPositionCalculator.Calculate(
            cursorX: 960,
            cursorY: 540,
            screenBounds: bounds,
            workingArea: workArea,
            scaling: 1.0,
            cardWidth: 420,
            cardHeight: 300);

        Assert.Equal(750, placement.Left);
        Assert.Equal(390, placement.Top);
    }

    [Fact]
    public void Calculate_NearBottomRightTaskbar_ClampsInsideWorkingArea()
    {
        var bounds = new ScreenRect(0, 0, 1920, 1080);
        var workArea = new ScreenRect(0, 0, 1920, 1032);

        PopupPlacement placement = PopupPositionCalculator.Calculate(
            cursorX: 1900,
            cursorY: 1020,
            screenBounds: bounds,
            workingArea: workArea,
            scaling: 1.0,
            cardWidth: 420,
            cardHeight: 300,
            edgeMargin: 12);

        Assert.Equal(1920 - 12 - 420, placement.Left);
        Assert.Equal(1032 - 12 - 300, placement.Top);
    }

    [Fact]
    public void Calculate_NearTopLeftOrigin_ClampsToEdgeMargin()
    {
        var bounds = new ScreenRect(0, 0, 1920, 1080);
        var workArea = new ScreenRect(0, 0, 1920, 1032);

        PopupPlacement placement = PopupPositionCalculator.Calculate(
            cursorX: 0,
            cursorY: 0,
            screenBounds: bounds,
            workingArea: workArea,
            scaling: 1.0,
            cardWidth: 420,
            cardHeight: 300,
            edgeMargin: 12);

        Assert.Equal(12, placement.Left);
        Assert.Equal(12, placement.Top);
    }

    [Fact]
    public void Calculate_HighDpiScaling_ConvertsPhysicalPixelsToDips()
    {
        var bounds = new ScreenRect(0, 0, 2560, 1440);
        var workArea = new ScreenRect(0, 0, 2560, 1380);

        PopupPlacement placement = PopupPositionCalculator.Calculate(
            cursorX: 1280,
            cursorY: 720,
            screenBounds: bounds,
            workingArea: workArea,
            scaling: 1.5,
            cardWidth: 400,
            cardHeight: 300);

        double expectedLeft = Math.Round((1280 / 1.5) - 200, 1);
        double expectedTop = Math.Round((720 / 1.5) - 150, 1);
        Assert.Equal(expectedLeft, placement.Left);
        Assert.Equal(expectedTop, placement.Top);
    }

    [Fact]
    public void Calculate_SecondaryMonitorWithNegativeX_ComputesLocalCoordinates()
    {
        var bounds = new ScreenRect(-1920, 0, 1920, 1080);
        var workArea = new ScreenRect(-1920, 0, 1920, 1040);

        PopupPlacement placement = PopupPositionCalculator.Calculate(
            cursorX: -960,
            cursorY: 540,
            screenBounds: bounds,
            workingArea: workArea,
            scaling: 1.0,
            cardWidth: 420,
            cardHeight: 300);

        Assert.Equal(750, placement.Left);
        Assert.Equal(390, placement.Top);
    }
}
