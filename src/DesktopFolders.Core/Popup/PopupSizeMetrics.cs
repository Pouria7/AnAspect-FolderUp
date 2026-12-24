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
        PopupIconSize.Small => new PopupSizeMetrics(IconSize: 32, TileWidth: 76, TileHeight: 78, Columns: 4, CardWidth: 356),
        PopupIconSize.Large => new PopupSizeMetrics(IconSize: 56, TileWidth: 108, TileHeight: 110, Columns: 3, CardWidth: 380),
        _ => new PopupSizeMetrics(IconSize: 44, TileWidth: 92, TileHeight: 94, Columns: 4, CardWidth: 420)
    };

    public double EstimateCardHeight(int itemCount, double maxGridHeight = 380)
    {
        const double headerAndFooterAndPadding = 122; // header + padding + footer + borders
        if (itemCount <= 0)
        {
            return headerAndFooterAndPadding + 88;
        }

        int rows = (int)Math.Ceiling(itemCount / (double)Columns);
        double gridHeight = Math.Min(maxGridHeight, rows * (TileHeight + 6));
        return headerAndFooterAndPadding + gridHeight;
    }
}
