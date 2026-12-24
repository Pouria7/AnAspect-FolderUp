using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesktopFolders.Core.Ipc;
using DesktopFolders.Core.Models;

namespace DesktopFolders.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    [ObservableProperty]
    private string _statusText = "Tray host running";

    [ObservableProperty]
    private string _pipeName = IpcConstants.PipeName;

    [ObservableProperty]
    private string _configPath = string.Empty;

    [ObservableProperty]
    private int _loadedPluginCount;

    [ObservableProperty]
    private int _managedFolderCount;

    [ObservableProperty]
    private PopupIconSize _previewIconSize = PopupIconSize.Medium;

    public IReadOnlyList<PopupIconSize> AvailableIconSizes { get; } =
        [PopupIconSize.Small, PopupIconSize.Medium, PopupIconSize.Large];

    public ObservableCollection<string> IpcLogEntries { get; } = [];

    public void RecordIpcEvent(IpcMessage message)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
        string details = message.Command switch
        {
            IpcCommandType.OpenPopup =>
                $"folder='{message.FolderId ?? "(none)"}' cursor=({message.CursorX}, {message.CursorY})",
            IpcCommandType.MoveFiles =>
                $"folder='{message.FolderId ?? "(none)"}' files={message.DroppedPaths?.Count ?? 0}",
            _ => $"cursor=({message.CursorX}, {message.CursorY})"
        };

        IpcLogEntries.Insert(0, $"[{timestamp}] {message.Command} — {details}");

        const int maxEntries = 200;
        while (IpcLogEntries.Count > maxEntries)
        {
            IpcLogEntries.RemoveAt(IpcLogEntries.Count - 1);
        }
    }

    public void RecordInfo(string text)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
        IpcLogEntries.Insert(0, $"[{timestamp}] INFO — {text}");
    }

    [RelayCommand]
    private void ClearLog()
    {
        IpcLogEntries.Clear();
    }
}
