using System.Diagnostics;
using System.IO;
using System.Windows;
using ArgbSync.App.Services;
using ArgbSync.Core;
using ArgbSync.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velopack;

namespace ArgbSync.App.ViewModels;

public sealed record ThemeOption(AppTheme Value, string Label)
{
    // Screen readers announce list items by their text
    public override string ToString() => Label;
}

public sealed record FrameRateOption(int Value, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class SettingsViewModel : ObservableObject
{
    public const string RepoUrl = "https://github.com/kedarlin/aRGB-components-sync-pc";

    private readonly AppServices _services;
    private readonly Window _window;
    private UpdateInfo? _update;
    private bool _loaded;

    public SettingsViewModel(AppServices services, ConflictsViewModel conflicts, Window window)
    {
        _services = services;
        _window = window;
        Conflicts = conflicts;
        SelectedTheme = Themes.First(t => t.Value == services.Settings.Get(s => s.Theme));
        StartWithWindows = AutoStart.IsEnabled;
        _loaded = true;
        CloseToTray = services.Settings.Get(s => s.CloseToTray);
        ExperimentalGpu = services.Settings.Get(s => s.ExperimentalGpu);
        SelectedFrameRate = FrameRates.First(f => f.Value == services.Engine.FrameRate);
    }

    public ConflictsViewModel Conflicts { get; }

    public IReadOnlyList<ThemeOption> Themes { get; } =
    [
        new(AppTheme.Dark, "Dark"),
        new(AppTheme.Light, "Light"),
        new(AppTheme.System, "Use Windows setting"),
    ];

    [ObservableProperty]
    public partial ThemeOption SelectedTheme { get; set; }

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    [ObservableProperty]
    public partial bool CloseToTray { get; set; }

    [ObservableProperty]
    public partial bool ExperimentalGpu { get; set; }

    public IReadOnlyList<FrameRateOption> FrameRates { get; } =
    [
        new(30, "30 fps (lighter on your PC)"),
        new(60, "60 fps (smoother)"),
    ];

    [ObservableProperty]
    public partial FrameRateOption SelectedFrameRate { get; set; }

    public string Version => _services.Updates.CurrentVersion;

    [ObservableProperty]
    public partial string UpdateStatus { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand), nameof(InstallUpdateCommand))]
    public partial bool UpdateBusy { get; set; }

    [ObservableProperty]
    public partial bool UpdateAvailable { get; set; }

    partial void OnSelectedThemeChanged(ThemeOption value)
    {
        _services.Settings.Update(s => s.Theme = value.Value);
        ThemeService.Apply(value.Value, _window);
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        // Showing the current state isn't a change. Without this, opening Settings in any copy of
        // the app (a test build in Downloads, say) would point Windows startup at that copy.
        if (!_loaded) return;
        try
        {
            if (value) AutoStart.Enable(Environment.ProcessPath!);
            else AutoStart.Disable();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Log.Error("Changing start with Windows failed", e);
        }
    }

    partial void OnCloseToTrayChanged(bool value) => _services.Settings.Update(s => s.CloseToTray = value);

    partial void OnSelectedFrameRateChanged(FrameRateOption value) => _services.Engine.SetFrameRate(value.Value);

    // Talking to the graphics card happens on the lighting thread; this only flips the switch
    partial void OnExperimentalGpuChanged(bool value) => _services.Engine.SetExperimentalGpu(value);

    private bool UpdateIdle => !UpdateBusy;

    [RelayCommand(CanExecute = nameof(UpdateIdle))]
    private async Task CheckForUpdates()
    {
        if (!_services.Updates.CanUpdate)
        {
            UpdateStatus = "Updates work in the installed app. Download the latest version from GitHub.";
            return;
        }
        UpdateBusy = true;
        UpdateStatus = "Checking…";
        try
        {
            _update = await _services.Updates.CheckAsync();
            UpdateAvailable = _update is not null;
            UpdateStatus = _update is null
                ? "You have the latest version."
                : $"Version {_update.TargetFullRelease.Version} is available.";
        }
        catch (Exception e)
        {
            Log.Error("Update check failed", e);
            UpdateStatus = "Couldn't check for updates. Check your internet connection.";
        }
        finally
        {
            UpdateBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(UpdateIdle))]
    private async Task InstallUpdate()
    {
        if (_update is null) return;
        UpdateBusy = true;
        try
        {
            await _services.Updates.DownloadAsync(_update, p => UpdateStatus = $"Downloading… {p}%");
            UpdateStatus = "Restarting…";
            // OpenRGB runs from the install folder; it must stop before its files are replaced
            App.Current.PrepareForUpdate();
            _services.Updates.ApplyAndRestart(_update);
        }
        catch (Exception e)
        {
            Log.Error("Update failed", e);
            UpdateStatus = "The update didn't download. Try again later.";
            UpdateBusy = false;
        }
    }

    [RelayCommand]
    private static void OpenRepo() => Open(RepoUrl);

    [RelayCommand]
    private static void OpenLicenses() => Open(Path.Combine(AppContext.BaseDirectory, "licenses"));

    [RelayCommand]
    private static void OpenLogFolder() => Open(AppPaths.DataDir);

    private static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            Log.Error($"Couldn't open {target}", e);
        }
    }
}
