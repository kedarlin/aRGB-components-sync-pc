using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ArgbSync.App.Services;
using ArgbSync.App.Views;
using ArgbSync.Core;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using H.NotifyIcon.Core;

namespace ArgbSync.App;

public partial class App : Application
{
    private readonly SingleInstance _instance;
    private readonly bool _startInBackground;
    private AppServices? _services;
    private MainWindow? _window;
    private TaskbarIcon? _tray;
    private MenuItem? _trayMusicItem;

    public App(SingleInstance instance, bool background)
    {
        _instance = instance;
        _startInBackground = background;
    }

    public static new App Current => (App)Application.Current;

    /// <summary>True once the user chose Quit, so closing the window really exits.</summary>
    public bool IsQuitting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("Unhandled error", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task error", args.Exception);
            args.SetObserved();
        };

        _services = new AppServices();
        Log.Info($"Starting {AppPaths.AppName} {_services.Updates.CurrentVersion} on Windows {Environment.OSVersion.Version}" +
                 (_startInBackground ? ", at sign-in" : ""));
        _window = new MainWindow(_services);
        ThemeService.Apply(_services.Settings.Get(s => s.Theme), _window);
        CreateTrayIcon();

        if (_startInBackground) _window.PrepareHidden();
        else _window.Show();

        _instance.ListenForShowRequests(() => Dispatcher.BeginInvoke(ShowMainWindow));
        _services.Engine.StateChanged += () => Dispatcher.BeginInvoke(UpdateTrayMenu);

        // Starting OpenRGB can take a while; the window is already up and shows progress
        Task.Run(() =>
        {
            try
            {
                _services.Start();
            }
            catch (Exception ex)
            {
                Log.Error("Startup failed", ex);
            }
        });
    }

    public void ShowMainWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public void Quit()
    {
        IsQuitting = true;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _services?.Dispose(); // leaves the lights on the static color and stops our OpenRGB
        Log.Info("Exited");
        base.OnExit(e);
    }

    /// <summary>Stops everything that holds files in the install folder, so an update can replace them.</summary>
    public void PrepareForUpdate()
    {
        IsQuitting = true;
        _tray?.Dispose();
        _tray = null;
        _services?.Dispose();
        _services = null;
    }

    private void CreateTrayIcon()
    {
        _trayMusicItem = new MenuItem { Header = "Music sync", IsCheckable = true };
        _trayMusicItem.Click += (_, _) =>
        {
            var on = _trayMusicItem.IsChecked;
            Task.Run(() => _services?.Engine.SetVisualizer(on));
        };

        var open = new MenuItem { Header = "Open aRGB Sync" };
        open.Click += (_, _) => ShowMainWindow();
        var quit = new MenuItem { Header = "Quit" };
        quit.Click += (_, _) => Quit();

        var menu = new ContextMenu();
        menu.Items.Add(open);
        menu.Items.Add(_trayMusicItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(quit);
        menu.Opened += (_, _) => UpdateTrayMenu();

        _tray = new TaskbarIcon
        {
            ToolTipText = AppPaths.AppName,
            IconSource = new BitmapImage(new Uri("pack://application:,,,/Assets/app.ico")),
            ContextMenu = menu,
            MenuActivation = PopupActivationMode.RightClick,
            NoLeftClickDelay = true,
            LeftClickCommand = new RelayCommand(ShowMainWindow),
        };
        // Created in code rather than inside a window, so it must be created explicitly.
        // Efficiency mode stays off: Windows would throttle the lighting loop.
        _tray.ForceCreate(enablesEfficiencyMode: false);
    }

    private void UpdateTrayMenu()
    {
        if (_trayMusicItem is not null && _services is not null)
            _trayMusicItem.IsChecked = _services.Engine.VisualizerOn;
    }

    private static void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled UI error", e.Exception);
        e.Handled = true; // keep the lights running; the log has the details
    }
}
