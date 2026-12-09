using System.Text.Json.Serialization;
using ArgbSync.Core.Lighting;

namespace ArgbSync.Core.Settings;

public enum AppTheme
{
    Dark,
    Light,
    System,
}

/// <summary>
/// Everything the app remembers between runs. Stored as snake_case JSON, the same keys the
/// earlier Electron version used, so its file can be imported as is.
/// Only touch it through <see cref="SettingsStore"/>, which guards it with a lock.
/// </summary>
public sealed class AppSettings
{
    /// <summary>0-100. Static brightness, and the ceiling while music sync runs.</summary>
    public int Brightness { get; set; } = 100;

    /// <summary>How often the lights update: 30 (lighter on the PC) or 60 (smoother) frames per second.</summary>
    public int FrameRate { get; set; } = 30;

    public LightingMode Mode { get; set; } = LightingMode.Static;

    /// <summary>The color for Static and Breathing; its whiteness also softens the rainbow modes.</summary>
    public ColorChoice Color { get; set; } = ColorChoice.Pink;

    /// <summary>1-10, for the animated modes.</summary>
    public int Speed { get; set; } = LightingOptions.Default.Speed;

    /// <summary>Colors the user saved to the palette, newest first.</summary>
    public List<ColorChoice> SavedColors { get; set; } = [];

    [JsonIgnore]
    public LightingOptions Lighting
    {
        get => new(Mode, Color.Normalized(), Math.Clamp(Speed, LightingOptions.MinSpeed, LightingOptions.MaxSpeed));
        set => (Mode, Color, Speed) = (value.Mode, value.Color, value.Speed);
    }

    /// <summary>Turn music sync back on at launch if it was on when the app closed.</summary>
    public bool VisualizerOn { get; set; }

    /// <summary>Zone keys to light, or null for every zone that has LEDs.</summary>
    public List<string>? Targets { get; set; }

    /// <summary>LED counts the user set for addressable headers, by zone key.</summary>
    public Dictionary<string, int> ZoneSizes { get; set; } = [];

    /// <summary>Closing the window hides it to the tray instead of quitting.</summary>
    public bool CloseToTray { get; set; } = true;

    public AppTheme Theme { get; set; } = AppTheme.Dark;

    /// <summary>Look for graphics cards OpenRGB doesn't list yet and drive them directly. Off unless the user opts in.</summary>
    public bool ExperimentalGpu { get; set; }

    /// <summary>Vendor software ids whose warning the user dismissed.</summary>
    public List<string> IgnoredSoftware { get; set; } = [];

    /// <summary>Vendor software ids we paused and that haven't started again since.</summary>
    public List<string> PausedSoftware { get; set; } = [];
}
