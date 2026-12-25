using System.Text.Json;
using FolderUp.Core.Storage;
using FolderUp.Plugins.Taskbar.Models;

namespace FolderUp.Plugins.Taskbar.Storage;

/// <summary>
/// Thread-safe atomic JSON store for <see cref="TaskbarGroupConfig"/>.
/// </summary>
public sealed class TaskbarGroupStore : IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _configPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public TaskbarGroupStore(string? configPath = null)
    {
        _configPath = string.IsNullOrWhiteSpace(configPath)
            ? AppPaths.TaskbarGroupsConfigPath
            : configPath;
    }

    public string ConfigPath => _configPath;

    public async Task<TaskbarGroupConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_configPath))
            {
                return new TaskbarGroupConfig();
            }

            await using var stream = File.OpenRead(_configPath);
            var config = await JsonSerializer.DeserializeAsync<TaskbarGroupConfig>(
                stream,
                SerializerOptions,
                cancellationToken).ConfigureAwait(false);

            return config ?? new TaskbarGroupConfig();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(TaskbarGroupConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string? directory = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = $"{_configPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                await using (var stream = new FileStream(
                    tempPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 4096,
                    useAsync: true))
                {
                    await JsonSerializer.SerializeAsync(
                        stream,
                        config,
                        SerializerOptions,
                        cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                File.Move(tempPath, _configPath, overwrite: true);
            }
            catch
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { /* best-effort cleanup */ }
                }

                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }
}
