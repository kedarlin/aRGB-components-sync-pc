using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using ArgbSync.App.Services;
using ArgbSync.Core;
using ArgbSync.Core.Diagnostics;
using ArgbSync.Core.OpenRgb;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArgbSync.App.ViewModels;

/// <summary>Pick which zones follow the lighting, and set LED counts for addressable headers.</summary>
public sealed partial class DevicesViewModel(AppServices services) : ObservableObject
{
    public const string PawnIoUrl = "https://pawnio.eu";

    /// <summary>GitHub caps how long a prefilled issue link can be; past this the report goes by clipboard only.</summary>
    private const int MaxIssueUrlLength = 7000;

    private IReadOnlyList<DeviceInfo> _found = [];

    public ObservableCollection<DeviceItem> Devices { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool Loading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(UseAllZonesCommand))]
    public partial bool Busy { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    public partial bool AllSelected { get; set; } = true;

    public bool IsEmpty => !Loading && Devices.Count == 0 && Error is null;

    /// <summary>The hardware report, once the user asked for it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReport))]
    [NotifyCanExecuteChangedFor(nameof(CopyReportCommand), nameof(ReportOnGitHubCommand))]
    public partial string? Report { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateReportCommand))]
    public partial bool ReportBusy { get; set; }

    [ObservableProperty]
    public partial string ReportStatus { get; set; } = "";

    public bool HasReport => Report is not null;

    private bool NotBusy => !Busy;

    [RelayCommand(CanExecute = nameof(NotBusy))]
    public Task Refresh() => RunAsync(null);

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private Task UseAllZones() => RunAsync(() => services.Rgb.SetTargets(null));

    [RelayCommand]
    private static void OpenPawnIo() => Process.Start(new ProcessStartInfo(PawnIoUrl) { UseShellExecute = true });

    private bool ReportIdle => !ReportBusy;

    /// <summary>Reads the hardware ids. Nothing leaves the PC: the user reviews the text and sends it themselves.</summary>
    [RelayCommand(CanExecute = nameof(ReportIdle))]
    private async Task CreateReport()
    {
        ReportBusy = true;
        ReportStatus = "Reading your hardware…";
        try
        {
            var found = _found;
            var version = services.Updates.CurrentVersion;
            Report = await Task.Run(() =>
                HardwareReport.Format(HardwareReport.Collect(), found, version, Environment.OSVersion.Version.ToString()));
            ReportStatus = "Check the report, then copy it or open a GitHub issue with it.";
        }
        finally
        {
            ReportBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasReport))]
    private void CopyReport()
    {
        if (TryCopy(Report!)) ReportStatus = "Copied.";
    }

    /// <summary>Opens a new GitHub issue with the report filled in; the user still reviews and submits it.</summary>
    [RelayCommand(CanExecute = nameof(HasReport))]
    private void ReportOnGitHub()
    {
        const string ask = """
            **Which device is missing?**
            <!-- For example: "the lights on my graphics card" -->


            """;
        var copied = TryCopy(Report!);
        var url = IssueUrl(ask + Report);
        if (url.Length > MaxIssueUrlLength)
            url = IssueUrl(ask + (copied ? "<!-- Paste the hardware report from your clipboard here -->" : ""));
        ReportStatus = copied ? "Opened GitHub. The report is also on your clipboard." : "Opened GitHub.";
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private static string IssueUrl(string body) =>
        $"{SettingsViewModel.RepoUrl}/issues/new?title={Uri.EscapeDataString("Device not detected: ")}&body={Uri.EscapeDataString(body)}";

    private bool TryCopy(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (ExternalException)
        {
            // Another app is holding the clipboard
            ReportStatus = "Couldn't copy: another app is using the clipboard. Try again.";
            return false;
        }
    }

    internal Task ToggleZone()
    {
        // Send the full list of checked zones, so unchecking one stops "use every zone" mode
        var keys = Devices.SelectMany(d => d.Zones).Where(z => z.Selected).Select(z => z.Key).ToList();
        return RunAsync(() => services.Rgb.SetTargets(keys));
    }

    internal Task SaveSize(ZoneItem zone)
    {
        if (zone.ParsedDraft is not { } size)
        {
            Error = "Enter the number of LEDs as a whole number";
            return Task.CompletedTask;
        }
        return RunAsync(() => services.Rgb.SetZoneSize(zone.Key, size));
    }

    /// <summary>Applies a change (if any), relights, then reloads so the page shows the real state.</summary>
    private async Task RunAsync(Action? change)
    {
        Busy = true;
        if (Devices.Count == 0) Loading = true;
        string? error = null;
        try
        {
            if (change is not null)
            {
                await Task.Run(change);
                services.Engine.Invalidate();
            }
        }
        catch (UserFacingException e)
        {
            error = e.Message;
        }

        try
        {
            // OpenRGB's list first: it tells whether OpenRGB already drives a graphics card
            var (list, gpus) = await Task.Run(() =>
            {
                var l = services.Rgb.ListDevices();
                return (l, services.Engine.ListGpus());
            });
            _found = [.. list.Devices, .. gpus];
            Devices.Clear();
            foreach (var d in _found) Devices.Add(new DeviceItem(d, this));
            AllSelected = list.AllSelected;
        }
        catch (UserFacingException e)
        {
            error ??= e.Message;
            Devices.Clear();
        }
        finally
        {
            Error = error;
            Loading = false;
            Busy = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }
}

public sealed class DeviceItem(DeviceInfo device, DevicesViewModel owner)
{
    public string Name => device.Name;
    public string Type => device.Type;
    public string? Note => device.Note;
    public IReadOnlyList<ZoneItem> Zones { get; } = device.Zones.Select(z => new ZoneItem(z, owner)).ToList();
}

public sealed partial class ZoneItem : ObservableObject
{
    private readonly DevicesViewModel _owner;
    private readonly bool _loading;

    public ZoneItem(ZoneInfo zone, DevicesViewModel owner)
    {
        _owner = owner;
        Key = zone.Key;
        Name = zone.Name;
        Leds = zone.Leds;
        Min = zone.Min;
        Max = zone.Max;
        Resizable = zone.Resizable;
        _loading = true;
        Selected = zone.Selected;
        Draft = zone.Leds.ToString();
        _loading = false;
    }

    public string Key { get; }
    public string Name { get; }
    public int Leds { get; }
    public int Min { get; }
    public int Max { get; }
    public bool Resizable { get; }
    public bool Fixed => !Resizable;

    /// <summary>A zone with no LEDs can't be lit, so it can't be picked until its count is set.</summary>
    public bool CanSelect => Leds > 0;

    public string LedsLabel => Leds == 1 ? "1 LED" : $"{Leds} LEDs";
    public string RangeHint => $"{Min}â€“{Max}";

    [ObservableProperty]
    public partial bool Selected { get; set; }

    /// <summary>
    /// The count as typed. Bound to the text rather than the number box's value, which only
    /// updates on Enter or focus loss, so Save appears as soon as the number changes.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    public partial string Draft { get; set; } = "";

    public int? ParsedDraft => int.TryParse(Draft?.Trim(), out var n) ? n : null;

    public bool IsDirty => ParsedDraft is { } n && n != Leds;

    partial void OnSelectedChanged(bool value)
    {
        if (!_loading) _ = _owner.ToggleZone();
    }

    [RelayCommand]
    private Task Save() => _owner.SaveSize(this);
}
