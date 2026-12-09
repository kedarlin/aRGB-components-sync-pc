namespace ArgbSync.Core.OpenRgb;

/// <summary>A lighting zone as the Devices page shows it.</summary>
public sealed record ZoneInfo(string Key, string Name, int Leds, int Min, int Max, bool Selected)
{
    /// <summary>Addressable headers let the user set how many LEDs are connected; fixed zones don't.</summary>
    public bool Resizable => Min != Max;
}

/// <param name="Note">Extra context the Devices page shows under the name, or null.</param>
public sealed record DeviceInfo(string Name, string Type, IReadOnlyList<ZoneInfo> Zones, string? Note = null);

/// <param name="AllSelected">True when the user hasn't picked zones, so every lit zone is used.</param>
public sealed record DeviceList(IReadOnlyList<DeviceInfo> Devices, bool AllSelected);

/// <summary>
/// Where a zone's LEDs sit among every LED being painted, OpenRGB's and the graphics cards' alike,
/// so an effect like the rainbow wave can flow across the whole PC instead of restarting in each zone.
/// </summary>
/// <param name="FirstLed">Position of this zone's first LED in the whole run.</param>
/// <param name="TotalLeds">How many LEDs the whole run has.</param>
public readonly record struct ZoneSlot(int FirstLed, int Leds, int TotalLeds);
