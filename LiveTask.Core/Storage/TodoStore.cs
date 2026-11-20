using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiveTask.Core.Graph;
using LiveTask.Core.Models;
using LiveTask.Core.Sync;
using Newtonsoft.Json.Linq;

namespace LiveTask.Core.Storage
{
    /// <summary>
    /// The offline-first data store. Local edits are applied to the cache immediately and recorded in an outbox;
    /// <see cref="SyncService"/> pushes the outbox to Graph and then replaces the cache with a fresh server snapshot,
    /// replaying any operations that are still pending on top of it.
    /// </summary>
    public sealed class TodoStore
    {
        public const string StateFileName = "state.json";

        private readonly IFileStore _files;
        private readonly Func<DateTime> _clock;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly object _sync = new object();
        private StoreState _state = new StoreState();
        private long? _inFlight;

        public TodoStore(IFileStore files, Func<DateTime> clock = null)
        {
            _files = files;
            _clock = clock ?? (() => DateTime.Now);
        }

        /// <summary>Raised (on any thread) after local edits or a sync changed the data.</summary>
        public event EventHandler Changed;

        /// <summary>Raised (on any thread) after a local edit was queued for upload.</summary>
        public event EventHandler LocalChangeQueued;

        public DateTime? LastSyncUtc
        {
            get { lock (_sync) { return _state.LastSyncUtc; } }
        }

        public int PendingChangeCount
        {
            get { lock (_sync) { return _state.Outbox.Count; } }
        }

        public bool HasData
        {
            get { lock (_sync) { return _state.Lists.Count > 0; } }
        }

        public async Task LoadAsync()
        {
            StoreState state = null;
            try
            {
                var json = await _files.ReadTextAsync(StateFileName).ConfigureAwait(false);
                if (json != null)
                {
                    state = JsonUtil.Deserialize<StoreState>(json);
                }
            }
            catch (Exception)
            {
                // A corrupt cache is rebuilt from the server on the next sync.
            }

            lock (_sync)
            {
                _state = state ?? new StoreState();
                _inFlight = null;
            }

            RaiseChanged();
        }

        public async Task ClearAsync()
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                lock (_sync)
                {
                    _state = new StoreState();
                    _inFlight = null;
                }

                await _files.DeleteAsync(StateFileName).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }

            RaiseChanged();
        }

        #region Queries

        public IReadOnlyList<TodoList> GetLists()
        {
            lock (_sync)
            {
                return _state.Lists.Select(l => l.Clone()).ToList();
            }
        }

        public TodoList GetList(string listId)
        {
            lock (_sync)
            {
                return FindList(_state, listId)?.Clone();
            }
        }

        /// <summary>The user's default "Tasks" list, or the first list.</summary>
        public TodoList GetDefaultList()
        {
            lock (_sync)
            {
                var list = _state.Lists.FirstOrDefault(l => l.IsDefaultList) ?? _state.Lists.FirstOrDefault(l => l.IsOwner) ?? _state.Lists.FirstOrDefault();
                return list?.Clone();
            }
        }

        public IReadOnlyList<TodoTask> GetTasks()
        {
            lock (_sync)
            {
                return _state.Tasks.Select(t => t.Clone()).ToList();
            }
        }

        public TodoTask GetTask(string taskId)
        {
            lock (_sync)
            {
                return FindTask(_state, taskId)?.Clone();
            }
        }

        #endregion

        #region Mutations

        public async Task<TodoList> CreateListAsync(string displayName)
        {
            var op = new PendingOperation { Kind = OperationKind.CreateList, ListId = NewId(), Payload = TaskPatch.NewList(displayName) };
            await MutateAsync(op).ConfigureAwait(false);
            return GetList(op.ListId);
        }

        public Task RenameListAsync(string listId, string displayName)
        {
            return MutateAsync(new PendingOperation { Kind = OperationKind.UpdateList, ListId = listId, Payload = TaskPatch.NewList(displayName) });
        }

        public Task DeleteListAsync(string listId)
        {
            return MutateAsync(new PendingOperation { Kind = OperationKind.DeleteList, ListId = listId });
        }

        public async Task<TodoTask> CreateTaskAsync(string listId, string title, bool important = false, DateTime? dueDate = null)
        {
            var op = new PendingOperation
            {
                Kind = OperationKind.CreateTask,
                ListId = listId,
                TaskId = NewId(),
                Payload = TaskPatch.NewTask(title, important, dueDate)
            };
            await MutateAsync(op).ConfigureAwait(false);
            return GetTask(op.TaskId);
        }

        public Task UpdateTaskAsync(string taskId, JObject patch)
        {
            var listId = GetListIdForTask(taskId);
            if (listId == null)
            {
                return Task.FromResult(false);
            }

            return MutateAsync(new PendingOperation { Kind = OperationKind.UpdateTask, ListId = listId, TaskId = taskId, Payload = patch });
        }

        public Task SetTaskTitleAsync(string taskId, string title) => UpdateTaskAsync(taskId, TaskPatch.Title(title));

        public Task SetTaskCompletedAsync(string taskId, bool completed) => UpdateTaskAsync(taskId, TaskPatch.Completed(completed));

        public Task SetTaskImportantAsync(string taskId, bool important) => UpdateTaskAsync(taskId, TaskPatch.Important(important));

        public Task SetTaskDueDateAsync(string taskId, DateTime? dueDate) => UpdateTaskAsync(taskId, TaskPatch.DueDate(dueDate));

        public Task SetTaskReminderAsync(string taskId, DateTime? reminder) => UpdateTaskAsync(taskId, TaskPatch.Reminder(reminder));

        public Task SetTaskNotesAsync(string taskId, string notes) => UpdateTaskAsync(taskId, TaskPatch.Notes(notes));

        public Task DeleteTaskAsync(string taskId)
        {
            var listId = GetListIdForTask(taskId);
            if (listId == null)
            {
                return Task.FromResult(false);
            }

            return MutateAsync(new PendingOperation { Kind = OperationKind.DeleteTask, ListId = listId, TaskId = taskId });
        }

        public async Task<ChecklistItem> AddChecklistItemAsync(string taskId, string displayName)
        {
            var listId = GetListIdForTask(taskId);
            if (listId == null)
            {
                return null;
            }

            var op = new PendingOperation
            {
                Kind = OperationKind.CreateChecklistItem,
                ListId = listId,
                TaskId = taskId,
                ItemId = NewId(),
                Payload = TaskPatch.NewChecklistItem(displayName)
            };
            await MutateAsync(op).ConfigureAwait(false);
            return GetTask(taskId)?.ChecklistItems.FirstOrDefault(i => i.LocalId == op.ItemId);
        }

        public Task UpdateChecklistItemAsync(string taskId, string itemId, JObject patch)
        {
            var listId = GetListIdForTask(taskId);
            if (listId == null)
            {
                return Task.FromResult(false);
            }

            return MutateAsync(new PendingOperation { Kind = OperationKind.UpdateChecklistItem, ListId = listId, TaskId = taskId, ItemId = itemId, Payload = patch });
        }

        public Task SetChecklistItemCheckedAsync(string taskId, string itemId, bool isChecked) => UpdateChecklistItemAsync(taskId, itemId, TaskPatch.ChecklistItemChecked(isChecked));

        public Task RenameChecklistItemAsync(string taskId, string itemId, string displayName) => UpdateChecklistItemAsync(taskId, itemId, TaskPatch.ChecklistItemName(displayName));

        public Task DeleteChecklistItemAsync(string taskId, string itemId)
        {
            var listId = GetListIdForTask(taskId);
            if (listId == null)
            {
                return Task.FromResult(false);
            }

            return MutateAsync(new PendingOperation { Kind = OperationKind.DeleteChecklistItem, ListId = listId, TaskId = taskId, ItemId = itemId });
        }

        private string GetListIdForTask(string taskId)
        {
            lock (_sync)
            {
                return FindTask(_state, taskId)?.ListLocalId;
            }
        }

        private async Task<bool> MutateAsync(PendingOperation op)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                string json;
                lock (_sync)
                {
                    op.Timestamp = _clock();
                    op.Sequence = _state.NextSequence++;
                    if (op.IsDelete)
                    {
                        RememberServerId(op.TargetId);
                    }

                    if (!Apply(_state, op))
                    {
                        return false;
                    }

                    Enqueue(op);
                    PruneKnownServerIds();
                    json = JsonUtil.Serialize(_state);
                }

                await _files.WriteTextAsync(StateFileName, json).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }

            RaiseChanged();
            LocalChangeQueued?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>Adds an operation to the outbox, collapsing it with earlier operations on the same entity.</summary>
        private void Enqueue(PendingOperation op)
        {
            var outbox = _state.Outbox;
            if (op.IsUpdate)
            {
                for (var i = outbox.Count - 1; i >= 0; i--)
                {
                    var existing = outbox[i];
                    if (existing.TargetId != op.TargetId)
                    {
                        continue;
                    }

                    if (existing.Sequence != _inFlight && (existing.IsCreate || existing.IsUpdate))
                    {
                        TaskPatch.Merge(existing.Payload, op.Payload);
                        return;
                    }

                    break;
                }
            }
            else if (op.IsDelete)
            {
                var target = op.TargetId;
                var neverUploaded = outbox.Any(o => o.IsCreate && o.TargetId == target && o.Sequence != _inFlight);
                outbox.RemoveAll(o => o.Sequence != _inFlight && o.Involves(target));
                if (neverUploaded)
                {
                    return;
                }
            }

            outbox.Add(op);
        }

        #endregion

        #region Sync support

        /// <summary>Returns the next operation to push (marking it in flight), dropping operations that can no longer be resolved.</summary>
        public async Task<PreparedOperation> PeekOperationAsync()
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                PreparedOperation result = null;
                string json = null;
                lock (_sync)
                {
                    var dropped = false;
                    while (_state.Outbox.Count > 0)
                    {
                        var op = _state.Outbox[0];
                        var prepared = new PreparedOperation
                        {
                            Operation = op,
                            ListServerId = ResolveServerId(op.ListId),
                            TaskServerId = ResolveServerId(op.TaskId),
                            ItemServerId = ResolveServerId(op.ItemId)
                        };

                        if (prepared.IsResolved)
                        {
                            _inFlight = op.Sequence;
                            result = prepared;
                            break;
                        }

                        // A parent was never created on the server (its create was rejected), so this can't succeed.
                        _state.Outbox.RemoveAt(0);
                        dropped = true;
                    }

                    if (dropped)
                    {
                        PruneKnownServerIds();
                        json = JsonUtil.Serialize(_state);
                    }
                }

                if (json != null)
                {
                    await _files.WriteTextAsync(StateFileName, json).ConfigureAwait(false);
                }

                return result;
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>Removes a pushed (or permanently rejected) operation. For creates, records the new server id.</summary>
        public async Task CompleteOperationAsync(PreparedOperation prepared, JObject response)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                string json;
                lock (_sync)
                {
                    var op = prepared.Operation;
                    _inFlight = null;
                    _state.Outbox.RemoveAll(o => o.Sequence == op.Sequence);

                    var serverId = op.IsCreate ? JsonUtil.GetString(response, "id") : null;
                    if (serverId != null)
                    {
                        AssignServerId(op, serverId);
                        _state.KnownServerIds[op.TargetId] = serverId;
                    }

                    PruneKnownServerIds();
                    json = JsonUtil.Serialize(_state);
                }

                await _files.WriteTextAsync(StateFileName, json).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>Leaves the in-flight operation in the outbox to retry later.</summary>
        public void ReleaseOperation()
        {
            lock (_sync)
            {
                _inFlight = null;
            }
        }

        /// <summary>
        /// Replaces the cache with server data, then replays pending operations so unsynced edits stay visible.
        /// Lists missing from <paramref name="tasksByListId"/> keep their cached tasks.
        /// </summary>
        public async Task ApplySnapshotAsync(IList<JObject> lists, IDictionary<string, IList<JObject>> tasksByListId)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                string json;
                lock (_sync)
                {
                    var localIds = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var list in _state.Lists.Where(l => l.ServerId != null))
                    {
                        localIds[list.ServerId] = list.LocalId;
                    }

                    var oldTasks = new Dictionary<string, TodoTask>(StringComparer.Ordinal);
                    foreach (var task in _state.Tasks)
                    {
                        oldTasks[task.LocalId] = task;
                        if (task.ServerId != null)
                        {
                            localIds[task.ServerId] = task.LocalId;
                        }

                        foreach (var item in task.ChecklistItems.Where(i => i.ServerId != null))
                        {
                            localIds[item.ServerId] = item.LocalId;
                        }
                    }

                    foreach (var known in _state.KnownServerIds)
                    {
                        localIds[known.Value] = known.Key;
                    }

                    Func<string, string> localIdFor = serverId =>
                    {
                        string localId;
                        return localIds.TryGetValue(serverId, out localId) ? localId : NewId();
                    };

                    var now = _clock();
                    var newLists = new List<TodoList>();
                    var newTasks = new List<TodoTask>();
                    foreach (var listJson in lists)
                    {
                        var listServerId = JsonUtil.GetString(listJson, "id");
                        if (listServerId == null)
                        {
                            continue;
                        }

                        var list = new TodoList { LocalId = localIdFor(listServerId), ServerId = listServerId };
                        GraphMapper.ApplyList(list, listJson);
                        newLists.Add(list);

                        IList<JObject> taskJsons;
                        if (!tasksByListId.TryGetValue(listServerId, out taskJsons))
                        {
                            newTasks.AddRange(_state.Tasks.Where(t => t.ListLocalId == list.LocalId));
                            continue;
                        }

                        foreach (var taskJson in taskJsons)
                        {
                            var taskServerId = JsonUtil.GetString(taskJson, "id");
                            if (taskServerId == null)
                            {
                                continue;
                            }

                            var task = new TodoTask { LocalId = localIdFor(taskServerId), ServerId = taskServerId, ListLocalId = list.LocalId };
                            GraphMapper.ApplyTask(task, taskJson, now);

                            var items = taskJson["checklistItems"] as JArray;
                            if (items != null)
                            {
                                foreach (var itemJson in items.OfType<JObject>())
                                {
                                    var itemServerId = JsonUtil.GetString(itemJson, "id");
                                    if (itemServerId == null)
                                    {
                                        continue;
                                    }

                                    var item = new ChecklistItem { LocalId = localIdFor(itemServerId), ServerId = itemServerId };
                                    GraphMapper.ApplyChecklistItem(item, itemJson);
                                    task.ChecklistItems.Add(item);
                                }
                            }
                            else
                            {
                                TodoTask oldTask;
                                if (oldTasks.TryGetValue(task.LocalId, out oldTask))
                                {
                                    task.ChecklistItems = oldTask.ChecklistItems.Where(i => i.ServerId != null).ToList();
                                }
                            }

                            newTasks.Add(task);
                        }
                    }

                    _state.Lists = newLists;
                    _state.Tasks = newTasks;
                    foreach (var op in _state.Outbox.ToList())
                    {
                        Apply(_state, op);
                    }

                    _state.LastSyncUtc = DateTime.UtcNow;
                    json = JsonUtil.Serialize(_state);
                }

                await _files.WriteTextAsync(StateFileName, json).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }

            RaiseChanged();
        }

        #endregion

        #region State helpers

        private static bool Apply(StoreState state, PendingOperation op)
        {
            switch (op.Kind)
            {
                case OperationKind.CreateList:
                    {
                        if (FindList(state, op.ListId) != null)
                        {
                            return false;
                        }

                        var list = new TodoList { LocalId = op.ListId, WellknownListName = "none", IsOwner = true };
                        GraphMapper.ApplyList(list, op.Payload);
                        state.Lists.Add(list);
                        return true;
                    }

                case OperationKind.UpdateList:
                    {
                        var list = FindList(state, op.ListId);
                        if (list == null)
                        {
                            return false;
                        }

                        GraphMapper.ApplyList(list, op.Payload);
                        return true;
                    }

                case OperationKind.DeleteList:
                    {
                        var list = FindList(state, op.ListId);
                        if (list == null)
                        {
                            return false;
                        }

                        state.Lists.Remove(list);
                        state.Tasks.RemoveAll(t => t.ListLocalId == op.ListId);
                        return true;
                    }

                case OperationKind.CreateTask:
                    {
                        if (FindList(state, op.ListId) == null || FindTask(state, op.TaskId) != null)
                        {
                            return false;
                        }

                        var task = new TodoTask
                        {
                            LocalId = op.TaskId,
                            ListLocalId = op.ListId,
                            CreatedDateTime = op.Timestamp,
                            LastModifiedDateTime = op.Timestamp
                        };
                        GraphMapper.ApplyTask(task, op.Payload, op.Timestamp);
                        state.Tasks.Add(task);
                        return true;
                    }

                case OperationKind.UpdateTask:
                    {
                        var task = FindTask(state, op.TaskId);
                        if (task == null)
                        {
                            return false;
                        }

                        GraphMapper.ApplyTask(task, op.Payload, op.Timestamp);
                        task.LastModifiedDateTime = op.Timestamp;
                        return true;
                    }

                case OperationKind.DeleteTask:
                    return state.Tasks.RemoveAll(t => t.LocalId == op.TaskId) > 0;

                case OperationKind.CreateChecklistItem:
                    {
                        var task = FindTask(state, op.TaskId);
                        if (task == null || task.ChecklistItems.Any(i => i.LocalId == op.ItemId))
                        {
                            return false;
                        }

                        var item = new ChecklistItem { LocalId = op.ItemId, CreatedDateTime = op.Timestamp };
                        GraphMapper.ApplyChecklistItem(item, op.Payload);
                        task.ChecklistItems.Add(item);
                        return true;
                    }

                case OperationKind.UpdateChecklistItem:
                    {
                        var item = FindTask(state, op.TaskId)?.ChecklistItems.FirstOrDefault(i => i.LocalId == op.ItemId);
                        if (item == null)
                        {
                            return false;
                        }

                        GraphMapper.ApplyChecklistItem(item, op.Payload);
                        return true;
                    }

                case OperationKind.DeleteChecklistItem:
                    {
                        var task = FindTask(state, op.TaskId);
                        return task != null && task.ChecklistItems.RemoveAll(i => i.LocalId == op.ItemId) > 0;
                    }

                default:
                    return false;
            }
        }

        private static TodoList FindList(StoreState state, string localId)
        {
            return localId == null ? null : state.Lists.FirstOrDefault(l => l.LocalId == localId);
        }

        private static TodoTask FindTask(StoreState state, string localId)
        {
            return localId == null ? null : state.Tasks.FirstOrDefault(t => t.LocalId == localId);
        }

        private static ChecklistItem FindChecklistItem(StoreState state, string localId)
        {
            if (localId == null)
            {
                return null;
            }

            foreach (var task in state.Tasks)
            {
                foreach (var item in task.ChecklistItems)
                {
                    if (item.LocalId == localId)
                    {
                        return item;
                    }
                }
            }

            return null;
        }

        private string ResolveServerId(string localId)
        {
            if (localId == null)
            {
                return null;
            }

            var serverId = FindList(_state, localId)?.ServerId ?? FindTask(_state, localId)?.ServerId ?? FindChecklistItem(_state, localId)?.ServerId;
            if (serverId == null)
            {
                _state.KnownServerIds.TryGetValue(localId, out serverId);
            }

            return serverId;
        }

        private void RememberServerId(string localId)
        {
            var serverId = ResolveServerId(localId);
            if (serverId != null)
            {
                _state.KnownServerIds[localId] = serverId;
            }
        }

        private void AssignServerId(PendingOperation op, string serverId)
        {
            switch (op.Kind)
            {
                case OperationKind.CreateList:
                    var list = FindList(_state, op.ListId);
                    if (list != null)
                    {
                        list.ServerId = serverId;
                    }

                    break;
                case OperationKind.CreateTask:
                    var task = FindTask(_state, op.TaskId);
                    if (task != null)
                    {
                        task.ServerId = serverId;
                    }

                    break;
                case OperationKind.CreateChecklistItem:
                    var item = FindChecklistItem(_state, op.ItemId);
                    if (item != null)
                    {
                        item.ServerId = serverId;
                    }

                    break;
            }
        }

        private void PruneKnownServerIds()
        {
            if (_state.KnownServerIds.Count == 0)
            {
                return;
            }

            var stale = _state.KnownServerIds.Keys.Where(id => !_state.Outbox.Any(o => o.Involves(id))).ToList();
            foreach (var id in stale)
            {
                _state.KnownServerIds.Remove(id);
            }
        }

        private static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        private void RaiseChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        #endregion
    }
}
