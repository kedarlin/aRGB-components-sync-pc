using ArgbSync.Core.Audio;
using ArgbSync.Core.Lighting;
using OpenRGB.NET;

namespace ArgbSync.Core.Visuals;

/// <summary>What one frame of the skyline shows.</summary>
public readonly ref struct SkylineFrame
{
    /// <summary>Music levels, 0-1, low notes first (<see cref="SpectrumAnalyzer.BandCount"/> of them).</summary>
    public required ReadOnlySpan<float> Bands { get; init; }

    /// <summary>One color per building, left to right (<see cref="SkylineRenderer.Buildings"/> of them).</summary>
    public required ReadOnlySpan<Color> Colors { get; init; }

    /// <summary>The beat pulse, 0-1.</summary>
    public double Beat { get; init; }

    /// <summary>The brightness setting, 0-1. The city dims with the lights, but never disappears.</summary>
    public double Brightness { get; init; }

    /// <summary>False when nothing is playing: the city breathes gently instead of going flat.</summary>
    public bool Playing { get; init; }

    /// <summary>Where the mouse is, in the same units as the width, or NaN when it's elsewhere.</summary>
    public double PointerX { get; init; }

    public TimeSpan Elapsed { get; init; }
}

/// <summary>
/// Draws a neon city whose buildings are the music's levels, into a pixel buffer. It fills plain rectangles in
/// memory rather than handing WPF thousands of tiny shapes, which keeps a frame cheap and lets tests check it.
/// </summary>
public sealed class SkylineRenderer
{
    private const double BuildingWidth = 34;
    private const double MaxWaveAge = 2;
    private const double WaveSpeed = 620;
    private const int SkySteps = 1024;
    private const uint Background = 0xFF08080C, FarBuilding = 0xFF12121C, Mast = 0xFF343444;
    private static readonly Color Wall = new(10, 10, 17);
    private static readonly Color Unlit = new(96, 96, 120);
    private static readonly float[] Noise = MakeNoise();

    private readonly List<(double X, double Age, double Strength)> _waves = [];
    private readonly uint[] _sky = new uint[SkySteps];
    private ushort[] _skyMap = [];
    private uint[] _pixels = [];
    private double _time, _lastBeat, _sinceWave = MaxWaveAge;
    private double _scale = 1;
    private int _horizon; // in pixels

    public int PixelWidth { get; private set; }
    public int PixelHeight { get; private set; }

    /// <summary>How many buildings fit the current width.</summary>
    public int Buildings { get; private set; }

    /// <summary>The last frame, top row first, as 0xAARRGGBB.</summary>
    public uint[] Pixels => _pixels;

    private double Width => PixelWidth / _scale;
    private double Horizon => _horizon / _scale;

    /// <param name="scale">Pixels per unit, so the city keeps its size on high-DPI screens.</param>
    public void Resize(int pixelWidth, int pixelHeight, double scale)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelHeight, 1);
        if (pixelWidth == PixelWidth && pixelHeight == PixelHeight && scale == _scale) return;

        (PixelWidth, PixelHeight, _scale) = (pixelWidth, pixelHeight, scale);
        _horizon = Math.Max(1, (int)(pixelHeight * 0.82));
        _pixels = new uint[pixelWidth * pixelHeight];
        Buildings = Math.Max(12, (int)Math.Round(Width / BuildingWidth));

        // How far each sky pixel is from the glow's center, so a frame only looks colors up
        _skyMap = new ushort[pixelWidth * _horizon];
        double cx = pixelWidth / 2.0, reach = pixelWidth * 0.6;
        for (var y = 0; y < _horizon; y++)
            for (var x = 0; x < pixelWidth; x++)
                _skyMap[y * pixelWidth + x] =
                    (ushort)Math.Min(SkySteps - 1, Math.Sqrt((x - cx) * (x - cx) + (y - _horizon) * (y - _horizon)) / reach * SkySteps);
    }

    /// <summary>Sends a wave through the city from a point the user clicked.</summary>
    public void Tap(double x)
    {
        if (_waves.Count < 8) _waves.Add((x, 0, 0.75));
    }

    public void Render(in SkylineFrame frame)
    {
        if (PixelWidth == 0) return;
        var elapsed = Math.Clamp(frame.Elapsed.TotalSeconds, 0, 0.1); // a paused window must not jump ahead
        _time += elapsed;
        var beat = frame.Playing ? Math.Clamp(frame.Beat, 0, 1) : 0.12 + 0.08 * Math.Sin(_time * 1.4);
        MoveWaves(elapsed, frame.Playing ? beat : 0);

        var dim = 0.2 + 0.8 * Math.Clamp(frame.Brightness, 0, 1);
        var middle = ColorAt(frame.Colors, 0.5, dim);
        DrawSky(middle, ColorAt(frame.Colors, 0.3, dim), beat);
        DrawRing(middle, beat);
        DrawFarBuildings();
        DrawBuildings(frame, beat, dim);
        DrawTraffic(frame.Colors, dim);
        DrawReflection();
        FillPixels(0, _horizon - Px(1), PixelWidth, Math.Max(1, Px(2)), Pack(Hot(middle, 0.5)));
        DrawRain();
    }

    /// <summary>How high a building reaches, 0-1, before its own height is added.</summary>
    private double LevelAt(in SkylineFrame frame, double x)
    {
        var fromCenter = Math.Abs(x / Width * 2 - 1); // bass in the middle, treble at both ends
        double level;
        if (frame.Playing)
        {
            var at = Math.Clamp(fromCenter, 0, 1) * (frame.Bands.Length - 1);
            var i = (int)at;
            level = frame.Bands[i] + (frame.Bands[Math.Min(i + 1, frame.Bands.Length - 1)] - frame.Bands[i]) * (at - i);
        }
        else
        {
            level = 0.16 + 0.08 * Math.Sin(_time * 1.3 + fromCenter * 9);
        }

        if (!double.IsNaN(frame.PointerX)) level += 0.4 * Bell((x - frame.PointerX) / 70);
        foreach (var (from, age, strength) in _waves)
            level += strength * Bell((Math.Abs(x - from) - age * WaveSpeed) / 46) * (1 - age / MaxWaveAge);
        return Math.Clamp(level, 0, 1);
    }

    private void MoveWaves(double elapsed, double beat)
    {
        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            var wave = _waves[i];
            wave.Age += elapsed;
            if (wave.Age >= MaxWaveAge) _waves.RemoveAt(i);
            else _waves[i] = wave;
        }

        // Now and then a strong beat sends its own wave
        _sinceWave += elapsed;
        if (beat > 0.6 && _lastBeat <= 0.6 && _sinceWave > 1.8)
        {
            _sinceWave = 0;
            _waves.Add((Width * (0.2 + 0.6 * Hash((int)(_time * 7))), 0, 0.35));
        }
        _lastBeat = beat;
    }

    private void DrawSky(Color near, Color far, double beat)
    {
        double nearGlow = 0.38 + 0.3 * beat, farGlow = 0.13 + 0.08 * beat;
        for (var i = 0; i < SkySteps; i++)
        {
            var t = (double)i / SkySteps;
            var mix = Math.Min(1, t / 0.45);
            var glow = t < 0.45 ? nearGlow + (farGlow - nearGlow) * mix : farGlow * (1 - (t - 0.45) / 0.55);
            _sky[i] = Pack(Over(Background, Mix(near, far, mix), glow));
        }
        for (var i = 0; i < _skyMap.Length; i++) _pixels[i] = _sky[_skyMap[i]];
    }

    private void DrawRing(Color color, double beat)
    {
        var size = Horizon / 344;
        double radius = (142 + 9 * beat) * size * _scale, cx = PixelWidth / 2.0, cy = _horizon - 170 * size * _scale;
        double glow = 14 * _scale, line = 1.8 * _scale, strength = 0.6 + 0.4 * beat;
        var hot = Hot(color, 0.55);
        int top = Math.Max(0, (int)(cy - radius - glow)), bottom = Math.Min(_horizon - 1, (int)(cy + radius + glow));
        double outer = (radius + glow) * (radius + glow), inner = Math.Max(0, radius - glow) * Math.Max(0, radius - glow);
        int left = Math.Max(0, (int)(cx - radius - glow)), right = Math.Min(PixelWidth - 1, (int)(cx + radius + glow));
        for (var y = top; y <= bottom; y++)
        {
            var dy = (y - cy) * (y - cy);
            for (var x = left; x <= right; x++)
            {
                var d2 = dy + (x - cx) * (x - cx);
                if (d2 > outer || d2 < inner) continue;
                var off = Math.Abs(Math.Sqrt(d2) - radius);
                var fade = 1 - off / glow;
                ref var pixel = ref _pixels[y * PixelWidth + x];
                pixel = Pack(Over(pixel, color, 0.4 * fade * fade * strength));
                var core = Math.Clamp(line + 0.5 - off, 0, 1); // half a pixel of blur keeps the circle smooth
                if (core > 0) pixel = Pack(Over(pixel, hot, core * strength));
            }
        }
    }

    private void DrawFarBuildings()
    {
        var count = Buildings + 4;
        var width = Width / Buildings * 1.07;
        for (var i = 0; i < count; i++)
        {
            var height = (0.2 + 0.44 * Hash(i + 90)) * Horizon;
            Fill((i - 1.5) * width, Horizon - height, width * (0.8 + 0.7 * Hash(i)), height, FarBuilding);
        }
    }

    private void DrawBuildings(in SkylineFrame frame, double beat, double dim)
    {
        var width = Width / Buildings;
        var flicker = (int)(_time * 2);
        for (var i = 0; i < Buildings; i++)
        {
            double left = i * width, center = left + width / 2;
            var color = ColorAt(frame.Colors, (i + 0.5) / Buildings, dim);
            var level = LevelAt(frame, center);

            var lowest = (0.11 + 0.23 * Hash(i)) * Horizon;
            var tallest = Math.Max(lowest, Horizon * 0.76);
            var height = lowest + level * (tallest - lowest) * (0.72 + 0.28 * Hash(i + 7));
            double x = left + 2, w = width - 4, top = Horizon - height;
            var cut = Hash(i + 31) > 0.5 ? 9.0 : 0;

            // Outline first, then the wall inside it
            DrawBlock(x, top, w, height, cut, Pack(Mix(Wall, Hot(color, 0.1), 0.55 + 0.4 * level)));
            DrawBlock(x + 1.2, top + 1.2, w - 2.4, height, cut, Pack(Wall));
            Fill(x + cut, top - 1, w - cut, 3, Pack(Hot(color, 0.45)));

            var rows = (int)((height - 12) / 10);
            var windowWidth = (w - 6) / 3;
            for (var row = 0; row < rows; row++)
            {
                var up = (double)row / Math.Max(1, rows);
                for (var column = 0; column < 3; column++)
                {
                    // The top floors switch lights on and off
                    var lit = Hash(i * 53 + row * 7 + column * 3 + (row > rows - 4 ? flicker : 0));
                    if (lit < 0.24) continue;
                    Fill(x + 4 + column * windowWidth, Horizon - 10 - row * 10, windowWidth - 2.5, 5,
                        Pack(Mix(Wall, Hot(color, 0.35 * up), 0.2 + 0.75 * up * lit)));
                }
            }

            if (Hash(i + 60) <= 0.72) continue;
            Fill(center, top - 18, 1.5, 17, Mast);
            Fill(center - 1.5, top - 21, 4.5, 4.5, Pack(Mix(Wall, Hot(color, 0.6), 0.4 + 0.6 * beat)));
        }
    }

    /// <summary>A building's shape: a rectangle down to the horizon with its top left corner cut off.</summary>
    private void DrawBlock(double x, double y, double w, double h, double cut, uint color)
    {
        for (var line = 0; line < Px(cut); line++)
        {
            var inset = cut - line / _scale;
            Fill(x + inset, y + line / _scale, w - inset, 1 / _scale, color);
        }
        Fill(x, y + cut, w, h - cut, color);
    }

    private void DrawTraffic(ReadOnlySpan<Color> colors, double dim)
    {
        const double length = 70;
        var loop = Width + 2 * length;
        for (var i = 0; i < 7; i++)
        {
            var direction = i % 2 == 0 ? -1 : 1;
            var travelled = Hash(i) * Width + direction * _time * (60 + 110 * Hash(i + 5));
            var head = (travelled % loop + loop) % loop - length;
            var color = Hot(ColorAt(colors, i / 7.0, dim), 0.6);
            // Low enough to stay clear of the page title
            int y = Px((0.36 + 0.4 * Hash(i + 11)) * Horizon), thickness = Math.Max(1, Px(2.2)), pixels = Px(length), start = Px(head);
            for (var p = 0; p < pixels; p++)
            {
                var x = start - direction * p;
                if (x < 0 || x >= PixelWidth) continue;
                for (var row = y; row < Math.Min(y + thickness, _horizon); row++)
                {
                    ref var pixel = ref _pixels[row * PixelWidth + x];
                    pixel = Pack(Over(pixel, color, 0.95 * (1 - (double)p / pixels)));
                }
            }
        }
    }

    /// <summary>The wet street: the city upside down, squashed, rippling, and fading toward the bottom.</summary>
    private void DrawReflection()
    {
        var depth = PixelHeight - _horizon;
        for (var y = 0; y < depth; y++)
        {
            var source = Math.Max(0, _horizon - 1 - (int)(y * 2.4)) * PixelWidth;
            var target = (_horizon + y) * PixelWidth;
            var units = y / _scale;
            var shift = (int)Math.Round(Math.Sin(units * 0.5 + _time * 3) * (1 + units * 0.06) * _scale);
            var light = 0.55 * (1 - (double)y / depth) * ((int)(units / 2) % 2 == 0 ? 1 : 0.6);
            var amount = (uint)(light * 256);
            for (var x = 0; x < PixelWidth; x++)
            {
                var c = _pixels[source + Math.Clamp(x + shift, 0, PixelWidth - 1)];
                // Fade to the background, two channels at once
                var redBlue = ((c & 0xFF00FF) * amount + (Background & 0xFF00FF) * (256 - amount)) >> 8 & 0xFF00FF;
                var green = ((c & 0x00FF00) * amount + (Background & 0x00FF00) * (256 - amount)) >> 8 & 0x00FF00;
                _pixels[target + x] = 0xFF000000 | redBlue | green;
            }
        }
    }

    private void DrawRain()
    {
        var drop = new Color(214, 214, 226);
        var height = PixelHeight / _scale;
        for (var i = 0; i < 70; i++)
        {
            var y = (Hash(i) * height + _time * (420 + 260 * Hash(i + 3))) % height;
            int x = Px(Hash(i + 200) * Width), top = Px(y), length = Px(17);
            for (var p = 0; p < length; p++)
            {
                int px = x - p * 3 / 17, py = top + p;
                if (px < 0 || px >= PixelWidth || py >= PixelHeight) continue;
                ref var pixel = ref _pixels[py * PixelWidth + px];
                pixel = Pack(Over(pixel, drop, 0.13));
            }
        }
    }

    private void Fill(double x, double y, double w, double h, uint color)
    {
        int left = Px(x), top = Px(y), right = Px(x + w), bottom = Px(y + h);
        if (right > left && bottom > top) FillPixels(left, top, right - left, bottom - top, color, _horizon);
    }

    private void FillPixels(int x, int y, int w, int h, uint color, int maxBottom = int.MaxValue)
    {
        int left = Math.Clamp(x, 0, PixelWidth), right = Math.Clamp(x + w, 0, PixelWidth);
        var bottom = Math.Min(Math.Min(y + h, PixelHeight), maxBottom);
        if (right <= left) return;
        for (var row = Math.Max(0, y); row < bottom; row++) _pixels.AsSpan(row * PixelWidth + left, right - left).Fill(color);
    }

    private int Px(double units) => (int)Math.Round(units * _scale);

    private static Color ColorAt(ReadOnlySpan<Color> colors, double position, double dim)
    {
        var c = colors[Math.Clamp((int)(position * colors.Length), 0, colors.Length - 1)];
        // Black means the lights have no color yet (Ambience waiting for the screen): show an unlit city
        if (c is { R: 0, G: 0, B: 0 }) return ColorMath.Scale(Unlit, dim);
        // Breathing fades almost to black; the city keeps a glow at the bottom of each breath
        double peak = Peak(c);
        return ColorMath.Scale(c, dim * (60 + peak * 195 / 255) / peak);
    }

    /// <summary>
    /// A brighter, whiter version for highlights. Only as white as the color is bright: plain white
    /// would turn a dim blue grey.
    /// </summary>
    private static Color Hot(Color c, double amount)
    {
        var peak = Peak(c);
        return Mix(c, new Color(peak, peak, peak), amount);
    }

    private static byte Peak(Color c) => Math.Max(c.R, Math.Max(c.G, c.B));

    private static Color Mix(Color a, Color b, double amount) => AccentPalette.Mix(a, b, Math.Clamp(amount, 0, 1));

    private static Color Over(uint below, Color above, double amount) =>
        Mix(new Color((byte)(below >> 16), (byte)(below >> 8), (byte)below), above, amount);

    private static uint Pack(Color c) => 0xFF000000 | (uint)c.R << 16 | (uint)c.G << 8 | c.B;

    private static double Bell(double x) => Math.Exp(-x * x);

    /// <summary>The same "random" number every time for the same input, so the city keeps its shape.</summary>
    private static double Hash(int i) => Noise[i & (Noise.Length - 1)];

    private static float[] MakeNoise()
    {
        var random = new Random(2077);
        var noise = new float[4096];
        for (var i = 0; i < noise.Length; i++) noise[i] = random.NextSingle();
        return noise;
    }
}
