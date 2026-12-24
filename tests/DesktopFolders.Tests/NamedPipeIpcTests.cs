using DesktopFolders.Core.Ipc;

namespace DesktopFolders.Tests;

public sealed class NamedPipeIpcTests
{
    [Fact]
    public async Task SendAsync_OpenPopup_DeliversExactPayload()
    {
        string pipeName = $"AnAspect.FolderUp.Test.{Guid.NewGuid():N}";
        await using var server = new NamedPipeIpcServer(pipeName);

        var receivedTcs = new TaskCompletionSource<IpcMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.MessageReceived += (_, msg) => receivedTcs.TrySetResult(msg);
        server.Start();

        var expected = new IpcMessage(
            Command: IpcCommandType.OpenPopup,
            FolderId: "games-folder",
            CursorX: 640,
            CursorY: 480);

        bool sent = await NamedPipeIpcClient.SendAsync(expected, pipeName, timeoutMs: 3000);
        IpcMessage actual = await receivedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(sent);
        Assert.Equal(expected.Command, actual.Command);
        Assert.Equal(expected.FolderId, actual.FolderId);
        Assert.Equal(expected.CursorX, actual.CursorX);
        Assert.Equal(expected.CursorY, actual.CursorY);
        Assert.Null(actual.DroppedPaths);
    }

    [Fact]
    public async Task SendAsync_MoveFiles_DeliversDroppedPathsWithSpaces()
    {
        string pipeName = $"AnAspect.FolderUp.Test.{Guid.NewGuid():N}";
        await using var server = new NamedPipeIpcServer(pipeName);

        var receivedTcs = new TaskCompletionSource<IpcMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.MessageReceived += (_, msg) => receivedTcs.TrySetResult(msg);
        server.Start();

        var expected = new IpcMessage(
            Command: IpcCommandType.MoveFiles,
            FolderId: "work-folder",
            CursorX: 1200,
            CursorY: 900,
            DroppedPaths: [@"C:\Users\Demo\file1.pdf", @"C:\My Docs\Quarterly Report.xlsx"]);

        bool sent = await NamedPipeIpcClient.SendAsync(expected, pipeName, timeoutMs: 3000);
        IpcMessage actual = await receivedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(sent);
        Assert.Equal(IpcCommandType.MoveFiles, actual.Command);
        Assert.Equal("work-folder", actual.FolderId);
        Assert.Equal(1200, actual.CursorX);
        Assert.Equal(900, actual.CursorY);
        Assert.NotNull(actual.DroppedPaths);
        Assert.Equal(expected.DroppedPaths, actual.DroppedPaths);
    }
}
