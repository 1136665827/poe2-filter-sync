using System.Text.Json;
using PoE2FilterSync.Models;

namespace PoE2FilterSync.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _lock = new();
    private readonly string _configPath;
    private AppConfig _config;

    public ConfigService()
    {
        var baseDir = AppContext.BaseDirectory;
        _configPath = Path.Combine(baseDir, "config.json");
        _config = LoadInternal();
    }

    public string ConfigPath => _configPath;

    public AppConfig GetSnapshot()
    {
        lock (_lock)
        {
            var json = JsonSerializer.Serialize(_config, JsonOptions);
            return JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
        }
    }

    public AppConfig Update(Action<AppConfig> mutator)
    {
        lock (_lock)
        {
            mutator(_config);
            if (string.IsNullOrWhiteSpace(_config.TargetFilterDir))
            {
                _config.TargetFilterDir = AppConfig.GetDefaultFilterDir();
            }
            SaveInternal(_config);
            var json = JsonSerializer.Serialize(_config, JsonOptions);
            return JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
        }
    }

    private AppConfig LoadInternal()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var json = File.ReadAllText(_configPath);
                var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (loaded is not null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.TargetFilterDir))
                    {
                        loaded.TargetFilterDir = AppConfig.GetDefaultFilterDir();
                    }
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to default config if file is corrupted or unreadable
        }

        var defaults = new AppConfig();
        SaveInternal(defaults);
        return defaults;
    }

    private void SaveInternal(AppConfig config)
    {
        try
        {
            var dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(_configPath, json);
        }
        catch
        {
            // Ignore save failures if running from a read-only location
        }
    }
}
