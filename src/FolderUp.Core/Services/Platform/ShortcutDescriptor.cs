namespace FolderUp.Core.Services.Platform;

/// <summary>
/// Parameters used to create or update a Windows <c>.lnk</c> shortcut file.
/// </summary>
public sealed record ShortcutDescriptor(
    string ShortcutPath,
    string TargetPath,
    string Arguments,
    string? WorkingDirectory = null,
    string? IconPath = null,
    int IconIndex = 0,
    string? Description = null,
    string? AppUserModelId = null,
    string? ShellParsingName = null);
