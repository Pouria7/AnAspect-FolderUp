using DesktopFolders.Core.Ipc;

namespace DesktopFolders.Tests;

public sealed class CliArgumentsParserTests
{
    [Fact]
    public void Parse_EmptyArgs_ReturnsDefaults()
    {
        var result = CliArgumentsParser.Parse([]);

        Assert.Null(result.Command);
        Assert.Null(result.FolderId);
        Assert.Empty(result.DroppedPaths);
        Assert.False(result.StartMinimized);
    }

    [Theory]
    [InlineData("--minimized")]
    [InlineData("--tray")]
    [InlineData("--MINIMIZED")]
    public void Parse_MinimizedFlags_SetsStartMinimized(string flag)
    {
        var result = CliArgumentsParser.Parse([flag]);

        Assert.True(result.StartMinimized);
        Assert.Null(result.Command);
    }

    [Fact]
    public void Parse_SettingsFlag_ReturnsShowSettings()
    {
        var result = CliArgumentsParser.Parse(["--settings"]);

        Assert.Equal(IpcCommandType.ShowSettings, result.Command);
        Assert.Null(result.FolderId);
        Assert.Empty(result.DroppedPaths);
    }

    [Fact]
    public void Parse_RestoreAllFlag_ReturnsRestoreAll()
    {
        var result = CliArgumentsParser.Parse(["--restore-all"]);

        Assert.Equal(IpcCommandType.RestoreAll, result.Command);
    }

    [Fact]
    public void Parse_OpenWithFolderIdOnly_ReturnsOpenPopup()
    {
        var result = CliArgumentsParser.Parse(["--open", "folder-1"]);

        Assert.Equal(IpcCommandType.OpenPopup, result.Command);
        Assert.Equal("folder-1", result.FolderId);
        Assert.Empty(result.DroppedPaths);
    }

    [Fact]
    public void Parse_OpenWithDroppedPaths_ReturnsMoveFilesWithPathsPreserved()
    {
        string[] args = ["--open", "folder-1", @"C:\a.txt", @"C:\My Docs\b.pdf"];

        var result = CliArgumentsParser.Parse(args);

        Assert.Equal(IpcCommandType.MoveFiles, result.Command);
        Assert.Equal("folder-1", result.FolderId);
        Assert.Equal([@"C:\a.txt", @"C:\My Docs\b.pdf"], result.DroppedPaths);
    }
}
