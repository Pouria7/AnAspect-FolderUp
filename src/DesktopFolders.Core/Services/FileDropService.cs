namespace DesktopFolders.Core.Services;

/// <summary>
/// Summary of a drag-and-drop move operation into a managed folder.
/// </summary>
public sealed record FileDropResult(
    int MovedCount,
    int FailedCount,
    IReadOnlyList<string> MovedPaths,
    IReadOnlyList<string> Errors);

/// <summary>
/// Safely moves files and directories dropped onto a managed folder shortcut into its hidden target folder,
/// handling name collisions and cross-volume moves.
/// </summary>
public sealed class FileDropService
{
    public FileDropResult MoveItems(string targetFolderPath, IReadOnlyList<string> sourcePaths)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetFolderPath);

        if (sourcePaths is null || sourcePaths.Count == 0)
        {
            return new FileDropResult(0, 0, [], []);
        }

        string fullTarget = Path.GetFullPath(targetFolderPath);
        if (!Directory.Exists(fullTarget))
        {
            return new FileDropResult(0, sourcePaths.Count, [], [$"Target folder does not exist: {fullTarget}"]);
        }

        List<string> moved = [];
        List<string> errors = [];

        foreach (string rawSource in sourcePaths)
        {
            if (string.IsNullOrWhiteSpace(rawSource))
            {
                continue;
            }

            try
            {
                string fullSource = Path.GetFullPath(rawSource);
                bool isFile = File.Exists(fullSource);
                bool isDirectory = !isFile && Directory.Exists(fullSource);

                if (!isFile && !isDirectory)
                {
                    errors.Add($"Source not found: {rawSource}");
                    continue;
                }

                string? sourceParent = Path.GetDirectoryName(fullSource.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (sourceParent is not null &&
                    PathsEqual(sourceParent, fullTarget))
                {
                    // Already inside the target folder; skip silently.
                    continue;
                }

                if (isDirectory && IsSameOrSubPath(fullTarget, fullSource))
                {
                    errors.Add($"Cannot move a folder into itself or a subfolder: {fullSource}");
                    continue;
                }

                string destination = ResolveUniqueDestinationPath(fullTarget, fullSource, isDirectory);

                if (isFile)
                {
                    MoveFileWithCrossVolumeFallback(fullSource, destination);
                }
                else
                {
                    MoveDirectoryWithCrossVolumeFallback(fullSource, destination);
                }

                moved.Add(destination);
            }
            catch (Exception ex)
            {
                errors.Add($"Failed to move '{rawSource}': {ex.Message}");
            }
        }

        return new FileDropResult(moved.Count, errors.Count, moved, errors);
    }

    private static string ResolveUniqueDestinationPath(string targetFolder, string sourcePath, bool isDirectory)
    {
        string name = Path.GetFileName(sourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string candidate = Path.Combine(targetFolder, name);

        if (!File.Exists(candidate) && !Directory.Exists(candidate))
        {
            return candidate;
        }

        string baseName = isDirectory ? name : Path.GetFileNameWithoutExtension(name);
        string extension = isDirectory ? string.Empty : Path.GetExtension(name);

        for (int index = 1; index < 10_000; index++)
        {
            string numberedName = $"{baseName} ({index}){extension}";
            string numberedCandidate = Path.Combine(targetFolder, numberedName);
            if (!File.Exists(numberedCandidate) && !Directory.Exists(numberedCandidate))
            {
                return numberedCandidate;
            }
        }

        throw new IOException($"Could not find an available filename for '{name}' in '{targetFolder}'.");
    }

    private static void MoveFileWithCrossVolumeFallback(string source, string destination)
    {
        try
        {
            File.Move(source, destination);
        }
        catch (IOException) when (!HaveSameRoot(source, destination))
        {
            File.Copy(source, destination, overwrite: false);
            File.Delete(source);
        }
    }

    private static void MoveDirectoryWithCrossVolumeFallback(string source, string destination)
    {
        try
        {
            Directory.Move(source, destination);
        }
        catch (IOException) when (!HaveSameRoot(source, destination))
        {
            CopyDirectoryRecursive(source, destination);
            Directory.Delete(source, recursive: true);
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);

        foreach (string file in Directory.EnumerateFiles(sourceDir))
        {
            string destFile = Path.Combine(destinationDir, Path.GetFileName(file));
            File.Copy(file, destFile, overwrite: false);
        }

        foreach (string subDir in Directory.EnumerateDirectories(sourceDir))
        {
            string destSubDir = Path.Combine(destinationDir, Path.GetFileName(subDir));
            CopyDirectoryRecursive(subDir, destSubDir);
        }
    }

    private static bool HaveSameRoot(string pathA, string pathB)
    {
        return string.Equals(
            Path.GetPathRoot(pathA),
            Path.GetPathRoot(pathB),
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool PathsEqual(string pathA, string pathB)
    {
        string a = Path.GetFullPath(pathA).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string b = Path.GetFullPath(pathB).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSameOrSubPath(string candidatePath, string basePath)
    {
        string candidate = Path.GetFullPath(candidatePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string parent = Path.GetFullPath(basePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (string.Equals(candidate, parent, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string parentWithSep = parent + Path.DirectorySeparatorChar;
        return candidate.StartsWith(parentWithSep, StringComparison.OrdinalIgnoreCase);
    }
}
