using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopFolders.Core.Models;

namespace DesktopFolders.Core.Storage;

/// <summary>
/// Thread-safe atomic JSON configuration store backed by <c>config.json</c>.
/// </summary>
public sealed class ConfigStore : IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _configFilePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ConfigStore(string? configFilePath = null)
    {
        _configFilePath = string.IsNullOrWhiteSpace(configFilePath)
            ? AppPaths.ConfigFilePath
            : configFilePath;
    }

    public string ConfigFilePath => _configFilePath;

    public async Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_configFilePath))
            {
                return new AppConfig();
            }

            await using var stream = File.OpenRead(_configFilePath);
            var config = await JsonSerializer.DeserializeAsync<AppConfig>(
                stream,
                SerializerOptions,
                cancellationToken).ConfigureAwait(false);

            return config ?? new AppConfig();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AppConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var directory = Path.GetDirectoryName(_configFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = $"{_configFilePath}.{Guid.NewGuid():N}.tmp";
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

                File.Move(tempPath, _configFilePath, overwrite: true);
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
