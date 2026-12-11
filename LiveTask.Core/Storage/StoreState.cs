using System;
using System.Collections.Generic;
using LiveTask.Core.Models;
using LiveTask.Core.Sync;

namespace LiveTask.Core.Storage
{
    /// <summary>Everything persisted by <see cref="TodoStore"/>, saved as one file so the cache and outbox stay consistent.</summary>
    public sealed class StoreState
    {
        public int Version { get; set; } = 1;

        public List<TodoList> Lists { get; set; } = new List<TodoList>();

        public List<TodoTask> Tasks { get; set; } = new List<TodoTask>();

        public List<PendingOperation> Outbox { get; set; } = new List<PendingOperation>();

        /// <summary>Server ids for entities that no longer exist locally but are still referenced by pending operations.</summary>
        public Dictionary<string, string> KnownServerIds { get; set; } = new Dictionary<string, string>();

        public long NextSequence { get; set; } = 1;

        public DateTime? LastSyncUtc { get; set; }
    }
}
