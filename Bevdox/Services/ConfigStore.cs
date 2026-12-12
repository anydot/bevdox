using System.Text.Json;
using Bevdox.Models;

namespace Bevdox.Services;

public sealed class ConfigStore
{
    private const string ConfigDir = ".config";
    private const string ConfigFileName = "bevdox";
    private readonly string _configPath;

    public ConfigStore()
    {
        var oneDrivePath = Environment.GetEnvironmentVariable("OneDriveCommercial")
            ?? Environment.GetEnvironmentVariable("OneDrive")
            ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var dir = Path.Combine(oneDrivePath, ConfigDir);
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, ConfigFileName);
    }

    public string ConfigPath => _configPath;

    public async Task<BevdoxConfig> LoadAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_configPath))
            return new BevdoxConfig();

        try
        {
            var json = await File.ReadAllTextAsync(_configPath, ct);
            return JsonSerializer.Deserialize(json, BevdoxJsonContext.Default.BevdoxConfig)
                ?? new BevdoxConfig();
        }
        catch (JsonException)
        {
            return new BevdoxConfig();
        }
    }

    public async Task SaveAsync(BevdoxConfig config, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(config, BevdoxJsonContext.Default.BevdoxConfig);
        await File.WriteAllTextAsync(_configPath, json, ct);
    }

    /// <summary>
    /// Merges fresh discovery results into the existing config, preserving user order and renames.
    /// Cached instances of projects that failed to respond are kept rather than dropped.
    /// </summary>
    public static BevdoxConfig Merge(BevdoxConfig existing, List<DevBoxInstance> freshInstances, IReadOnlyCollection<ProjectFailure>? failedProjects = null)
    {
        if (failedProjects is { Count: > 0 })
        {
            freshInstances = freshInstances
                .Concat(existing.Instances.Where(i => failedProjects.Any(f =>
                    string.Equals(f.ProjectName, i.ProjectName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(f.DevCenterUri, i.DevCenterUri, StringComparison.OrdinalIgnoreCase))))
                .ToList();
        }

        var remaining = freshInstances.ToDictionary(i => i.UniqueId, StringComparer.OrdinalIgnoreCase);
        var ordered = new List<DevBoxInstance>();

        foreach (var cached in existing.Instances)
        {
            if (!remaining.Remove(cached.UniqueId, out var instance))
                continue;

            if (cached.DisplayName is not null)
                instance.DisplayName = cached.DisplayName;
            ordered.Add(instance);
        }

        // Discovery completes projects in parallel; only new machines need a deterministic order.
        ordered.AddRange(remaining.Values
            .OrderBy(i => i.EffectiveName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.UniqueId, StringComparer.OrdinalIgnoreCase));

        return new BevdoxConfig
        {
            LastRefreshUtc = DateTimeOffset.UtcNow,
            Instances = ordered
        };
    }
}
