using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LiveTask.Core.Graph;
using LiveTask.Core.Storage;
using Newtonsoft.Json.Linq;

namespace LiveTask.Core.Sync
{
    public enum SyncState
    {
        Idle,
        Syncing,
        Offline,
        Error,
        SignInRequired
    }

    /// <summary>
    /// Pushes the outbox to Graph, then (optionally) pulls a full snapshot. Requests made while a sync is running
    /// are coalesced into one follow-up pass.
    /// </summary>
    public sealed class SyncService
    {
        private const int ParallelListFetches = 4;

        private readonly TodoStore _store;
        private readonly GraphTodoClient _client;
        private readonly Func<bool> _isOnline;
        private readonly object _sync = new object();
        private Task _running;
        private bool _requested;
        private bool _pullRequested;
        private int _scheduleVersion;

        public SyncService(TodoStore store, GraphTodoClient client, Func<bool> isOnline = null)
        {
            _store = store;
            _client = client;
            _isOnline = isOnline;
        }

        /// <summary>Raised (on any thread) when <see cref="State"/> changes.</summary>
        public event EventHandler StateChanged;

        public SyncState State { get; private set; }

        /// <summary>Message for the last failure, or for changes the server rejected during the last sync.</summary>
        public string LastError { get; private set; }

        /// <summary>Delay used by <see cref="ScheduleSync"/>.</summary>
        public TimeSpan ScheduleDelay { get; set; } = TimeSpan.FromSeconds(1.5);

        public bool IsSyncing
        {
            get { lock (_sync) { return _running != null; } }
        }

        /// <summary>Starts (or joins) a sync. With <paramref name="pull"/> false only pending changes are uploaded.</summary>
        public Task SyncAsync(bool pull = true)
        {
            lock (_sync)
            {
                _requested = true;
                _pullRequested |= pull;
                if (_running == null)
                {
                    _running = Task.Run(() => RunLoopAsync());
                }

                return _running;
            }
        }

        /// <summary>Uploads pending changes shortly, batching rapid edits.</summary>
        public void ScheduleSync()
        {
            var version = Interlocked.Increment(ref _scheduleVersion);
            Task.Delay(ScheduleDelay).ContinueWith(_ =>
            {
                if (version == Volatile.Read(ref _scheduleVersion))
                {
                    SyncAsync(false);
                }
            });
        }

        private async Task RunLoopAsync()
        {
            while (true)
            {
                bool pull;
                lock (_sync)
                {
                    if (!_requested)
                    {
                        _running = null;
                        return;
                    }

                    _requested = false;
                    pull = _pullRequested;
                    _pullRequested = false;
                }

                var succeeded = await SyncOnceAsync(pull).ConfigureAwait(false);
                if (!succeeded)
                {
                    lock (_sync)
                    {
                        _requested = false;
                        _pullRequested = false;
                        _running = null;
                    }

                    return;
                }
            }
        }

        private async Task<bool> SyncOnceAsync(bool pull)
        {
            SetState(SyncState.Syncing, LastError);
            try
            {
                var rejected = await PushAsync().ConfigureAwait(false);
                if (pull)
                {
                    await PullAsync().ConfigureAwait(false);
                }

                SetState(SyncState.Idle, rejected);
                return true;
            }
            catch (AuthenticationRequiredException ex)
            {
                SetState(SyncState.SignInRequired, ex.Message);
            }
            catch (GraphException ex) when (ex.StatusCode == 401)
            {
                SetState(SyncState.SignInRequired, ex.Message);
            }
            catch (GraphException ex)
            {
                SetState(SyncState.Error, ex.Message);
            }
            catch (Exception ex)
            {
                if (IsNetworkFailure(ex))
                {
                    SetState(SyncState.Offline, null);
                }
                else
                {
                    SetState(SyncState.Error, ex.Message);
                }
            }

            return false;
        }

        /// <summary>Pushes every pending operation. Returns a message if the server rejected any of them.</summary>
        private async Task<string> PushAsync()
        {
            string rejected = null;
            while (true)
            {
                var prepared = await _store.PeekOperationAsync().ConfigureAwait(false);
                if (prepared == null)
                {
                    return rejected;
                }

                JObject response;
                try
                {
                    response = await ExecuteAsync(prepared).ConfigureAwait(false);
                }
                catch (GraphException ex) when (ex.StatusCode == 404 && !prepared.Operation.IsCreate)
                {
                    // Already gone on the server; nothing left to do.
                    response = null;
                }
                catch (GraphException ex) when (ex.IsPermanent)
                {
                    rejected = "A change was rejected by Microsoft To Do: " + ex.Message;
                    response = null;
                }
                catch (Exception)
                {
                    _store.ReleaseOperation();
                    throw;
                }

                await _store.CompleteOperationAsync(prepared, response).ConfigureAwait(false);
            }
        }

        private async Task<JObject> ExecuteAsync(PreparedOperation prepared)
        {
            var op = prepared.Operation;
            switch (op.Kind)
            {
                case OperationKind.CreateList:
                    return await _client.CreateListAsync(op.Payload).ConfigureAwait(false);
                case OperationKind.UpdateList:
                    return await _client.UpdateListAsync(prepared.ListServerId, op.Payload).ConfigureAwait(false);
                case OperationKind.DeleteList:
                    await _client.DeleteListAsync(prepared.ListServerId).ConfigureAwait(false);
                    return null;
                case OperationKind.CreateTask:
                    return await _client.CreateTaskAsync(prepared.ListServerId, op.Payload).ConfigureAwait(false);
                case OperationKind.UpdateTask:
                    return await _client.UpdateTaskAsync(prepared.ListServerId, prepared.TaskServerId, op.Payload).ConfigureAwait(false);
                case OperationKind.DeleteTask:
                    await _client.DeleteTaskAsync(prepared.ListServerId, prepared.TaskServerId).ConfigureAwait(false);
                    return null;
                case OperationKind.CreateChecklistItem:
                    return await _client.CreateChecklistItemAsync(prepared.ListServerId, prepared.TaskServerId, op.Payload).ConfigureAwait(false);
                case OperationKind.UpdateChecklistItem:
                    return await _client.UpdateChecklistItemAsync(prepared.ListServerId, prepared.TaskServerId, prepared.ItemServerId, op.Payload).ConfigureAwait(false);
                case OperationKind.DeleteChecklistItem:
                    await _client.DeleteChecklistItemAsync(prepared.ListServerId, prepared.TaskServerId, prepared.ItemServerId).ConfigureAwait(false);
                    return null;
                default:
                    return null;
            }
        }

        private async Task PullAsync()
        {
            var lists = await _client.GetListsAsync().ConfigureAwait(false);
            var listIds = lists.Select(l => JsonUtil.GetString(l, "id")).Where(id => id != null).ToList();
            var tasksByList = new Dictionary<string, IList<JObject>>(StringComparer.Ordinal);

            for (var i = 0; i < listIds.Count; i += ParallelListFetches)
            {
                var batch = listIds.Skip(i).Take(ParallelListFetches).ToList();
                var results = await Task.WhenAll(batch.Select(FetchTasksOrNullAsync)).ConfigureAwait(false);
                for (var j = 0; j < batch.Count; j++)
                {
                    if (results[j] != null)
                    {
                        tasksByList[batch[j]] = results[j];
                    }
                }
            }

            await _store.ApplySnapshotAsync(lists, tasksByList).ConfigureAwait(false);
        }

        /// <summary>Returns null when a single list can't be read, so its cached tasks are kept.</summary>
        private async Task<IList<JObject>> FetchTasksOrNullAsync(string listId)
        {
            try
            {
                return await _client.GetTasksAsync(listId).ConfigureAwait(false);
            }
            catch (GraphException ex) when (ex.IsPermanent)
            {
                return null;
            }
        }

        private bool IsNetworkFailure(Exception ex)
        {
            if (ex is HttpRequestException || ex is OperationCanceledException)
            {
                return true;
            }

            return _isOnline != null && !_isOnline();
        }

        private void SetState(SyncState state, string error)
        {
            State = state;
            LastError = error;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
