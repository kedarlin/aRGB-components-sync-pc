using System.Collections.ObjectModel;
using System.Windows.Threading;
using ArgbSync.Core;
using ArgbSync.Core.Vendors;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArgbSync.App.ViewModels;

/// <summary>Vendor RGB software that may override our colors, shown as banners on the dashboard.</summary>
public sealed partial class ConflictsViewModel : ObservableObject
{
    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(30);
    private readonly VendorSoftwareService _vendors;
    private readonly DispatcherTimer _timer;
    private string? _loggedScan;

    public ConflictsViewModel(VendorSoftwareService vendors)
    {
        _vendors = vendors;
        _timer = new DispatcherTimer { Interval = ScanInterval };
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
    }

    /// <summary>Banners to show: running programs not ignored, plus anything we paused.</summary>
    public ObservableCollection<ConflictItem> Visible { get; } = [];

    /// <summary>Programs whose warning the user hid, listed in Settings.</summary>
    public ObservableCollection<VendorSoftware> Hidden { get; } = [];

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand), nameof(ResumeCommand), nameof(IgnoreCommand), nameof(UnignoreCommand))]
    public partial bool Busy { get; set; }

    public bool HasHidden => Hidden.Count > 0;

    public async Task RefreshAsync()
    {
        try
        {
            var found = await Task.Run(_vendors.Scan);
            // Logged when it changes (the scan repeats), so a log shows what was fighting for the lights
            var summary = string.Join(", ", found.Select(s =>
                s.Name + (s.Paused ? " (paused)" : s.Ignored ? " (running, warning hidden)" : s.Running ? " (running)" : "")));
            if (summary != _loggedScan)
            {
                Log.Info($"Other RGB software: {(summary.Length == 0 ? "none" : summary)}");
                _loggedScan = summary;
            }
            Visible.Clear();
            foreach (var s in found.Where(s => s.Paused || !s.Ignored)) Visible.Add(new ConflictItem(s));
            Hidden.Clear();
            foreach (var s in _vendors.Ignored()) Hidden.Add(s);
            OnPropertyChanged(nameof(HasHidden));
        }
        catch (Exception e)
        {
            Log.Error("Vendor software scan failed", e);
        }
    }

    private bool CanAct => !Busy;

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task Pause(string id) => ActAsync(id, "Pause", () => _vendors.Pause(id));

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task Resume(string id) => ActAsync(id, "Resume", () => _vendors.Resume(id));

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task Ignore(string id) => ActAsync(id, "Hide the warning for", () => _vendors.Ignore(id));

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task Unignore(string id) => ActAsync(id, "Show the warning again for", () => _vendors.Unignore(id));

    private async Task ActAsync(string id, string verb, Action action)
    {
        Busy = true;
        Error = null;
        var item = Visible.FirstOrDefault(i => i.Id == id);
        if (item is not null) item.IsBusy = true;
        try
        {
            await Task.Run(action);
            Log.Info($"{verb} {id}: done");
        }
        catch (UserFacingException e)
        {
            Log.Info($"{verb} {id}: {e.Message}");
            Error = e.Message;
        }
        catch (Exception e)
        {
            Log.Error($"Vendor software action on {id} failed", e);
            Error = Errors.Describe(e);
        }
        finally
        {
            Busy = false;
        }
        await RefreshAsync();
    }
}

public sealed partial class ConflictItem(VendorStatus status) : ObservableObject
{
    public string Id => status.Id;
    public bool Paused => status.Paused;
    public bool Running => !status.Paused;
    public bool CanResume => status.Paused && status.CanResume;

    public string Title => status.Paused ? $"{status.Name} is paused" : $"{status.Name} is running";

    public string Message => status.Paused
        ? status.CanResume ? "It starts again when you restart your PC." : "Open it again whenever you want it back."
        : "It drives the same lights, so they can lag, flicker or change back." + (status.NeedsAdmin ? " Pausing it asks for admin permission." : "");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PauseLabel), nameof(ResumeLabel))]
    public partial bool IsBusy { get; set; }

    private string WaitLabel => status.NeedsAdmin || status.CanResume ? "Waiting for Windows…" : "Closing…";
    public string PauseLabel => IsBusy ? WaitLabel : "Pause it";
    public string ResumeLabel => IsBusy ? WaitLabel : "Resume";
}
