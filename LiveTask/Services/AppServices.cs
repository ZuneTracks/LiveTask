using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LiveTask.Core;
using LiveTask.Core.Graph;
using LiveTask.Core.Storage;
using LiveTask.Core.Sync;
using Windows.Networking.Connectivity;

namespace LiveTask.Services
{
    /// <summary>Process-wide services, shared by the UI and background activations.</summary>
    internal static class AppServices
    {
        private static readonly object InitLock = new object();
        private static Task _initialization;
        private static int _tileVersion;

        public static AuthService Auth { get; private set; }

        public static TodoStore Store { get; private set; }

        public static GraphTodoClient Graph { get; private set; }

        public static SyncService Sync { get; private set; }

        public static Task EnsureInitializedAsync()
        {
            lock (InitLock)
            {
                if (_initialization == null || _initialization.IsFaulted)
                {
                    _initialization = InitializeAsync();
                }

                return _initialization;
            }
        }

        private static async Task InitializeAsync()
        {
            var http = new HttpClient();
            var auth = new AuthService(http);
            await auth.LoadAsync();

            var store = new TodoStore(new LocalFileStore());
            await store.LoadAsync();

            Graph = new GraphTodoClient(http, auth);
            Sync = new SyncService(store, Graph, IsOnline);
            Auth = auth;
            Store = store;

            Store.LocalChangeQueued += (s, e) =>
            {
                if (Auth.IsSignedIn)
                {
                    Sync.ScheduleSync();
                }
            };
            Store.Changed += (s, e) => ScheduleTileUpdate();
            NetworkInformation.NetworkStatusChanged += s =>
            {
                if (Auth.IsSignedIn && IsOnline() && (Store.PendingChangeCount > 0 || Sync.State == SyncState.Offline))
                {
                    var ignored = Sync.SyncAsync();
                }
            };
        }

        public static bool IsOnline()
        {
            try
            {
                var profile = NetworkInformation.GetInternetConnectionProfile();
                if (profile == null)
                {
                    return false;
                }

                var level = profile.GetNetworkConnectivityLevel();
                return level == NetworkConnectivityLevel.InternetAccess || level == NetworkConnectivityLevel.ConstrainedInternetAccess;
            }
            catch (Exception)
            {
                return true;
            }
        }

        /// <summary>
        /// Records the signed-in account after an interactive sign-in. Cached data belonging to a different account
        /// (including unsynced changes) is discarded so it is never uploaded to the wrong mailbox.
        /// </summary>
        public static async Task CompleteSignInAsync()
        {
            var me = await Graph.GetMeAsync();
            var id = JsonUtil.GetString(me, "id");
            var name = JsonUtil.GetString(me, "userPrincipalName") ?? JsonUtil.GetString(me, "mail") ?? JsonUtil.GetString(me, "displayName");
            if (Auth.UserId != null && Auth.UserId != id)
            {
                await WaitForSyncAsync();
                await Store.ClearAsync();
            }

            await Auth.SetAccountAsync(id, name);
        }

        public static async Task SignOutAsync()
        {
            await Auth.SignOutAsync();
            await WaitForSyncAsync();
            await Store.ClearAsync();
            BackgroundSyncService.Unregister();
            TileService.Clear();
            ReminderService.Clear();
        }

        public static void UpdateTileAndReminders()
        {
            var tasks = Store.GetTasks();
            TileService.Update(tasks);
            ReminderService.Update(tasks);
        }

        private static async Task WaitForSyncAsync()
        {
            while (Sync.IsSyncing)
            {
                await Task.Delay(100);
            }
        }

        private static async void ScheduleTileUpdate()
        {
            var version = Interlocked.Increment(ref _tileVersion);
            await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
            if (version == Volatile.Read(ref _tileVersion))
            {
                UpdateTileAndReminders();
            }
        }
    }
}
