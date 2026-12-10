using System.Diagnostics;
using System.Net.Sockets;

namespace ArgbSync.Core.OpenRgb;

/// <summary>
/// Makes sure an OpenRGB server is listening. Reuses one the user already runs (GUI or service),
/// because a second instance would fight it for the same hardware; otherwise starts the copy
/// bundled with the app, headless, and stops it again when the app exits.
/// </summary>
public sealed class OpenRgbHost(int port, string bundledExe, string configDir) : IDisposable
{
    private static readonly TimeSpan StartupWait = TimeSpan.FromSeconds(20);

    private readonly Lock _gate = new();
    private Process? _process;

    /// <summary>The bundled OpenRGB next to the app's own exe.</summary>
    public static string DefaultBundledExe => Path.Combine(AppContext.BaseDirectory, "openrgb", "OpenRGB.exe");

    public bool StartedByUs => _process is { HasExited: false };

    /// <summary>
    /// Returns once OpenRGB accepts connections. Throws a user-facing error if it can't be started.
    /// Safe to call repeatedly: a no-op while the server is up.
    /// </summary>
    /// <returns>True if an OpenRGB we didn't start was already running (the user's own, or a service).</returns>
    public bool EnsureRunning()
    {
        lock (_gate)
        {
            if (IsPortOpen(port))
            {
                if (_process is not null) return false;
                Log.Info($"Using the OpenRGB that was already running on port {port}");
                return true;
            }

            if (!File.Exists(bundledExe))
                throw new UserFacingException($"OpenRGB isn't running and the bundled copy is missing ({bundledExe}). Reinstall the app.");

            if (_process is { HasExited: false })
            {
                // We started it but it isn't listening (yet): give it the rest of the startup window
                if (!WaitForPort(port, StartupWait))
                    throw new UserFacingException("The bundled OpenRGB started but didn't open its server port");
                return false;
            }

            // OpenRGB silently exits if its config folder doesn't exist
            Directory.CreateDirectory(configDir);
            var info = new ProcessStartInfo(bundledExe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(bundledExe)!,
            };
            foreach (var arg in new[]
            {
                "--server", "--server-host", "127.0.0.1", "--server-port", port.ToString(),
                "--config", configDir, "--noautoconnect",
            })
            {
                info.ArgumentList.Add(arg);
            }

            Log.Info($"Starting bundled OpenRGB on port {port}");
            _process = Process.Start(info) ?? throw new UserFacingException("Windows couldn't start the bundled OpenRGB");

            if (!WaitForPort(port, StartupWait))
            {
                var exited = _process.HasExited ? $" (it exited with code {_process.ExitCode})" : "";
                throw new UserFacingException($"The bundled OpenRGB didn't start{exited}");
            }
            return false;
        }
    }

    internal static bool IsPortOpen(int port, int timeoutMs = 500)
    {
        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(timeoutMs);
        try
        {
            client.ConnectAsync("127.0.0.1", port, timeout.Token).AsTask().GetAwaiter().GetResult();
            return true;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    private bool WaitForPort(int p, TimeSpan timeout)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < timeout)
        {
            if (IsPortOpen(p)) return true;
            if (_process is { HasExited: true }) return false;
            Thread.Sleep(250);
        }
        return false;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_process is null) return;
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    _process.WaitForExit(3000);
                }
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                Log.Error("Stopping the bundled OpenRGB failed", e);
            }
            _process.Dispose();
            _process = null;
        }
    }
}
