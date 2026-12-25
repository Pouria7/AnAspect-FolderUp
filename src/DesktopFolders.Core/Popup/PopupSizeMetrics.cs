using DesktopFolders.Core.Models;

namespace DesktopFolders.Core.Popup;

/// <summary>
/// Layout geometry metrics corresponding to each <see cref="PopupIconSize"/> option.
/// </summary>
public readonly record struct PopupSizeMetrics(
    double IconSize,
    double TileWidth,
    double TileHeight,
    int Columns,
    double CardWidth)
{
    public static PopupSizeMetrics FromSize(PopupIconSize size) => size switch
    {
        // CardWidth = Columns * (TileWidth + 8px margin) + 28px card padding + 16px scrollbar allowance
        PopupIconSize.Small => new PopupSizeMetrics(IconSize: 32, TileWidth: 82, TileHeight: 88, Columns: 4, CardWidth: 404),
        PopupIconSize.Large => new PopupSizeMetrics(IconSize: 56, TileWidth: 114, TileHeight: 120, Columns: 3, CardWidth: 410),
        _ => new PopupSizeMetrics(IconSize: 44, TileWidth: 98, TileHeight: 104, Columns: 4, CardWidth: 468)
    };

    public static double ComputeMaxScrollHeight(double workingAreaHeightDips, double edgeMargin = 12.0)
    {
        const double chromeHeight = 132.0; // header + footer + paddings + spacing
        return Math.Clamp(workingAreaHeightDips - (edgeMargin * 2.0) - chromeHeight, 120.0, 448.0);
    }

    public double EstimateCardHeight(int itemCount, double maxGridHeight = 448.0)
    {
        const double headerAndFooterAndPadding = 132.0;
        if (itemCount <= 0)
        {
            return headerAndFooterAndPadding + 88.0;
        }

        int rows = (int)Math.Ceiling(itemCount / (double)Columns);
        double gridHeight = Math.Min(maxGridHeight, rows * (TileHeight + 8.0));
        return headerAndFooterAndPadding + gridHeight;
    }
}
