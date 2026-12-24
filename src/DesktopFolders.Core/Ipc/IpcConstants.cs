namespace DesktopFolders.Core.Ipc;

/// <summary>
/// Per-user sanitized names for single-instance synchronization and IPC transport.
/// </summary>
public static class IpcConstants
{
    private static readonly string SanitizedUser = SanitizeUserName(Environment.UserName);

    public static string MutexName { get; } = $"Local\\AnAspect.FolderUp.SingleInstance.{SanitizedUser}";
    public static string PipeName { get; } = $"AnAspect.FolderUp.Ipc.{SanitizedUser}";

    private static string SanitizeUserName(string userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            return "default";
        }

        Span<char> buffer = stackalloc char[userName.Length];
        int length = 0;
        foreach (char c in userName)
        {
            buffer[length++] = char.IsLetterOrDigit(c) || c == '_' ? c : '_';
        }

        return new string(buffer[..length]);
    }
}
