using XivSyncManager;

namespace CoordinatorTests
{
    internal static class AetherChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            Environment.Reset();
            var pair = new AetherSync.PlayerData.Pairs.Pair("same");
            var pairs = new List<NativePair> { pair };
            var api = new AetherSync.WebAPI.ApiController(pairs);
            var manager = new AetherSync.PlayerData.Pairs.PairManager(pairs);
            var mediator = new AetherSync.Services.Mediator.LightlessMediator();
            var profiles = new AetherSync.Services.LightlessProfileManager(pair.UserData);
            var ui = new AetherSync.Services.UiService();
            var runtime = new AetherSync.LightlessPlugin(new(new Services(ui)));
            var installed = Plugin.PluginInterface.InstalledPlugins;
            installed.Add(new ExposedPlugin("AetherSync", new NativePlugin(new Services(api, manager, mediator, runtime, profiles))));
            var adapter = new ReflectionSyncAdapter(SyncProvider.AetherSync);
            var snapshot = adapter.Refresh(installed).Single();
            check(adapter.Connected && snapshot.Uid == "same" && snapshot.Key.StartsWith("AetherSync|"), "AetherSync reads its native collection view with a distinct account scope");
            check(snapshot.Profile.Availability == ProfileAvailability.Cached && snapshot.Profile.CanOpen && profiles.VisibilityReads == 1, "AetherSync profile reads apply its native visibility filter without fetching");
            adapter.OpenProfile(snapshot);
            check(mediator.Last is AetherSync.Services.Mediator.ProfileOpenRequestedMessage { Pair: var opened } && ReferenceEquals(opened, pair), "AetherSync player profiles use its own native mediator");
            check(snapshot.Audio.Supported && snapshot.Audio.Playing && adapter.Status.Vram.Bytes == 512, "AetherSync exposes native sound activity and optimized VRAM estimates");
            var official = new LightlessSync.PlayerData.Pairs.PairManager();
            official.PairsByUid.Add("same", new NativePair("same"));
            installed.Add(new ExposedPlugin("LightlessSync", new NativePlugin(new Services(official, new LightlessSync.WebAPI.ApiController()))));
            var lightless = new ReflectionSyncAdapter(SyncProvider.Lightless);
            var other = lightless.Refresh(installed).Single();
            check(other.Uid == snapshot.Uid && other.Key != snapshot.Key, "Identical Lightless and AetherSync UIDs and servers cannot collide");
            adapter.SetPaused(snapshot, true).GetAwaiter().GetResult();
            check(pair.UserPair.OwnPermissions.IsPaused() && !other.OwnPaused, "AetherSync pair pauses never target official Lightless");
            var paused = adapter.ReadCurrent(snapshot);
            adapter.SetMedia(paused, MediaKind.Sounds, true).GetAwaiter().GetResult();
            check(pair.UserPair.OwnPermissions.IsPaused() && pair.UserPair.OwnPermissions.IsDisableSounds(), "AetherSync media edits preserve native pause state");
            adapter.SetPaused(adapter.ReadCurrent(snapshot), false).GetAwaiter().GetResult();
            check(!pair.UserPair.OwnPermissions.IsPaused() && pair.UserPair.OwnPermissions.IsDisableSounds(), "AetherSync resume preserves media restrictions");
            check(adapter.Reapply(adapter.ReadCurrent(snapshot)) && pair.ReapplyRequests == 1, "AetherSync uses native cached appearance recovery");
            adapter.SetConnected(false).GetAwaiter().GetResult();
            check(api._serverManager.CurrentServer.FullPause && !api.IsConnected, "AetherSync disconnect saves its own native connection setting");
            adapter.Refresh(installed);
            adapter.SetConnected(true).GetAwaiter().GetResult();
            check(api.IsConnected && !api._serverManager.CurrentServer.FullPause, "AetherSync reconnect uses its configured private server");
            manager.GroupsByGid.Add("gid", new(new("gid")));
            var shell = SyncshellIntegration.Read(SyncProvider.AetherSync, installed, null).Rows.Single();
            check(shell[SyncshellControl.Sound].Availability == SyncshellAvailability.Available, "AetherSync shell permissions use the Lightless-family contract");
            SyncshellIntegration.Start(shell, SyncshellControl.Sound, installed).Request.GetAwaiter().GetResult();
            check(api.ShellRequests.Count == 1 && api.ShellRequests[0].Group.GID == "gid", "AetherSync shell edits target only its own native API");
            check(shell[SyncshellControl.Profile].Availability == SyncshellAvailability.Available, "AetherSync native shell profile viewer resolves its own mediator and runtime");
            var profile = SyncshellIntegration.Start(shell, SyncshellControl.Profile, installed);
            check(mediator.Last is AetherSync.Services.Mediator.GroupProfileOpenStandaloneMessage, "AetherSync shell profile messages stay in the AetherSync namespace");
            var handoff = new SyncCoordinator(new());
            var selected = adapter.Refresh(installed).Single();
            selected.CharacterIdentity = "Example@1";
            other = lightless.Refresh(installed).Single();
            other.CharacterIdentity = selected.CharacterIdentity;
            typeof(SyncCoordinator).GetProperty(nameof(SyncCoordinator.Pairs))!.SetValue(handoff, new[] { selected, other });
            var officialPair = official.PairsByUid["same"];
            check(!handoff.AllowAetherSyncForActor(1), "Handoff cannot override active official Lightless");
            officialPair.UserPair.OwnPermissions = Permissions.Paused;
            check(!handoff.AllowAetherSyncForActor(1), "Handoff waits until official rendering has stopped");
            officialPair.IsVisible = false;
            check(handoff.AllowAetherSyncForActor(1), "AetherSync may take over after official pause and cleanup visibility confirmation");
            officialPair.UserPair.OwnPermissions = Permissions.None;
            check(!handoff.AllowAetherSyncForActor(1), "An official resume revokes handoff immediately without a manager refresh");
            officialPair.UserPair.OwnPermissions = Permissions.Paused;
            official.PairsByUid["same"] = new NativePair("same");
            check(!handoff.AllowAetherSyncForActor(1), "A replaced native pair cannot retain a stale handoff");
            official.PairsByUid["same"] = officialPair;
            var policyConfig = new Configuration { AutomaticManagement = true,
                Priority = [SyncProvider.Lightless, SyncProvider.AetherSync, SyncProvider.PlayerSync, SyncProvider.Snowcloak] };
            policyConfig.OwnedPauses[selected.Key] = new() { CharacterIdentity = "Example@1" };
            policyConfig.OwnedPauses[other.Key] = new() { CharacterIdentity = "Example@1" };
            var policy = new DuplicatePolicy();
            HashSet<string> Decide()
            {
                var privateRoute = adapter.Refresh(installed).Single();
                var officialRoute = lightless.Refresh(installed).Single();
                privateRoute.CharacterIdentity = officialRoute.CharacterIdentity = "Example@1";
                return policy.GetAutomaticPauses([privateRoute, officialRoute], policyConfig,
                    [new() { Provider = SyncProvider.Lightless, Connected = true, Description = "Connected" }, new() { Provider = SyncProvider.AetherSync, Connected = true, Description = "Connected" }],
                    new HashSet<string> { "Example@1" });
            }
            officialPair.UserPair.OwnPermissions = Permissions.None;
            officialPair.IsVisible = true;
            check(Decide().Contains(other.Key), "Returning to official Lightless first holds its route for AetherSync cleanup");
            officialPair.UserPair.OwnPermissions = Permissions.Paused;
            officialPair.IsVisible = false;
            var quiescing = Decide();
            check(quiescing.Contains(other.Key) && quiescing.Contains(selected.Key), "Official remains paused while AetherSync is being paused");
            pair.UserPair.OwnPermissions = Permissions.Paused;
            pair.IsVisible = false;
            var switched = Decide();
            check(!switched.Contains(other.Key) && switched.Contains(selected.Key), "Official resumes only after AetherSync has stopped rendering");
            policyConfig.Priority = [SyncProvider.AetherSync, SyncProvider.Lightless, SyncProvider.PlayerSync, SyncProvider.Snowcloak];
            officialPair.UserPair.OwnPermissions = Permissions.None;
            officialPair.IsVisible = true;
            var towardsPrivate = Decide();
            check(towardsPrivate.Contains(other.Key) && towardsPrivate.Contains(selected.Key), "Private selection waits for official pause confirmation before restoring AetherSync");
            var config = new Configuration
            {
                Priority = [(SyncProvider)3, SyncProvider.PlayerSync, SyncProvider.Lightless, SyncProvider.Snowcloak],
                PreferredProviders = new() { ["old"] = (SyncProvider)3, ["keep"] = SyncProvider.Lightless },
                OwnedPauses = new() { ["HonseFarm|old"] = new() { OriginalPermissions = "123" } },
                DuplicateCharacters = new() { ["old"] = new() { Routes = new() { ["HonseFarm|old"] = (SyncProvider)3 } } },
            };
            config.UpgradeProviders();
            check((int)SyncProvider.AetherSync == 4 && !Enum.IsDefined((SyncProvider)3) && (int)SyncProvider.PlayerSync == 2, "Persisted provider IDs are never recycled");
            check(config.Priority[0] == SyncProvider.AetherSync && !config.PreferredProviders.ContainsKey("old") && config.PreferredProviders["keep"] == SyncProvider.Lightless, "Migration preserves global ordering without retargeting old character preferences");
            check(config.OwnedPauses["HonseFarm|old"].OriginalPermissions == "123" && !config.DuplicateCharacters.ContainsKey("old"), "Retired pause ledgers are preserved while retired active routes are removed");
            config.UpgradeProviders();
            check(config.Priority.Count == 4 && config.Priority.Distinct().Count() == 4, "Provider migration is idempotent");
            Environment.Reset();
        }
    }
}

namespace AetherSync.PlayerData.Pairs
{
    public sealed class Pair(string uid) : CoordinatorTests.NativePair(uid)
    {
        public new long LastAppliedApproximateVRAMBytes => 1024;
        public long LastAppliedApproximateEffectiveVRAMBytes => 512;
        public object GetDisplayRuntimeState(bool performance, bool sounds) => new SoundState(new(DateTime.UtcNow, true));
        public sealed record SoundState(SoundActivity RecentSoundActivity);
        public sealed record SoundActivity(DateTime LastObservedAtUtc, bool IsCurrentlyPlaying);
    }
    public sealed class PairManager(List<CoordinatorTests.NativePair> pairs)
    {
        public Dictionary<string, CoordinatorTests.NativePair> PairsByUid { get; } = pairs.ToDictionary(pair => pair.UserData.UID);
        public Dictionary<string, CoordinatorTests.ShellGroupInfo> GroupsByGid { get; } = [];
        public Dictionary<CoordinatorTests.ShellGroupInfo, List<CoordinatorTests.NativePair>> GroupPairs { get; } = [];
        public PairManager GetCollectionView() => this;
        public bool TryGetGroupByGid(string gid, out CoordinatorTests.ShellGroupInfo? group) => GroupsByGid.TryGetValue(gid, out group);
    }
}
namespace AetherSync.WebAPI { public sealed class ApiController(List<CoordinatorTests.NativePair> pairs) : CoordinatorTests.NativeApi(pairs); }
namespace AetherSync.Interop { internal static class AetherSyncCoexistence { internal const int ManagerHandoffApiVersion = 1; } }
namespace AetherSync
{
    public sealed class LightlessPlugin(CoordinatorTests.ProfileScope scope)
    {
        private readonly RuntimeLifecycle _runtimeLifecycle = new(scope);
    }
    internal sealed class RuntimeLifecycle(CoordinatorTests.ProfileScope scope)
    {
        public bool TryUseCurrent(Action<CoordinatorTests.ProfileScope> use) { use(scope); return true; }
    }
}
namespace AetherSync.Services
{
    public sealed class UiService { public readonly CoordinatorTests.ProfileWindows _windowSystem = new(); }
    public sealed class LightlessProfileManager(CoordinatorTests.User user)
    {
        private readonly Dictionary<CoordinatorTests.User, Profile> _userProfiles = new() { [user] = new() };
        public int VisibilityReads { get; private set; }
        private Profile ApplyUserVisibility(CoordinatorTests.User account, Profile profile) { VisibilityReads++; return profile; }
        public sealed class Profile { public string State => "Ready"; public bool IsModerationDisabled => false; }
    }
}
namespace AetherSync.Services.Mediator
{
    public sealed record GroupProfileOpenStandaloneMessage(CoordinatorTests.ShellGroup Group);
    public sealed record ProfileOpenRequestedMessage(AetherSync.PlayerData.Pairs.Pair Pair);
    public sealed class LightlessMediator
    {
        public object? Last { get; private set; }
        public void Publish<T>(T message) => Last = message;
    }
}
