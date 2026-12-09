using System.Runtime.CompilerServices;

namespace ArgbSync.Core.Tests;

internal static class TestSetup
{
    /// <summary>Keeps tests from writing to the real app's log and settings folder.</summary>
    [ModuleInitializer]
    internal static void UseTemporaryDataFolder() =>
        Environment.SetEnvironmentVariable("ARGB_SYNC_DATA_DIR", Path.Combine(Path.GetTempPath(), "argb-sync-tests"));
}
