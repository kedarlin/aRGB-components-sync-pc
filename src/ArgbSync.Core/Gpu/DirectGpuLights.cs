using System.Diagnostics;
using ArgbSync.Core.OpenRgb;
using OpenRGB.NET;

namespace ArgbSync.Core.Gpu;

/// <summary>
/// Experimental and opt-in: lights on graphics cards that OpenRGB doesn't recognize yet, driven
/// directly. Today that's ASUS NVIDIA cards with an Aura chip, found with a read-only test.
/// </summary>
public sealed class DirectGpuLights(Func<IReadOnlyList<GpuBus>> findGpus)
{
    /// <summary>Resend unchanged colors this often, in case other software overwrote them.</summary>
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(1);

    private readonly Lock _gate = new();
    private List<Card> _cards = [];

    /// <summary>For this PC's NVIDIA cards.</summary>
    public static DirectGpuLights ForThisPc() => new(NvidiaGpus.Find);

    /// <summary>The device list entry for each card found.</summary>
    public IReadOnlyList<DeviceInfo> Devices
    {
        get
        {
            lock (_gate)
            {
                return _cards.Select(c => new DeviceInfo(c.Name, "Graphics card",
                    [new ZoneInfo(c.Key, "Lights", c.Chip.LedCount, c.Chip.LedCount, c.Chip.LedCount, c.Selected)],
                    Note: "Experimental: controlled directly by aRGB Sync, because OpenRGB doesn't list this card yet")).ToList();
            }
        }
    }

    /// <summary>
    /// Looks for lighting chips again. Finds nothing when OpenRGB already shows a graphics card,
    /// so two programs never drive the same chip.
    /// </summary>
    /// <param name="picked">The zones the user picked, or null for every zone.</param>
    public void Scan(bool openRgbHasGpu, IReadOnlySet<string>? picked)
    {
        lock (_gate)
        {
            if (openRgbHasGpu)
            {
                if (_cards.Count > 0) Log.Info("Graphics card lighting: OpenRGB now shows a graphics card, so aRGB Sync leaves it alone");
                _cards = [];
                return;
            }

            var found = new List<Card>();
            foreach (var gpu in findGpus())
            {
                // Only the family we know how to identify safely
                if (gpu.Ids.Vendor != PciIds.Nvidia || gpu.Ids.SubVendor != PciIds.Asus) continue;

                var key = $"{DisplayName(gpu.Name)}|{gpu.Ids}|Lights";
                var existing = _cards.FirstOrDefault(c => c.Key == key);
                var chip = existing?.Chip ?? AuraGpuChip.Identify(gpu.Bus);
                if (chip is null)
                {
                    // The card's name only: model ids and chip versions identify hardware, and people share logs
                    Log.Info($"Graphics card lighting: no supported lighting chip found on {gpu.Name}");
                    continue;
                }
                if (existing is null) Log.Info($"Graphics card lighting: found the lighting chip, {chip.LedCount} LEDs, on {gpu.Name}");
                found.Add(new Card(DisplayName(gpu.Name), key, chip, picked is null || picked.Contains(key)));
            }
            _cards = found;
        }
    }

    /// <summary>Stops driving the cards and hands them back to their own effect.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            foreach (var card in _cards)
            {
                try
                {
                    card.Chip.Release();
                }
                catch (IOException e)
                {
                    Log.Error($"Graphics card lighting: releasing {card.Name} failed", e);
                }
            }
            _cards = [];
        }
    }

    /// <summary>LEDs on the picked cards: how many <see cref="Paint"/> will paint.</summary>
    public int SelectedLeds
    {
        get
        {
            lock (_gate) return _cards.Where(c => c.Selected).Sum(c => c.Buffer.Length);
        }
    }

    /// <summary>Paints every picked card. Returns how many LEDs were painted. A card that stops answering is dropped.</summary>
    /// <param name="firstLed">Where these LEDs start among all the LEDs being painted.</param>
    /// <param name="totalLeds">All the LEDs being painted, or 0 for just these.</param>
    public int Paint(ZoneFiller fill, bool force, int firstLed = 0, int totalLeds = 0)
    {
        lock (_gate)
        {
            var painted = 0;
            var total = Math.Max(totalLeds, firstLed + _cards.Where(c => c.Selected).Sum(c => c.Buffer.Length));
            var now = Stopwatch.GetTimestamp();
            for (var i = 0; i < _cards.Count; i++)
            {
                var card = _cards[i];
                if (!card.Selected) continue;
                fill(new ZoneSlot(firstLed + painted, card.Buffer.Length, total), card.Buffer);
                painted += card.Buffer.Length;

                var stale = Stopwatch.GetElapsedTime(card.LastWrite, now) > KeepAlive;
                if (!force && !stale && card.Buffer.AsSpan().SequenceEqual(card.Last)) continue;
                try
                {
                    card.Chip.SetColors(card.Buffer);
                    card.Buffer.CopyTo(card.Last, 0);
                    card.LastWrite = now;
                }
                catch (IOException e)
                {
                    Log.Error($"Graphics card lighting: {card.Name} stopped answering", e);
                    _cards.RemoveAt(i--);
                }
            }
            return painted;
        }
    }

    /// <summary>"NVIDIA GeForce RTX 5070" on an ASUS card reads "ASUS GeForce RTX 5070".</summary>
    internal static string DisplayName(string gpuName) =>
        "ASUS " + (gpuName.StartsWith("NVIDIA ", StringComparison.OrdinalIgnoreCase) ? gpuName["NVIDIA ".Length..] : gpuName);

    private sealed class Card(string name, string key, AuraGpuChip chip, bool selected)
    {
        public string Name { get; } = name;
        public string Key { get; } = key;
        public AuraGpuChip Chip { get; } = chip;
        public bool Selected { get; } = selected;
        public Color[] Buffer { get; } = new Color[chip.LedCount];
        public Color[] Last { get; } = new Color[chip.LedCount];
        public long LastWrite { get; set; }
    }
}
