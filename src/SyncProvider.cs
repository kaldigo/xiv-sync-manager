namespace XivSyncManager;

// Values are persisted. Retired provider 3 must never become an AetherSync account.
public enum SyncProvider { Lightless = 0, Snowcloak = 1, PlayerSync = 2, AetherSync = 4 }

internal static class SyncProviderContracts
{
    internal static bool IsLightlessFamily(this SyncProvider provider) => provider is SyncProvider.Lightless or SyncProvider.AetherSync;
}
