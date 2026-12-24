using DesktopFolders.Core.Services;

namespace DesktopFolders.Tests;

public sealed class FileDropServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _sourceDir;
    private readonly string _targetDir;

    public FileDropServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FolderUpDrop_{Guid.NewGuid():N}");
        _sourceDir = Path.Combine(_tempDir, "source");
        _targetDir = Path.Combine(_tempDir, "target");
        Directory.CreateDirectory(_sourceDir);
        Directory.CreateDirectory(_targetDir);
    }

    [Fact]
    public void MoveItems_MovesFilesAndResolvesNameCollisions()
    {
        string existing = Path.Combine(_targetDir, "report.txt");
        File.WriteAllText(existing, "original");

        string file1 = Path.Combine(_sourceDir, "report.txt");
        string file2 = Path.Combine(_sourceDir, "notes.md");
        File.WriteAllText(file1, "incoming-1");
        File.WriteAllText(file2, "notes");

        var service = new FileDropService();
        FileDropResult result = service.MoveItems(_targetDir, [file1, file2]);

        Assert.Equal(2, result.MovedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal("original", File.ReadAllText(existing));
        Assert.Equal("incoming-1", File.ReadAllText(Path.Combine(_targetDir, "report (1).txt")));
        Assert.Equal("notes", File.ReadAllText(Path.Combine(_targetDir, "notes.md")));
        Assert.False(File.Exists(file1));
        Assert.False(File.Exists(file2));
    }

    [Fact]
    public void MoveItems_MovesDirectoryAndResolvesCollision()
    {
        string existingDir = Path.Combine(_targetDir, "Assets");
        Directory.CreateDirectory(existingDir);
        File.WriteAllText(Path.Combine(existingDir, "keep.txt"), "keep");

        string incomingDir = Path.Combine(_sourceDir, "Assets");
        Directory.CreateDirectory(incomingDir);
        File.WriteAllText(Path.Combine(incomingDir, "new.txt"), "new");

        var service = new FileDropService();
        FileDropResult result = service.MoveItems(_targetDir, [incomingDir]);

        Assert.Equal(1, result.MovedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.True(File.Exists(Path.Combine(existingDir, "keep.txt")));
        Assert.True(File.Exists(Path.Combine(_targetDir, "Assets (1)", "new.txt")));
        Assert.False(Directory.Exists(incomingDir));
    }

    [Fact]
    public void MoveItems_RejectsMovingFolderIntoItself()
    {
        var service = new FileDropService();

        FileDropResult result = service.MoveItems(_targetDir, [_targetDir]);

        Assert.Equal(0, result.MovedCount);
        Assert.Equal(1, result.FailedCount);
        Assert.True(Directory.Exists(_targetDir));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
