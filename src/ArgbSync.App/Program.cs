using ArgbSync.Core;
using Velopack;

namespace ArgbSync.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Must run first: the installer and updater start the exe with special arguments,
        // handled here before any window opens
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => AutoStart.Disable())
            .Run();

        using var instance = new SingleInstance("aRGBSync");
        if (!instance.IsFirst)
        {
            // Already running (often hidden in the tray): bring that window up instead
            instance.SignalFirst();
            return;
        }

        var app = new App(instance, background: args.Contains(AutoStart.BackgroundArg));
        app.InitializeComponent();
        app.Run();
    }
}
