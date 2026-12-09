using System.Windows;
using ArgbSync.Core.Settings;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ArgbSync.App.Services;

/// <summary>Applies Dark, Light, or the Windows setting (and keeps following it while the app runs).</summary>
public static class ThemeService
{
    private static Window? _watched;

    public static void Apply(AppTheme theme, Window window)
    {
        if (_watched is not null)
        {
            SystemThemeWatcher.UnWatch(_watched);
            _watched = null;
        }

        switch (theme)
        {
            case AppTheme.System:
                ApplicationThemeManager.ApplySystemTheme(updateAccent: true);
                SystemThemeWatcher.Watch(window, WindowBackdropType.Mica, updateAccents: true);
                _watched = window;
                break;
            case AppTheme.Light:
                ApplicationThemeManager.Apply(ApplicationTheme.Light, WindowBackdropType.Mica, updateAccent: true);
                break;
            default:
                ApplicationThemeManager.Apply(ApplicationTheme.Dark, WindowBackdropType.Mica, updateAccent: true);
                break;
        }
    }
}
