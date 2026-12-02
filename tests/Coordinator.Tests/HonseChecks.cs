using System.Reflection;
using XivSyncManager;
using CoordinatorTests;

namespace CoordinatorTests
{
    internal static class HonseChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            Environment.Reset();
            var pairs = new[] { new HonseFarm.Client.PlayerData.Pairs.Pair("same", "ALPHA"), new HonseFarm.Client.PlayerData.Pairs.Pair("same", "BETA") };
            var api = new HonseFarm.Client.WebAPI.ApiController(pairs);
            var manager = new HonseFarm.Client.PlayerData.Pairs.PairManager(pairs);
            Plugin.PluginInterface.InstalledPlugins.Add(new ExposedPlugin("HonseFarm.Client", new NativePlugin(new Services(api, manager))));
            var adapter = new ReflectionSyncAdapter(SyncProvider.HonseFarm);
            var snapshots = adapter.Refresh(Plugin.PluginInterface.InstalledPlugins);
            assert(adapter.Connected && snapshots.Count == 2, "Honse Farm resolves its own service namespace and private pair collection");
            assert(snapshots.Select(p => p.Key).Distinct().Count() == 2 && snapshots[0].Uid == "same@ALPHA", "Federated UIDs cannot collide across homeservers");
            assert(snapshots[0].Label == "same@ALPHA" && !snapshots[0].Audio.Supported, "Honse labels stay qualified and unsupported audio is explicit");
            var config = new Configuration();
            assert(config.Priority.Last() == SyncProvider.HonseFarm && (int)SyncProvider.PlayerSync == 2, "Honse appends without changing saved enum values");
            var snapshot = snapshots[0];
            Configuration? saved = null;
            Plugin.PluginInterface.Write = c => saved = c;
            var coordinator = new SyncCoordinator(config);
            var start = typeof(SyncCoordinator).GetMethod("StartPause", BindingFlags.NonPublic | BindingFlags.Instance)!;
            api.BeforeRequest = () => assert(saved?.OwnedPauses.ContainsKey(snapshot.Key) == true, "Honse pause ownership persists before native dispatch");
            start.Invoke(coordinator, [snapshot]);
            assert(pairs[0].UserPair.OwnPermissions.IsPaused() && !pairs[1].UserPair.OwnPermissions.IsPaused(), "Honse native pause targets the exact federated account");
            api.BeforeRequest = null;
            var paused = adapter.ReadCurrent(snapshot);
            adapter.SetMedia(paused, MediaKind.Sounds, true).GetAwaiter().GetResult();
            var media = adapter.ReadCurrent(paused);
            assert(media.OwnPaused && media.Media.Disabled.HasFlag(MediaKind.Sounds), "Honse media changes retain full-pair pause");
            adapter.SetPaused(media, false).GetAwaiter().GetResult();
            assert(!pairs[0].UserPair.OwnPermissions.IsPaused() && pairs[0].UserPair.OwnPermissions.IsDisableSounds(), "Honse resume preserves media restrictions");
            assert(adapter.Reapply(adapter.ReadCurrent(snapshot)) && pairs[0].Forced, "Honse appearance recovery invokes ApplyLastReceivedData(true)");
            adapter.Refresh(Plugin.PluginInterface.InstalledPlugins);
            adapter.SetConnected(false).GetAwaiter().GetResult();
            assert(api._serverManager.HomeServer.FullPause && api._serverManager.Saves == 1 && !api.IsConnected, "Honse disconnect uses HomeServer and persists native FullPause");
            adapter.Refresh(Plugin.PluginInterface.InstalledPlugins);
            adapter.SetConnected(true).GetAwaiter().GetResult();
            assert(!api._serverManager.HomeServer.FullPause && api.IsConnected, "Honse reconnect works with its configured homeserver");
            manager.Groups.Add("one", new(new("same-shell", ServerId: "ALPHA")));
            manager.Groups.Add("two", new(new("same-shell", ServerId: "BETA")));
            api.Groups = manager.Groups.Values.ToList();
            var shells = SyncshellIntegration.Read(SyncProvider.HonseFarm, Plugin.PluginInterface.InstalledPlugins, null);
            assert(shells.CanList && shells.Rows.Select(row => row.Key.Gid).Distinct().Count() == 2, "Honse shell identities include their server and cannot collide");
            var shell = shells.Rows.Single(row => row.Key.Gid == "same-shell@BETA");
            assert(shell[SyncshellControl.Sound].Availability == SyncshellAvailability.Available, "Honse native shell media contract is supported");
            SyncshellIntegration.Start(shell, SyncshellControl.Sound, Plugin.PluginInterface.InstalledPlugins).Request.GetAwaiter().GetResult();
            assert(api.ShellRequest?.Group.ServerId == "BETA" && api.ShellRequest.User.ServerId == "LOCAL", "Honse shell writes preserve remote group and local user federation identities");
            assert(Syncshells.ProviderOrder.Contains(SyncProvider.HonseFarm), "Honse shells are included in UI refreshes");
            var firstKey = adapter.Refresh(Plugin.PluginInterface.InstalledPlugins)[0].Key;
            api._serverManager.HomeServer.ServerUri = "https://other.invalid";
            try { adapter.SetPaused(snapshot, true).GetAwaiter().GetResult(); assert(false, "Old scope must reject writes"); }
            catch (InvalidOperationException) { assert(true, "Honse stale homeserver scopes cannot send writes"); }
            assert(adapter.Refresh(Plugin.PluginInterface.InstalledPlugins)[0].Key != firstKey, "Honse home changes isolate restoration scopes");
            pairs[0].UserData.ServerId = "";
            assert(adapter.Refresh(Plugin.PluginInterface.InstalledPlugins).Count == 0 && !adapter.Connected, "Missing federated identity disables management rather than guessing");
            Environment.Reset();
        }
    }
}
namespace HonseFarm.Client.PlayerData.Pairs
{
    public sealed class User
    {
        public User(string UID, string? Alias = null, string? ServerId = null) { this.UID = UID; this.ServerId = ServerId ?? ""; }
        public string UID { get; }
        public string ServerId { get; set; }
        public string FullyQualifiedUID => UID + "@" + ServerId;
        public string FullyQualifiedAliasOrUid => FullyQualifiedUID;
    }
    public sealed class Pair(string uid, string serverId)
    {
        public User UserData { get; } = new(uid, ServerId: serverId);
        public UserPair UserPair { get; } = new();
        public string Ident => "verified";
        public bool IsOnline => true;
        public bool IsVisible => true;
        public nint Address => 1;
        public long LastAppliedApproximateVRAMBytes => 1024;
        public bool Forced { get; private set; }
        public void ApplyLastReceivedData(bool forced = false) => Forced = forced;
    }
    public sealed class PairManager(Pair[] pairs)
    {
        public Dictionary<string, GroupInfo> Groups { get; } = [];
        private readonly Dictionary<string, Pair> _allClientPairs = pairs.ToDictionary(p => p.UserData.FullyQualifiedUID);
    }
}
namespace HonseFarm.Client.PlayerData.Pairs
{
    public sealed record Group(string GID, string? Alias = null, string? ServerId = null);
    public sealed record GroupInfo(Group Group)
    {
        public Permissions GroupUserPermissions { get; set; }
        public string GroupAliasOrGID => Group.GID;
    }
    public sealed record GroupRequest(Group Group, User User, Permissions GroupPairPermissions);
}
namespace HonseFarm.Client.WebAPI
{
    public sealed class ServerManager
    {
        public Server HomeServer { get; } = new();
        public string ServerId => "LOCAL";
        public int Saves { get; private set; }
        public void Save() => Saves++;
    }
    public sealed record Request(HonseFarm.Client.PlayerData.Pairs.User User, Permissions Permissions);
    public sealed class ApiController(HonseFarm.Client.PlayerData.Pairs.Pair[] pairs)
    {
        public ServerManager _serverManager = new();
        public NativeApi.Hub _honseHub = new();
        public List<HonseFarm.Client.PlayerData.Pairs.GroupInfo> Groups { get; set; } = [];
        public HonseFarm.Client.PlayerData.Pairs.GroupRequest? ShellRequest { get; private set; }
        public Task<List<HonseFarm.Client.PlayerData.Pairs.GroupInfo>> GroupsGetAll() => Task.FromResult(Groups);
        public Task GroupChangeIndividualPermissionState(HonseFarm.Client.PlayerData.Pairs.GroupRequest request) { ShellRequest = request; return Task.CompletedTask; }
        public string UID => IsConnected ? "local" : "";
        public bool IsConnected { get; set; } = true;
        public Action? BeforeRequest { get; set; }
        public Task UserSetPairPermissions(Request request)
        {
            BeforeRequest?.Invoke();
            pairs.Single(p => ReferenceEquals(p.UserData, request.User)).UserPair.OwnPermissions = request.Permissions;
            return Task.CompletedTask;
        }
        public Task CreateConnectionsAsync() { IsConnected = !_serverManager.HomeServer.FullPause; return Task.CompletedTask; }
    }
}
