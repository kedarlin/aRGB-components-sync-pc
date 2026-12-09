using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArgbSync.Core.Settings;

/// <summary>
/// Loads and saves <see cref="AppSettings"/>. The UI thread, the lighting loop and background
/// tasks all use settings, so every read and write goes through one lock.
/// </summary>
public sealed class SettingsStore
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
        WriteIndented = true,
    };

    private readonly string _path;
    private readonly AppSettings _settings;
    private readonly Lock _gate = new();

    public SettingsStore(string path, string? legacyPath = null)
    {
        _path = path;
        _settings = Load(path, legacyPath);
    }

    public T Get<T>(Func<AppSettings, T> read)
    {
        lock (_gate) return read(_settings);
    }

    /// <summary>Change settings and save them right away, so a crash never loses a change.</summary>
    public void Update(Action<AppSettings> change)
    {
        lock (_gate)
        {
            change(_settings);
            Save();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            // Write then rename, so a crash mid-write can't leave a half-written file behind
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_settings, Json));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("Couldn't save settings", e);
        }
    }

    private static AppSettings Load(string path, string? legacyPath)
    {
        var source = File.Exists(path) ? path : legacyPath is not null && File.Exists(legacyPath) ? legacyPath : null;
        if (source is null) return new AppSettings();

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(source), Json) ?? new AppSettings();
            // Old files may hold explicit nulls for these
            settings.ZoneSizes ??= [];
            settings.IgnoredSoftware ??= [];
            settings.PausedSoftware ??= [];
            settings.SavedColors ??= [];
            settings.Brightness = Math.Clamp(settings.Brightness, 0, 100);
            if (source != path) Log.Info($"Imported settings from {source}");
            return settings;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            Log.Error($"Settings file {source} is unreadable, starting with defaults", e);
            if (source == path)
            {
                try { File.Copy(path, path + ".bad", overwrite: true); } catch (IOException) { }
            }
            return new AppSettings();
        }
    }
}
