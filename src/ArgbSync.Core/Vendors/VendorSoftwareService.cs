using System.ComponentModel;
using System.Diagnostics;
using System.ServiceProcess;
using System.Text;
using ArgbSync.Core.Settings;

namespace ArgbSync.Core.Vendors;

/// <summary>Finds conflicting vendor software and pauses or resumes it.</summary>
public sealed class VendorSoftwareService(SettingsStore settings)
{
    private const int ErrorCancelled = 1223; // the user said No to the admin prompt
    private static readonly TimeSpan ElevatedTimeout = TimeSpan.FromMinutes(3); // includes time spent answering the prompt

    public IReadOnlyList<VendorStatus> Scan()
    {
        var snapshot = TakeSnapshot();
        List<VendorStatus> found = [];
        settings.Update(s =>
        {
            var paused = s.PausedSoftware.ToHashSet();
            found = VendorScan.Evaluate(snapshot, paused, s.IgnoredSoftware.ToHashSet());
            s.PausedSoftware = [.. paused.Order()];
        });
        return found;
    }

    /// <summary>Software whose warning the user hid, for the "Show again" list.</summary>
    public IReadOnlyList<VendorSoftware> Ignored() =>
        settings.Get(s => s.IgnoredSoftware.Select(VendorSoftware.Find).OfType<VendorSoftware>().ToList());

    /// <summary>Stops the program until the user resumes it (or reboots). May show the Windows admin prompt.</summary>
    public void Pause(string id)
    {
        var software = VendorSoftware.Find(id) ?? throw new ArgumentException($"Unknown software {id}");
        var services = TakeSnapshot().RunningServices(software).ToList();
        if (services.Count > 0)
        {
            // One admin prompt covers both, and also closes helper apps that run elevated
            var script = new StringBuilder($"$ErrorActionPreference = 'Stop'; Stop-Service -Name {PsList(services)} -Force; ");
            if (software.Processes.Length > 0)
                script.Append($"Stop-Process -Name {PsList(software.Processes)} -Force -ErrorAction SilentlyContinue");
            RunElevated(script.ToString());
        }
        else
        {
            foreach (var process in software.Processes.SelectMany(Process.GetProcessesByName))
            {
                using (process)
                {
                    try { process.Kill(entireProcessTree: true); }
                    catch (Exception e) when (e is Win32Exception or InvalidOperationException) { Log.Error($"Couldn't close {process.ProcessName}", e); }
                }
            }
        }
        settings.Update(s => s.PausedSoftware = [.. s.PausedSoftware.Append(id).Distinct().Order()]);
    }

    public void Resume(string id)
    {
        var software = VendorSoftware.Find(id) ?? throw new ArgumentException($"Unknown software {id}");
        var services = TakeSnapshot().InstalledServices(software).ToList();
        if (services.Count > 0)
            RunElevated($"$ErrorActionPreference = 'Stop'; Start-Service -Name {PsList(services)}");
        settings.Update(s => s.PausedSoftware.Remove(id));
    }

    public void Ignore(string id) =>
        settings.Update(s => s.IgnoredSoftware = [.. s.IgnoredSoftware.Append(id).Distinct().Order()]);

    public void Unignore(string id) => settings.Update(s => s.IgnoredSoftware.Remove(id));

    private static SystemSnapshot TakeSnapshot()
    {
        var wanted = VendorSoftware.All.SelectMany(s => s.Services).Select(n => n.ToLowerInvariant()).ToHashSet();
        var services = new Dictionary<string, bool>();
        foreach (var service in ServiceController.GetServices())
        {
            using (service)
            {
                var name = service.ServiceName.ToLowerInvariant();
                if (wanted.Contains(name)) services[name] = service.Status == ServiceControllerStatus.Running;
            }
        }

        var processes = new HashSet<string>();
        foreach (var name in VendorSoftware.All.SelectMany(s => s.Processes))
        {
            var running = Process.GetProcessesByName(name);
            if (running.Length > 0) processes.Add(name.ToLowerInvariant());
            foreach (var p in running) p.Dispose();
        }
        return new SystemSnapshot(services, processes);
    }

    private static string PsList(IEnumerable<string> names) =>
        string.Join(",", names.Select(n => "'" + n.Replace("'", "''") + "'"));

    /// <summary>Runs a PowerShell script as admin. Windows shows its permission prompt first.</summary>
    private static void RunElevated(string script)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var info = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = true, // required for the admin prompt
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand {encoded}",
        };

        Process? process;
        try
        {
            process = Process.Start(info);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ErrorCancelled)
        {
            throw new UserFacingException("Windows admin permission was declined", e);
        }
        if (process is null) throw new UserFacingException("Windows couldn't start the admin task");

        using (process)
        {
            if (!process.WaitForExit(ElevatedTimeout))
                throw new UserFacingException("Windows took too long to stop or start the services");
            if (process.ExitCode != 0)
                throw new UserFacingException($"Windows couldn't stop or start the services (exit code {process.ExitCode})");
        }
    }
}
