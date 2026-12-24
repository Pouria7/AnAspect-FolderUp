using DesktopFolders.Core.Popup;

namespace DesktopFolders.Tests;

public sealed class FolderContentServiceTests : IDisposable
{
    private readonly string _tempDir;

    public FolderContentServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FolderUpPopupContent_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void LoadSnapshot_SortsDirectoriesFirst_ExcludesHiddenAndDesktopIni_AndFlagsOverflow()
    {
        Directory.CreateDirectory(Path.Combine(_tempDir, "ZetaFolder"));
        Directory.CreateDirectory(Path.Combine(_tempDir, "AlphaFolder"));
        File.WriteAllText(Path.Combine(_tempDir, "b.txt"), "b");
        File.WriteAllText(Path.Combine(_tempDir, "a.txt"), "a");
        File.WriteAllText(Path.Combine(_tempDir, "c.txt"), "c");
        File.WriteAllText(Path.Combine(_tempDir, "desktop.ini"), "ignored");

        string hiddenPath = Path.Combine(_tempDir, "secret.txt");
        File.WriteAllText(hiddenPath, "hidden");
        File.SetAttributes(hiddenPath, FileAttributes.Hidden | FileAttributes.System);

        var service = new FolderContentService();
        FolderContentSnapshot snapshot = service.LoadSnapshot("id-1", "Sample", _tempDir, maxVisibleItems: 3);

        Assert.Equal("id-1", snapshot.FolderId);
        Assert.Equal("Sample", snapshot.DisplayName);
        Assert.Equal(5, snapshot.TotalItemCount);
        Assert.True(snapshot.HasOverflow);
        Assert.Equal(3, snapshot.VisibleItems.Count);
        Assert.Equal(["AlphaFolder", "ZetaFolder", "a.txt"], snapshot.VisibleItems.Select(i => i.DisplayName));
    }

    [Fact]
    public void LoadSnapshot_EmptyFolder_ReturnsEmptyWithoutOverflow()
    {
        var service = new FolderContentService();

        FolderContentSnapshot snapshot = service.LoadSnapshot("empty", "Empty", _tempDir, maxVisibleItems: 12);

        Assert.Equal(0, snapshot.TotalItemCount);
        Assert.Empty(snapshot.VisibleItems);
        Assert.False(snapshot.HasOverflow);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            foreach (string file in Directory.EnumerateFiles(_tempDir))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
