using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Win32.Services;

namespace DesktopFolders.Tests;

public sealed class Win32InteropTests : IDisposable
{
    private readonly string _tempDir;

    public Win32InteropTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FolderUpWin32_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void FolderVisibilityService_HideAndUnhide_TogglesHiddenAndSystemAttributes()
    {
        string targetFolder = Path.Combine(_tempDir, "SecretFolder");
        Directory.CreateDirectory(targetFolder);

        var service = new FolderVisibilityService();
        Assert.False(service.IsFolderHidden(targetFolder));

        service.HideFolder(targetFolder);
        Assert.True(service.IsFolderHidden(targetFolder));

        FileAttributes hiddenAttrs = File.GetAttributes(targetFolder);
        Assert.True(hiddenAttrs.HasFlag(FileAttributes.Hidden));
        Assert.True(hiddenAttrs.HasFlag(FileAttributes.System));

        service.UnhideFolder(targetFolder);
        Assert.False(service.IsFolderHidden(targetFolder));

        FileAttributes restoredAttrs = File.GetAttributes(targetFolder);
        Assert.False(restoredAttrs.HasFlag(FileAttributes.Hidden));
        Assert.False(restoredAttrs.HasFlag(FileAttributes.System));
    }

    [Fact]
    public void ShellShortcutService_CreateAndUpdateIcon_WritesValidLnkFile()
    {
        string shortcutPath = Path.Combine(_tempDir, "Sample.lnk");
        string dummyIconPath = Path.Combine(_tempDir, "icon.ico");
        File.WriteAllBytes(dummyIconPath, [0, 0, 1, 0, 0, 0]);

        var service = new ShellShortcutService();
        service.CreateOrUpdateShortcut(new ShortcutDescriptor(
            ShortcutPath: shortcutPath,
            TargetPath: Environment.ProcessPath ?? @"C:\Windows\explorer.exe",
            Arguments: "--open \"test-id\"",
            WorkingDirectory: _tempDir,
            Description: "Test Shortcut"));

        Assert.True(File.Exists(shortcutPath));

        service.UpdateShortcutIcon(shortcutPath, dummyIconPath, 0);

        byte[] header = new byte[4];
        using (var fs = File.OpenRead(shortcutPath))
        {
            int read = fs.Read(header, 0, 4);
            Assert.Equal(4, read);
        }

        // Standard Windows Shell Link binary header size: 0x0000004C
        Assert.Equal([0x4C, 0x00, 0x00, 0x00], header);
    }

    [Fact]
    public void ShellIconExtractor_ExtractsIconForSystemDirectory()
    {
        var extractor = new ShellIconExtractor();

        ExtractedIconBitmap? bitmap = extractor.ExtractIcon(Environment.SystemDirectory, 64);

        Assert.NotNull(bitmap);
        Assert.True(bitmap.Width > 0);
        Assert.True(bitmap.Height > 0);
        Assert.Equal(bitmap.Width * bitmap.Height * 4, bitmap.BgraPixels.Length);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try
            {
                foreach (string dir in Directory.EnumerateDirectories(_tempDir, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(dir, FileAttributes.Directory);
                }

                Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }
}
