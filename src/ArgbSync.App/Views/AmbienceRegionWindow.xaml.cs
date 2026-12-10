using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using ArgbSync.Core.Lighting;

namespace ArgbSync.App.Views;

public partial class AmbienceRegionWindow : Window
{
    private Point? _start;

    public AmbienceRegionWindow() => InitializeComponent();

    public AmbienceRegion? Region { get; private set; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        const int virtualLeft = 76, virtualTop = 77, virtualWidth = 78, virtualHeight = 79;
        const uint keepZOrder = 0x0004;
        var handle = new WindowInteropHelper(this).Handle;
        if (!SetWindowPos(handle, 0, GetSystemMetrics(virtualLeft), GetSystemMetrics(virtualTop),
                GetSystemMetrics(virtualWidth), GetSystemMetrics(virtualHeight), keepZOrder))
        {
            DialogResult = false;
            return;
        }

        // Place the instructions near the pointer on the user's current display.
        var pointer = Mouse.GetPosition(Surface);
        Canvas.SetLeft(Instructions, Math.Clamp(pointer.X - Instructions.ActualWidth / 2, 12,
            Math.Max(12, Surface.ActualWidth - Instructions.ActualWidth - 12)));
        Canvas.SetTop(Instructions, Math.Clamp(pointer.Y - 60, 12,
            Math.Max(12, Surface.ActualHeight - Instructions.ActualHeight - 12)));
        Activate();
    }

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        if (!CaptureMouse()) return;
        _start = e.GetPosition(Surface);
        UpdateSelection(_start.Value, _start.Value);
        Selection.Visibility = Visibility.Visible;
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (_start is { } start && IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
            UpdateSelection(start, e.GetPosition(Surface));
    }

    private void OnDragEnd(object sender, MouseButtonEventArgs e)
    {
        if (_start is not { } start) return;
        _start = null;
        ReleaseMouseCapture();
        var first = Surface.PointToScreen(start);
        var last = Surface.PointToScreen(e.GetPosition(Surface));
        if (Math.Abs(first.X - last.X) < 32 || Math.Abs(first.Y - last.Y) < 24)
        {
            Selection.Visibility = Visibility.Collapsed;
            return;
        }

        Region = new AmbienceRegion(
            (int)Math.Floor(Math.Min(first.X, last.X)), (int)Math.Floor(Math.Min(first.Y, last.Y)),
            (int)Math.Ceiling(Math.Max(first.X, last.X)), (int)Math.Ceiling(Math.Max(first.Y, last.Y)));
        DialogResult = true;
    }

    private void UpdateSelection(Point start, Point end)
    {
        Canvas.SetLeft(Selection, Math.Min(start.X, end.X));
        Canvas.SetTop(Selection, Math.Min(start.Y, end.Y));
        Selection.Width = Math.Abs(start.X - end.X);
        Selection.Height = Math.Abs(start.Y - end.Y);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) DialogResult = false;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
