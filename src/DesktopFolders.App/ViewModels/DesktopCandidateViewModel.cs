namespace DesktopFolders.App.ViewModels;

/// <summary>
/// Represents an unconverted visible folder found on the user's Desktop for 1-click conversion.
/// </summary>
public sealed record DesktopCandidateViewModel(string FullPath, string Name);
