namespace ArgbSync.Core.Lighting;

/// <summary>A user-selected capture area in physical desktop pixels.</summary>
public sealed record AmbienceRegion(int Left, int Top, int Right, int Bottom);
