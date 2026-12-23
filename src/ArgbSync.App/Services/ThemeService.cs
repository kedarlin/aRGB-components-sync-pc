using System.Windows;
using System.Windows.Media;
using ArgbSync.Core.Settings;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using RgbColor = OpenRGB.NET.Color;

namespace ArgbSync.App.Services;

/// <summary>Applies Dark, Light, or the Windows setting (and keeps following it while the app runs).</summary>
public static class ThemeService
{
    private static Window? _watched;
    private static bool _listening;

    public static void Apply(AppTheme theme, Window window)
    {
        if (!_listening)
        {
            _listening = true;
            ApplicationThemeManager.Changed += (_, _) => ApplyPalette();
        }
        if (_watched is not null)
        {
            SystemThemeWatcher.UnWatch(_watched);
            _watched = null;
        }

        // The accent comes from the lights (NeonTheme), never from Windows
        switch (theme)
        {
            case AppTheme.System:
                ApplicationThemeManager.ApplySystemTheme(updateAccent: false);
                SystemThemeWatcher.Watch(window, WindowBackdropType.None, updateAccents: false);
                _watched = window;
                break;
            case AppTheme.Light:
                ApplicationThemeManager.Apply(ApplicationTheme.Light, WindowBackdropType.None, updateAccent: false);
                break;
            default:
                ApplicationThemeManager.Apply(ApplicationTheme.Dark, WindowBackdropType.None, updateAccent: false);
                break;
        }
        ApplyPalette();
    }

    /// <summary>The app's own surfaces, on top of the standard control colors that WPF-UI switches.</summary>
    private static void ApplyPalette()
    {
        var (background, panel, stroke, control, track) = ApplicationThemeManager.GetAppTheme() switch
        {
            ApplicationTheme.HighContrast => (SystemColors.WindowColor, SystemColors.WindowColor, SystemColors.WindowTextColor,
                SystemColors.WindowColor, SystemColors.GrayTextColor),
            ApplicationTheme.Light => (Rgb(0xF3F3F7), Rgb(0xFFFFFF), Rgb(0xD0D0DC), Rgb(0xFFFFFF), Rgb(0xC4C4D2)),
            _ => (Rgb(0x08080C), Rgb(0x0F0F16), Rgb(0x343444), Rgb(0x14141D), Rgb(0x343444)),
        };
        Set("AppBackgroundBrush", background);
        Set("PanelBrush", panel);
        Set("PanelStrokeBrush", stroke);
        Set("ControlBrush", control);
        Set("TrackBrush", track);
        NeonTheme.Current.SetBackground(new RgbColor(background.R, background.G, background.B));
    }

    private static void Set(string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        Application.Current.Resources[key] = brush;
    }

    private static Color Rgb(int hex) => Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
}
