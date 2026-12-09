namespace ArgbSync.Core;

/// <summary>Where the app keeps per-user data. Never inside the install folder: updates replace it.</summary>
public static class AppPaths
{
    public const string AppName = "aRGB Sync";

    /// <summary>%APPDATA%\aRGB Sync, or ARGB_SYNC_DATA_DIR to run with a throwaway profile (tests, debugging).</summary>
    public static string DataDir { get; } =
        Environment.GetEnvironmentVariable("ARGB_SYNC_DATA_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");

    /// <summary>Config folder for the OpenRGB we start ourselves, so a separate OpenRGB install keeps its own.</summary>
    public static string OpenRgbConfigDir => Path.Combine(DataDir, "openrgb");

    public static string LogFile => Path.Combine(DataDir, "app.log");

    /// <summary>Settings file of the earlier Electron version, imported once on first run.</summary>
    public static string LegacySettingsFile { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "rgb-visualizer", "settings.json");
}
