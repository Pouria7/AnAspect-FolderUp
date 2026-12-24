using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using DesktopFolders.Abstractions.Theming;
using DesktopFolders.Core.Models;
using DesktopFolders.Core.Popup;

namespace DesktopFolders.App.ViewModels;

/// <summary>
/// ViewModel backing the instant dynamic folder popup card.
/// </summary>
public sealed partial class PopupViewModel : ObservableObject, IDisposable
{
    [ObservableProperty]
    private string _folderId = string.Empty;

    [ObservableProperty]
    private string _folderTitle = string.Empty;

    [ObservableProperty]
    private string _folderPath = string.Empty;

    [ObservableProperty]
    private string _itemCountLabel = "0 items";

    [ObservableProperty]
    private string _showMoreLabel = "Open in Explorer";

    [ObservableProperty]
    private bool _hasItems;

    [ObservableProperty]
    private bool _hasOverflow;

    [ObservableProperty]
    private double _iconSize = 44;

    [ObservableProperty]
    private double _tileWidth = 92;

    [ObservableProperty]
    private double _tileHeight = 94;

    [ObservableProperty]
    private double _cardWidth = 420;

    [ObservableProperty]
    private CornerRadius _cardCornerRadius = new(12);

    [ObservableProperty]
    private IBrush _cardBackground = new SolidColorBrush(Color.Parse("#EB1F2229"));

    [ObservableProperty]
    private IBrush _cardBorder = new SolidColorBrush(Color.Parse("#44FFFFFF"));

    [ObservableProperty]
    private IBrush _primaryTextBrush = new SolidColorBrush(Color.Parse("#F5F7FA"));

    [ObservableProperty]
    private IBrush _secondaryTextBrush = new SolidColorBrush(Color.Parse("#B5BCC9"));

    [ObservableProperty]
    private IBrush _hoverBrush = new SolidColorBrush(Color.Parse("#26FFFFFF"));

    public ObservableCollection<PopupItemViewModel> Items { get; } = [];

    public PopupSizeMetrics LoadSnapshot(
        FolderContentSnapshot snapshot,
        PopupIconSize iconSize,
        PopupThemeTokens tokens)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(tokens);

        ClearAndDisposeItems();

        PopupSizeMetrics metrics = PopupSizeMetrics.FromSize(iconSize);
        IconSize = metrics.IconSize;
        TileWidth = metrics.TileWidth;
        TileHeight = metrics.TileHeight;
        CardWidth = metrics.CardWidth;

        ApplyThemeTokens(tokens);

        FolderId = snapshot.FolderId;
        FolderTitle = snapshot.DisplayName;
        FolderPath = snapshot.FolderPath;
        HasOverflow = snapshot.HasOverflow;
        ItemCountLabel = snapshot.TotalItemCount == 1 ? "1 item" : $"{snapshot.TotalItemCount} items";
        ShowMoreLabel = snapshot.HasOverflow
            ? $"Show more ({snapshot.TotalItemCount - snapshot.VisibleItems.Count} more) · Open in Explorer"
            : "Open in Explorer";

        foreach (PopupItemInfo info in snapshot.VisibleItems)
        {
            Items.Add(new PopupItemViewModel(info.FullPath, info.DisplayName, info.IsDirectory));
        }

        HasItems = Items.Count > 0;
        return metrics;
    }

    public void ApplyThemeTokens(PopupThemeTokens tokens)
    {
        CardBackground = ParseBrush(tokens.BackgroundHex, "#EB1F2229");
        CardBorder = ParseBrush(tokens.BorderHex, "#44FFFFFF");
        PrimaryTextBrush = ParseBrush(tokens.TextPrimaryHex, "#F5F7FA");
        SecondaryTextBrush = ParseBrush(tokens.TextSecondaryHex, "#B5BCC9");
        HoverBrush = ParseBrush(tokens.HoverHex, "#26FFFFFF");
        CardCornerRadius = new CornerRadius(Math.Max(0, tokens.CornerRadius));
    }

    public void ClearAndDisposeItems()
    {
        foreach (PopupItemViewModel item in Items)
        {
            item.Dispose();
        }

        Items.Clear();
        HasItems = false;
    }

    public void Dispose()
    {
        ClearAndDisposeItems();
    }

    private static IBrush ParseBrush(string hex, string fallbackHex)
    {
        return Color.TryParse(hex, out Color color)
            ? new SolidColorBrush(color)
            : new SolidColorBrush(Color.Parse(fallbackHex));
    }
}
