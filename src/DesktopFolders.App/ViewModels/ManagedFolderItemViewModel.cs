using CommunityToolkit.Mvvm.ComponentModel;
using DesktopFolders.Core.Models;

namespace DesktopFolders.App.ViewModels;

/// <summary>
/// ViewModel representing a managed dynamic folder card inside the Main Configuration App.
/// Supports inline renaming without modal dialogs.
/// </summary>
public sealed partial class ManagedFolderItemViewModel : ObservableObject
{
    public ManagedFolderItemViewModel(ManagedFolder folder)
    {
        Id = folder.Id;
        DisplayName = folder.DisplayName;
        OriginalFolderPath = folder.OriginalFolderPath;
        ShortcutPath = folder.ShortcutPath;
        Status = folder.Status;
        IsOrphaned = folder.Status == ManagedFolderStatus.Orphaned;
        LastUpdatedLabel = folder.LastIconUpdatedUtc.HasValue
            ? $"Icon updated {folder.LastIconUpdatedUtc.Value.ToLocalTime():MMM d, HH:mm}"
            : "Icon pending";
        _editableName = folder.DisplayName;
    }

    public string Id { get; }
    public string DisplayName { get; }
    public string OriginalFolderPath { get; }
    public string ShortcutPath { get; }
    public ManagedFolderStatus Status { get; }
    public bool IsOrphaned { get; }
    public string LastUpdatedLabel { get; }

    [ObservableProperty]
    private string _editableName;

    [ObservableProperty]
    private bool _isRenaming;
}
