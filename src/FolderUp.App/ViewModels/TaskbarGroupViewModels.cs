using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FolderUp.Plugins.Taskbar.Models;

namespace FolderUp.App.ViewModels;

public sealed class TaskbarEntryViewModel
{
    public TaskbarEntryViewModel(string fullPath)
    {
        FullPath = fullPath;
        FileName = Path.GetFileName(fullPath);
        DisplayName = fullPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(fullPath)
            : FileName;
    }

    public string FullPath { get; }
    public string FileName { get; }
    public string DisplayName { get; }
}

public sealed partial class TaskbarGroupItemViewModel : ObservableObject
{
    public TaskbarGroupItemViewModel(TaskbarGroup group, IReadOnlyList<string> itemPaths)
    {
        Id = group.Id;
        Name = group.Name;
        FolderPath = group.FolderPath;
        ShortcutPath = group.ShortcutPath;
        CurrentIconPath = group.CurrentIconPath;

        foreach (string path in itemPaths)
        {
            Items.Add(new TaskbarEntryViewModel(path));
        }

        ItemCount = Items.Count;
        ItemsSubtitle = ItemCount == 1 ? "1 item" : $"{ItemCount} items";
    }

    public string Id { get; }
    public string Name { get; }
    public string FolderPath { get; }
    public string ShortcutPath { get; }
    public string? CurrentIconPath { get; }
    public int ItemCount { get; }
    public string ItemsSubtitle { get; }

    public ObservableCollection<TaskbarEntryViewModel> Items { get; } = [];
}
