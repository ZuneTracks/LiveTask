using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using LiveTask.Core.Graph;
using LiveTask.Core.Storage;
using LiveTask.Core.Sync;
using Newtonsoft.Json.Linq;
using Xunit;

namespace LiveTask.Core.Tests
{
    public class SyncTests
    {
        private readonly FakeGraph _graph = new FakeGraph();
        private readonly MemoryFileStore _files = new MemoryFileStore();
        private readonly TodoStore _store;
        private readonly SyncService _sync;
        private readonly string _defaultListServerId;

        public SyncTests()
        {
            _defaultListServerId = (string)_graph.AddList("Tasks", "defaultList")["id"];
            _store = new TodoStore(_files);
            _sync = NewSync(_store);
        }

        private SyncService NewSync(TodoStore store)
        {
            return new SyncService(store, new GraphTodoClient(new HttpClient(_graph), new StaticTokenProvider()));
        }

        private async Task<string> InitialSyncAsync()
        {
            await _sync.SyncAsync();
            Assert.Equal(SyncState.Idle, _sync.State);
            return _store.GetDefaultList().LocalId;
        }

        [Fact]
        public async Task OfflineEditsAreUploadedWithParentIdsResolved()
        {
            await InitialSyncAsync();
            _graph.Offline = true;

            var list = await _store.CreateListAsync("Groceries");
            var task = await _store.CreateTaskAsync(list.LocalId, "Milk");
            await _store.AddChecklistItemAsync(task.LocalId, "2%");
            await _sync.SyncAsync();
            Assert.Equal(SyncState.Offline, _sync.State);
            Assert.Equal(3, _store.PendingChangeCount);

            _graph.Offline = false;
            await _sync.SyncAsync();

            Assert.Equal(SyncState.Idle, _sync.State);
            Assert.Equal(0, _store.PendingChangeCount);
            var serverTask = _graph.FindTask("Milk");
            Assert.NotNull(serverTask);
            Assert.Equal("2%", (string)serverTask["checklistItems"][0]["displayName"]);

            var synced = _store.GetTask(task.LocalId);
            Assert.Equal((string)serverTask["id"], synced.ServerId);
            Assert.Single(synced.ChecklistItems);
            Assert.NotNull(synced.ChecklistItems[0].ServerId);
        }

        [Fact]
        public async Task EditsToTheSameTaskAreCoalesced()
        {
            var listId = await InitialSyncAsync();
            _graph.Offline = true;

            var task = await _store.CreateTaskAsync(listId, "Draft");
            await _store.SetTaskTitleAsync(task.LocalId, "Final");
            await _store.SetTaskImportantAsync(task.LocalId, true);
            await _store.SetTaskCompletedAsync(task.LocalId, true);
            Assert.Equal(1, _store.PendingChangeCount);

            _graph.Offline = false;
            _graph.Requests.Clear();
            await _sync.SyncAsync(pull: false);

            Assert.Single(_graph.Requests, r => r.StartsWith("POST", StringComparison.Ordinal));
            Assert.DoesNotContain(_graph.Requests, r => r.StartsWith("PATCH", StringComparison.Ordinal));
            var serverTask = _graph.FindTask("Final");
            Assert.Equal("high", (string)serverTask["importance"]);
            Assert.Equal("completed", (string)serverTask["status"]);
        }

        [Fact]
        public async Task DeletingAnUnsyncedTaskSendsNothing()
        {
            var listId = await InitialSyncAsync();
            _graph.Offline = true;

            var task = await _store.CreateTaskAsync(listId, "Oops");
            await _store.AddChecklistItemAsync(task.LocalId, "step");
            await _store.DeleteTaskAsync(task.LocalId);

            Assert.Equal(0, _store.PendingChangeCount);
            Assert.Null(_store.GetTask(task.LocalId));
        }

        [Fact]
        public async Task DeleteDuringInFlightCreateUsesTheNewServerId()
        {
            var listId = await InitialSyncAsync();
            var task = await _store.CreateTaskAsync(listId, "Racing");

            var create = await _store.PeekOperationAsync();
            Assert.Equal(OperationKind.CreateTask, create.Operation.Kind);
            await _store.DeleteTaskAsync(task.LocalId);
            await _store.CompleteOperationAsync(create, new JObject { ["id"] = "server-task" });

            var delete = await _store.PeekOperationAsync();
            Assert.Equal(OperationKind.DeleteTask, delete.Operation.Kind);
            Assert.Equal("server-task", delete.TaskServerId);
        }

        [Fact]
        public async Task PullKeepsPendingLocalEditsVisible()
        {
            var listId = await InitialSyncAsync();
            var serverTask = _graph.AddTask(_defaultListServerId, "Server title");
            await _sync.SyncAsync();
            var local = _store.GetTasks().Single();

            _graph.Offline = true;
            await _store.SetTaskTitleAsync(local.LocalId, "Local title");
            serverTask["importance"] = "high";

            await _store.ApplySnapshotAsync(_graph.Lists, _graph.Tasks.ToDictionary(kv => kv.Key, kv => (System.Collections.Generic.IList<JObject>)kv.Value));

            var merged = _store.GetTask(local.LocalId);
            Assert.Equal("Local title", merged.Title);
            Assert.True(merged.IsImportant);
            Assert.Equal(1, _store.PendingChangeCount);
        }

        [Fact]
        public async Task UpdateToTaskDeletedOnServerIsDropped()
        {
            await InitialSyncAsync();
            _graph.AddTask(_defaultListServerId, "Doomed");
            await _sync.SyncAsync();
            var local = _store.GetTasks().Single();

            _graph.Tasks[_defaultListServerId].Clear();
            await _store.SetTaskCompletedAsync(local.LocalId, true);
            await _sync.SyncAsync();

            Assert.Equal(SyncState.Idle, _sync.State);
            Assert.Equal(0, _store.PendingChangeCount);
            Assert.Empty(_store.GetTasks());
        }

        [Fact]
        public async Task RejectedChangeIsDroppedButTransientFailureIsRetried()
        {
            var listId = await InitialSyncAsync();

            _graph.Failures["POST me/todo/lists/"] = 400;
            await _store.CreateTaskAsync(listId, "Bad");
            await _sync.SyncAsync();
            Assert.Equal(SyncState.Idle, _sync.State);
            Assert.NotNull(_sync.LastError);
            Assert.Equal(0, _store.PendingChangeCount);
            Assert.Empty(_store.GetTasks());

            _graph.Failures["POST me/todo/lists/"] = 503;
            await _store.CreateTaskAsync(listId, "Later");
            await _sync.SyncAsync();
            Assert.Equal(SyncState.Error, _sync.State);
            Assert.Equal(1, _store.PendingChangeCount);

            _graph.Failures.Clear();
            await _sync.SyncAsync();
            Assert.Equal(SyncState.Idle, _sync.State);
            Assert.NotNull(_graph.FindTask("Later"));
        }

        [Fact]
        public async Task OutboxSurvivesRestart()
        {
            var listId = await InitialSyncAsync();
            _graph.Offline = true;
            var task = await _store.CreateTaskAsync(listId, "Persisted");

            var reloaded = new TodoStore(_files);
            await reloaded.LoadAsync();
            Assert.Equal(1, reloaded.PendingChangeCount);
            Assert.Equal("Persisted", reloaded.GetTask(task.LocalId).Title);

            _graph.Offline = false;
            await NewSync(reloaded).SyncAsync();
            Assert.NotNull(_graph.FindTask("Persisted"));
            Assert.NotNull(reloaded.GetTask(task.LocalId).ServerId);
        }

        [Fact]
        public async Task DeletingAListRemovesItsTasksAndPendingWork()
        {
            await InitialSyncAsync();
            var list = await _store.CreateListAsync("Trip");
            await _sync.SyncAsync();
            Assert.NotNull(_store.GetList(list.LocalId).ServerId);

            _graph.Offline = true;
            await _store.CreateTaskAsync(list.LocalId, "Passport");
            await _store.DeleteListAsync(list.LocalId);
            Assert.Equal(1, _store.PendingChangeCount);
            Assert.Empty(_store.GetTasks());

            _graph.Offline = false;
            await _sync.SyncAsync();
            Assert.DoesNotContain(_graph.Lists, l => (string)l["displayName"] == "Trip");
            Assert.Null(_store.GetList(list.LocalId));
        }
    }
}
