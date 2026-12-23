using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenRGB.NET;

namespace ArgbSync.Core.Lighting;

/// <summary>Copies the visible player area to a reusable, low-resolution bitmap.</summary>
internal sealed class DesktopColorCapture : IDisposable
{
    private const int SampleWidth = 48;
    private const int SampleHeight = 30;
    // Plain SRCCOPY. CAPTUREBLT would also grab layered windows, which video doesn't need:
    // it makes each copy slower and can make the mouse cursor flicker.
    private const int CopyScreen = 0x00CC0020;
    private const int ColorOnColor = 3;
    private static readonly TimeSpan CoveredCheckInterval = TimeSpan.FromMilliseconds(200);
    private const uint DefaultToPrimary = 1;
    private const uint DefaultToNearest = 2;

    private readonly VibrantColorPicker _picker = new();
    private long _lastPick = Stopwatch.GetTimestamp();
    private readonly bool[] _covered = new bool[SampleWidth * SampleHeight];
    private bool _anyCovered;
    private long _coveredCheckedAt;
    private nint _memoryDc;
    private nint _bitmap;
    private nint _originalBitmap;
    private nint _pixels;

    public unsafe Color? Read(AmbienceRegion? region)
    {
        var source = region is null ? GetActiveSource() : GetSelectedSource(region);
        if (source.Width <= 0 || source.Height <= 0) return null;

        var screen = GetDC(0);
        if (screen == 0) return null;
        try
        {
            if (_memoryDc == 0 && !CreateBitmap(screen)) return null;

            // In automatic mode, cut back the browser chrome and outer player controls.
            var insetX = region is null ? source.Width / 10 : 0;
            var insetY = region is null ? source.Height / 10 : 0;
            int left = source.Left + insetX, top = source.Top + insetY;
            int width = source.Width - 2 * insetX, height = source.Height - 2 * insetY;
            if (!StretchBlt(_memoryDc, 0, 0, SampleWidth, SampleHeight, screen, left, top, width, height, CopyScreen) || !GdiFlush())
            {
                Dispose();
                return null;
            }

            var pixelValues = new ReadOnlySpan<uint>((void*)_pixels, SampleWidth * SampleHeight);
            Span<Color> colors = stackalloc Color[SampleWidth * SampleHeight];
            for (var i = 0; i < colors.Length; i++)
            {
                var pixel = pixelValues[i]; // A 32-bit BI_RGB bitmap stores blue, green, red, then padding.
                colors[i] = new Color((byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel);
            }

            var now = Stopwatch.GetTimestamp();
            if (_coveredCheckedAt == 0 || Stopwatch.GetElapsedTime(_coveredCheckedAt, now) >= CoveredCheckInterval)
            {
                _coveredCheckedAt = now;
                _anyCovered = OwnWindows.FindCovered(left, top, width, height, SampleWidth, SampleHeight, _covered);
            }
            var elapsed = Stopwatch.GetElapsedTime(_lastPick, now);
            _lastPick = now;
            return _picker.Next(colors, SampleWidth, (float)elapsed.TotalSeconds, _anyCovered ? _covered : default);
        }
        finally
        {
            _ = ReleaseDC(0, screen);
        }
    }

    private bool CreateBitmap(nint screen)
    {
        _memoryDc = CreateCompatibleDC(screen);
        if (_memoryDc == 0) return false;

        var info = new BitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            Width = SampleWidth,
            Height = -SampleHeight,
            Planes = 1,
            BitsPerPixel = 32,
        };
        _bitmap = CreateDIBSection(screen, ref info, 0, out _pixels, 0, 0);
        if (_bitmap != 0 && _pixels != 0)
        {
            _originalBitmap = SelectObject(_memoryDc, _bitmap);
            if (_originalBitmap != 0 && _originalBitmap != -1)
            {
                _ = SetStretchBltMode(_memoryDc, ColorOnColor);
                return true;
            }
        }

        Dispose();
        return false;
    }

    private static Rect GetSelectedSource(AmbienceRegion region)
    {
        const int virtualLeft = 76, virtualTop = 77, virtualWidth = 78, virtualHeight = 79;
        var left = GetSystemMetrics(virtualLeft);
        var top = GetSystemMetrics(virtualTop);
        return new Rect
        {
            Left = Math.Max(left, region.Left),
            Top = Math.Max(top, region.Top),
            Right = Math.Min(left + GetSystemMetrics(virtualWidth), region.Right),
            Bottom = Math.Min(top + GetSystemMetrics(virtualHeight), region.Bottom),
        };
    }

    private static Rect GetActiveSource()
    {
        var window = OwnWindows.SkipOwn(GetForegroundWindow());
        var monitor = MonitorFromWindow(window, window == 0 ? DefaultToPrimary : DefaultToNearest);
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info)) return default;

        var source = info.Monitor;
        if (window != 0 && GetClientRect(window, out var client))
        {
            var topLeft = new Point();
            var bottomRight = new Point { X = client.Right, Y = client.Bottom };
            if (ClientToScreen(window, ref topLeft) && ClientToScreen(window, ref bottomRight))
            {
                var visibleClient = new Rect
                {
                    Left = Math.Max(source.Left, topLeft.X),
                    Top = Math.Max(source.Top, topLeft.Y),
                    Right = Math.Min(source.Right, bottomRight.X),
                    Bottom = Math.Min(source.Bottom, bottomRight.Y),
                };
                if (visibleClient.Width >= SampleWidth && visibleClient.Height >= SampleHeight)
                    source = visibleClient;
            }
        }
        return source;
    }

    public void Dispose()
    {
        if (_originalBitmap != 0 && _originalBitmap != -1) _ = SelectObject(_memoryDc, _originalBitmap);
        if (_memoryDc != 0) _ = DeleteDC(_memoryDc);
        if (_bitmap != 0) _ = DeleteObject(_bitmap);
        _originalBitmap = _memoryDc = _bitmap = _pixels = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitsPerPixel;
        public uint Compression, ImageSize;
        public int XPixelsPerMeter, YPixelsPerMeter;
        public uint ColorsUsed, ImportantColors;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint window, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(nint window, ref Point point);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint dc, ref BitmapInfoHeader info, uint usage,
        out nint pixels, nint section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint dc, nint obj);

    [DllImport("gdi32.dll")]
    private static extern int SetStretchBltMode(nint dc, int mode);

    [DllImport("gdi32.dll")]
    private static extern bool StretchBlt(nint destination, int x, int y, int width, int height,
        nint source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, int operation);

    [DllImport("gdi32.dll")]
    private static extern bool GdiFlush();

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint obj);
}
