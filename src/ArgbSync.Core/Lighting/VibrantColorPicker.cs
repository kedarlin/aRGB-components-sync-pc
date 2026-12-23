using OpenRGB.NET;

namespace ArgbSync.Core.Lighting;

/// <summary>Picks the color that stands out in the picture, not the one covering the most area.</summary>
internal sealed class VibrantColorPicker
{
    private const int Bins = 24;              // 15 degrees of hue each
    private const float MinArea = 0.04f;      // a player's progress bar covers 2-3% of the picture and must not win
    private const float EnoughArea = 0.15f;   // more than this earns nothing extra, or a film's tint would always win
    private const float SwitchMargin = 1.1f;  // a new hue must win by 10% to take over, so two close ones don't flicker
    private const float GreyScore = 0.02f;    // below this the scene counts as colorless
    private const float FullScore = 0.06f;    // above this the vivid color is used fully
    private const float Boost = 0.8f;         // extra saturation, 0 = off; LEDs make pale colors look paler still
    private const float Black = 0.1f;         // darker than this is black: a movie's bars, or night with nothing in it
    private const float DarkAbove = 0.9f;     // the lights go off when more of the picture than this is black...
    private const float LitBelow = 0.8f;      // ...and come back below this. The gap stops them flickering at one limit
    private const float EaseSeconds = 0.06f;  // short, because ScreenAmbience smooths each LED frame as well

    private int _heldBin = -1;
    private bool _started, _dark;
    private float _r, _g, _b;

    /// <param name="pixels">The picture, top row first.</param>
    /// <param name="width">Pixels per row.</param>
    /// <param name="elapsedSeconds">Time since the previous picture.</param>
    /// <param name="covered">Pixels to leave out, or empty to use them all.</param>
    public Color Next(ReadOnlySpan<Color> pixels, int width, float elapsedSeconds, ReadOnlySpan<bool> covered = default)
    {
        Span<float> area = stackalloc float[Bins], vivid = stackalloc float[Bins];
        Span<float> pure = stackalloc float[Bins];
        Span<float> red = stackalloc float[Bins], green = stackalloc float[Bins], blue = stackalloc float[Bins];
        area.Clear();
        vivid.Clear();
        pure.Clear();
        red.Clear();
        green.Clear();
        blue.Clear();
        int seen = 0, black = 0;
        float whole = 0, total = 0, avgR = 0, avgG = 0, avgB = 0;
        var height = pixels.Length / width;

        for (var i = 0; i < pixels.Length; i++)
        {
            if (!covered.IsEmpty && covered[i]) continue;
            float r = pixels[i].R / 255f, g = pixels[i].G / 255f, b = pixels[i].B / 255f;
            float max = MathF.Max(r, MathF.Max(g, b)), chroma = max - MathF.Min(r, MathF.Min(g, b));

            // The center counts 1, the corners about 0.5
            float dx = (i % width + 0.5f) / width * 2 - 1, dy = (i / width + 0.5f) / height * 2 - 1;
            var weight = 1 - 0.25f * (dx * dx + dy * dy);

            // Square first: averaging gamma-encoded values gives muddy colors
            float lr = r * r, lg = g * g, lb = b * b;
            seen++;
            whole += weight;
            if (max < Black)
            {
                black++;
                continue;
            }
            total += weight;
            avgR += weight * lr;
            avgG += weight * lg;
            avgB += weight * lb;
            if (chroma < 0.08f) continue; // grey, black or white has no useful hue

            var hue = max == r ? (g - b) / chroma : max == g ? 2 + (b - r) / chroma : 4 + (r - g) / chroma;
            var bin = (int)((hue + 6) % 6 / 6 * Bins) % Bins;
            var vote = weight * chroma * chroma; // vivid pixels vote much harder
            area[bin] += weight;
            vivid[bin] += vote;
            // The shade comes from the purest pixels, so a glow's white center doesn't wash it out
            var shade = vote * chroma * chroma;
            pure[bin] += shade;
            red[bin] += shade * lr;
            green[bin] += shade * lg;
            blue[bin] += shade * lb;
        }

        if (seen == 0) return Current; // all covered: keep the last color

        _dark = black > seen * (_dark ? LitBelow : DarkAbove);
        if (_dark)
        {
            _heldBin = -1;
            return EaseTo(0, 0, 0, elapsedSeconds);
        }

        // Score each hue together with its two neighbors, so a color on the edge of a bin isn't split
        int best = -1, held = -1;
        float bestScore = 0, heldScore = 0, bestColorfulness = 0, heldColorfulness = 0;
        for (var bin = 0; bin < Bins; bin++)
        {
            // Measured on the whole picture: leaving black out would make a progress bar count for more in dark scenes
            if (Around(area, bin) < MinArea * whole) continue;
            var share = Around(area, bin) / total;
            // Square root: being 4x bigger only makes a color 2x stronger
            var vividness = Around(vivid, bin) / Around(area, bin);
            var score = MathF.Sqrt(MathF.Min(share, EnoughArea)) * vividness;
            var colorfulness = MathF.Sqrt(share) * vividness; // how colorful the scene is does depend on the whole area
            if (score > bestScore) (best, bestScore, bestColorfulness) = (bin, score, colorfulness);
            var distance = Math.Abs(bin - _heldBin);
            if (_heldBin >= 0 && Math.Min(distance, Bins - distance) <= 1 && score > heldScore)
                (held, heldScore, heldColorfulness) = (bin, score, colorfulness);
        }
        if (held >= 0 && bestScore < heldScore * SwitchMargin) (best, bestColorfulness) = (held, heldColorfulness);
        _heldBin = best;

        // Fade toward the plain average when nothing is colorful
        float tr = avgR / total, tg = avgG / total, tb = avgB / total;
        var mix = Math.Clamp((bestColorfulness - GreyScore) / (FullScore - GreyScore), 0, 1);
        if (best >= 0 && mix > 0)
        {
            var votes = Around(pure, best);
            tr += (Around(red, best) / votes - tr) * mix;
            tg += (Around(green, best) / votes - tg) * mix;
            tb += (Around(blue, best) / votes - tb) * mix;
            var white = MathF.Min(tr, MathF.Min(tg, tb)) * Boost * mix;
            tr -= white;
            tg -= white;
            tb -= white;
        }

        return EaseTo(tr, tg, tb, elapsedSeconds);
    }

    private Color EaseTo(float r, float g, float b, float elapsedSeconds)
    {
        var ease = _started ? 1 - MathF.Exp(-elapsedSeconds / EaseSeconds) : 1;
        _started = true;
        _r += (r - _r) * ease;
        _g += (g - _g) * ease;
        _b += (b - _b) * ease;
        return Current;
    }

    private Color Current => new(ToByte(_r), ToByte(_g), ToByte(_b));

    private static float Around(ReadOnlySpan<float> bins, int i) =>
        bins[(i + Bins - 1) % Bins] + bins[i] + bins[(i + 1) % Bins];

    private static byte ToByte(float v) => (byte)(MathF.Sqrt(Math.Clamp(v, 0, 1)) * 255 + 0.5f);
}
