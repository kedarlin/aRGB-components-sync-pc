using System.Runtime.InteropServices;

namespace ArgbSync.Core.Lighting;

/// <summary>
/// Keeps Ambience from watching this app. The dashboard shows the color of the lights, so reading it
/// back would lock the lights onto their own color.
/// </summary>
internal static class OwnWindows
{
    private const int MinWidth = 200, MinHeight = 150; // smaller windows are tooltips and the like, not a video
    private const uint NextBelow = 2;
    private const int ExtendedStyle = -20;
    private const long ToolWindow = 0x80, NoActivate = 0x08000000;
    private const int Cloaked = 14;

    /// <summary>The window itself, or when it's one of ours, the window behind it: the one used before.</summary>
    public static nint SkipOwn(nint window)
    {
        if (window == 0 || !IsOwn(window)) return window;
        for (var next = GetWindow(window, NextBelow); next != 0; next = GetWindow(next, NextBelow))
            if (CanHoldVideo(next)) return next;
        return 0;
    }

    /// <summary>Marks the samples of a screen area where one of our windows is what you see.</summary>
    /// <returns>False when none are, so <paramref name="covered"/> can be ignored.</returns>
    public static bool FindCovered(int left, int top, int width, int height, int columns, int rows, Span<bool> covered)
    {
        covered.Clear();
        var any = false;
        for (var window = GetTopWindow(0); window != 0; window = GetWindow(window, NextBelow))
        {
            if (!IsWindowVisible(window) || !IsOwn(window) || IsIconic(window) || !GetWindowRect(window, out var ours)) continue;
            for (var row = 0; row < rows; row++)
            {
                var y = top + (int)((row + 0.5) * height / rows);
                if (y < ours.Top || y >= ours.Bottom) continue;
                for (var column = 0; column < columns; column++)
                {
                    var x = left + (int)((column + 0.5) * width / columns);
                    if (x < ours.Left || x >= ours.Right) continue;
                    // Another window can be on top of ours here
                    var visible = WindowFromPoint(new DesktopColorCapture.Point { X = x, Y = y });
                    if (visible == 0 || !IsOwn(visible)) continue;
                    covered[row * columns + column] = true;
                    any = true;
                }
            }
        }
        return any;
    }

    private static bool CanHoldVideo(nint window)
    {
        if (!IsWindowVisible(window) || IsIconic(window) || IsOwn(window)) return false;
        if ((GetWindowLongPtr(window, ExtendedStyle) & (ToolWindow | NoActivate)) != 0) return false;
        // Windows keeps suspended store apps and other desktops' windows "visible" but cloaked
        if (DwmGetWindowAttribute(window, Cloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        return GetClientRect(window, out var client) && client.Width >= MinWidth && client.Height >= MinHeight;
    }

    private static bool IsOwn(nint window)
    {
        _ = GetWindowThreadProcessId(window, out var process);
        return process == Environment.ProcessId;
    }

    [DllImport("user32.dll")]
    private static extern nint GetTopWindow(nint parent);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint direction);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out DesktopColorCapture.Rect rect);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint window, out DesktopColorCapture.Rect rect);

    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(DesktopColorCapture.Point point);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int process);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
}
