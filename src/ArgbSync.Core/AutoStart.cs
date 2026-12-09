using Microsoft.Win32;

namespace ArgbSync.Core;

/// <summary>
/// Start with Windows, through the current user's Run key: no admin needed, and it shows up
/// in Task Manager's Startup apps where users expect to find it. The registry is the only
/// source of truth, so turning it off in Task Manager is reflected here too.
/// </summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Passed when Windows starts the app, so it opens in the tray instead of on screen.</summary>
    public const string BackgroundArg = "--background";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppPaths.AppName) is string;
        }
    }

    public static void Enable(string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(AppPaths.AppName, $"\"{exePath}\" {BackgroundArg}");
    }

    public static void Disable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(AppPaths.AppName, throwOnMissingValue: false);
    }
}
