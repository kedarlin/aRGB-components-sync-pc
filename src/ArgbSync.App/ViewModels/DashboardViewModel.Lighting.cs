using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ArgbSync.App.Services;
using ArgbSync.Core.Lighting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RgbColor = OpenRGB.NET.Color;

namespace ArgbSync.App.ViewModels;

/// <summary>A color in the palette: a preset or one the user saved.</summary>
public sealed record ColorSwatch(string Name, ColorChoice Choice)
{
    public Brush Brush { get; } = ToBrush(ColorMath.ToRgb(Choice));

    public override string ToString() => Name;

    internal static SolidColorBrush ToBrush(RgbColor c)
    {
        var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }
}

/// <summary>Mode, color and speed: the lighting card on the dashboard.</summary>
public sealed partial class DashboardViewModel
{
    public const int MaxSavedColors = 8;

    /// <summary>Wait this long after the last change before writing settings, so dragging a slider doesn't hit the disk.</summary>
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    public static IReadOnlyList<ColorSwatch> Presets { get; } =
    [
        new("Red", new(0, 0)),
        new("Orange", new(30, 0)),
        new("Yellow", new(55, 0)),
        new("Green", new(120, 0)),
        new("Cyan", new(180, 0)),
        new("Blue", new(225, 0)),
        new("Purple", new(270, 0)),
        new("Pink", new(300, 0)),
        new("White", new(0, 1)),
    ];

    private const double AccentDegreesPerSecond = 24;

    private DispatcherTimer _saveTimer = null!;
    private int _accentTick;
    private bool _loadingLighting;

    public ObservableCollection<ColorSwatch> SavedColors { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesColor), nameof(UsesSpeed), nameof(IsAmbience), nameof(ShowsColorPreview), nameof(PreviewBrush), nameof(ColorHint))]
    public partial LightingMode Mode { get; set; }

    /// <summary>0-360, red at 0.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewBrush), nameof(CurrentBrush))]
    public partial double Hue { get; set; }

    /// <summary>0 (pure color) to 1 (white).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewBrush), nameof(CurrentBrush), nameof(WhitenessLabel))]
    public partial double Whiteness { get; set; }

    [ObservableProperty]
    public partial int Speed { get; set; }

    /// <summary>The hex box's text. Typing a valid color applies it; anything else snaps back.</summary>
    [ObservableProperty]
    public partial string HexText { get; set; } = "";

    public bool UsesColor => Mode is LightingMode.Static or LightingMode.Breathing;

    public bool UsesSpeed => Mode is LightingMode.Breathing or LightingMode.RainbowCycle or LightingMode.RainbowWave;

    public bool IsAmbience => Mode == LightingMode.Ambience;

    public bool ShowsColorPreview => !IsAmbience;

    [ObservableProperty]
    public partial bool HasVideoArea { get; set; }

    public void SetVideoArea(AmbienceRegion? region)
    {
        _services.Engine.SetAmbienceRegion(region);
        HasVideoArea = region is not null;
    }

    public string WhitenessLabel => $"{Whiteness:P0}";

    public string ColorHint => Mode switch
    {
        LightingMode.Static or LightingMode.Breathing => "Drag the color bar, pick a swatch, or type a hex code.",
        _ => "Rainbow modes use every color. Whiteness still softens them toward pastel."
    };

    /// <summary>The picked color at full brightness, for the save button and hex box.</summary>
    public Brush CurrentBrush => ColorSwatch.ToBrush(ColorMath.ToRgb(CurrentChoice));

    private ColorChoice CurrentChoice => new ColorChoice(Hue, Whiteness).Normalized();

    private LightingOptions CurrentOptions => new(Mode, CurrentChoice, Speed);

    /// <summary>
    /// What the fans show at this brightness, so the swatch matches the room: the color for
    /// Static and Breathing, a rainbow for the rainbow modes.
    /// </summary>
    public Brush PreviewBrush
    {
        get
        {
            var factor = ColorMath.BrightnessFactor(BrightnessSteps[BrightnessStep]);
            if (UsesColor) return ColorSwatch.ToBrush(ColorMath.Scale(ColorMath.ToRgb(CurrentChoice), factor));

            var stops = new GradientStopCollection();
            for (var i = 0; i <= 6; i++)
            {
                var c = ColorMath.Scale(ColorMath.FromHsv(i * 60, 1 - Whiteness, 1), factor);
                stops.Add(new GradientStop(Color.FromRgb(c.R, c.G, c.B), i / 6.0));
            }
            var brush = new LinearGradientBrush(stops, 45);
            brush.Freeze();
            return brush;
        }
    }

    private void InitLighting()
    {
        _saveTimer = new DispatcherTimer { Interval = SaveDelay };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            var options = CurrentOptions;
            _services.Settings.Update(s => s.Lighting = options);
        };

        var current = _services.Engine.Options;
        _loadingLighting = true;
        Mode = current.Mode;
        Hue = current.Color.Hue;
        Whiteness = current.Color.Whiteness;
        Speed = current.Speed;
        _loadingLighting = false;
        ShowHex();
        UpdateAccent();

        foreach (var choice in _services.Settings.Get(s => s.SavedColors.ToList()))
            SavedColors.Add(ToSavedSwatch(choice));
    }

    partial void OnModeChanged(LightingMode value) => ApplyLighting();

    partial void OnHueChanged(double value) => ApplyLighting();

    partial void OnWhitenessChanged(double value) => ApplyLighting();

    partial void OnSpeedChanged(int value) => ApplyLighting();

    partial void OnHexTextChanged(string value)
    {
        if (_loadingLighting) return;
        if (TryParseHex(value, out var rgb)) SetColor(ColorMath.ToChoice(rgb));
        else ShowHex(); // not a color: show the current one again
    }

    /// <summary>Sends the change to the lights now, and saves it once the user stops changing things.</summary>
    private void ApplyLighting()
    {
        if (_loadingLighting) return;
        _services.Engine.SetLighting(CurrentOptions);
        ShowHex();
        UpdateAccent();

        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>Colors the app like the lights.</summary>
    private void UpdateAccent()
    {
        if (UsesColor) NeonTheme.Current.SetColor(ColorMath.ToRgb(CurrentChoice));
    }

    /// <summary>
    /// In the modes that pick their own colors, the app's accent moves along. Slower than the lights:
    /// buttons and text flashing through the rainbow would be hard to read.
    /// </summary>
    private void DriftAccent()
    {
        if (UsesColor || ++_accentTick % 4 != 0 || Application.Current?.MainWindow is not { IsVisible: true }) return;
        if (!IsAmbience)
        {
            var hue = Environment.TickCount64 / 1000.0 * AccentDegreesPerSecond;
            NeonTheme.Current.SetColor(ColorMath.FromHsv(hue, 1 - Whiteness, 1), settled: false);
            return;
        }

        Span<RgbColor> screen = stackalloc RgbColor[1];
        _services.Engine.PreviewColors(screen);
        // Black means there is no screen color yet: keep the last one
        if (screen[0] is not { R: 0, G: 0, B: 0 })
            NeonTheme.Current.SetColor(AccentPalette.Mix(NeonTheme.Current.Color, screen[0], 0.25), settled: false);
    }

    private void ShowHex()
    {
        var wasLoading = _loadingLighting;
        _loadingLighting = true;
        HexText = ColorMath.ToHex(ColorMath.ToRgb(CurrentChoice));
        _loadingLighting = wasLoading;
    }

    private void SetColor(ColorChoice choice)
    {
        _loadingLighting = true;
        Hue = choice.Hue;
        Whiteness = choice.Whiteness;
        // Picking a color while a rainbow runs would otherwise seem to do nothing
        if (!UsesColor) Mode = LightingMode.Static;
        _loadingLighting = false;
        ApplyLighting();
    }

    [RelayCommand]
    private void PickSwatch(ColorSwatch swatch) => SetColor(swatch.Choice);

    /// <summary>Saves the current color to the front of the palette, dropping the oldest past the limit.</summary>
    [RelayCommand]
    private void SaveColor()
    {
        var choice = CurrentChoice;
        var existing = SavedColors.FirstOrDefault(s => Same(s.Choice, choice));
        if (existing is not null) SavedColors.Remove(existing);
        SavedColors.Insert(0, ToSavedSwatch(choice));
        while (SavedColors.Count > MaxSavedColors) SavedColors.RemoveAt(SavedColors.Count - 1);
        StoreSavedColors();
    }

    [RelayCommand]
    private void RemoveSavedColor(ColorSwatch swatch)
    {
        if (SavedColors.Remove(swatch)) StoreSavedColors();
    }

    private void StoreSavedColors()
    {
        var list = SavedColors.Select(s => s.Choice).ToList();
        _services.Settings.Update(s => s.SavedColors = list);
    }

    private static ColorSwatch ToSavedSwatch(ColorChoice choice) =>
        new($"Saved color {ColorMath.ToHex(ColorMath.ToRgb(choice))}", choice);

    /// <summary>Two colors that look the same on the LEDs count as one.</summary>
    private static bool Same(ColorChoice a, ColorChoice b) => ColorMath.ToRgb(a) == ColorMath.ToRgb(b);

    private static bool TryParseHex(string text, out RgbColor color)
    {
        color = default;
        var hex = text.Trim().TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => $"{c}{c}")); // #F80 shorthand
        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n)) return false;
        color = new RgbColor((byte)(n >> 16), (byte)(n >> 8), (byte)n);
        return true;
    }
}
