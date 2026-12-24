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
        PopupIconSize.Small => new PopupSizeMetrics(IconSize: 32, TileWidth: 82, TileHeight: 88, Columns: 4, CardWidth: 380),
        PopupIconSize.Large => new PopupSizeMetrics(IconSize: 56, TileWidth: 114, TileHeight: 120, Columns: 3, CardWidth: 402),
        _ => new PopupSizeMetrics(IconSize: 44, TileWidth: 98, TileHeight: 104, Columns: 4, CardWidth: 448)
    };

    public double EstimateCardHeight(int itemCount, double maxGridHeight = 448)
    {
        const double headerAndFooterAndPadding = 122; // header + padding + footer + borders
        if (itemCount <= 0)
        {
            return headerAndFooterAndPadding + 88;
        }

        int rows = (int)Math.Ceiling(itemCount / (double)Columns);
        double gridHeight = Math.Min(maxGridHeight, rows * (TileHeight + 8));
        return headerAndFooterAndPadding + gridHeight;
    }
}
