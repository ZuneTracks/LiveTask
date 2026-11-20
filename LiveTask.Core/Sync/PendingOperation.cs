using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace LiveTask.Core.Sync
{
    public enum OperationKind
    {
        CreateList,
        UpdateList,
        DeleteList,
        CreateTask,
        UpdateTask,
        DeleteTask,
        CreateChecklistItem,
        UpdateChecklistItem,
        DeleteChecklistItem
    }

    /// <summary>
    /// A local change waiting to be sent to Graph. Entities are referenced by local id; server ids are resolved
    /// when the operation is pushed, so operations can depend on entities that were themselves created offline.
    /// </summary>
    public sealed class PendingOperation
    {
        public long Sequence { get; set; }

        [JsonConverter(typeof(StringEnumConverter))]
        public OperationKind Kind { get; set; }

        public string ListId { get; set; }

        public string TaskId { get; set; }

        public string ItemId { get; set; }

        /// <summary>Graph JSON body (for creates and updates).</summary>
        public JObject Payload { get; set; }

        /// <summary>Local time the change was made.</summary>
        public DateTime Timestamp { get; set; }

        [JsonIgnore]
        public bool IsCreate => Kind == OperationKind.CreateList || Kind == OperationKind.CreateTask || Kind == OperationKind.CreateChecklistItem;

        [JsonIgnore]
        public bool IsUpdate => Kind == OperationKind.UpdateList || Kind == OperationKind.UpdateTask || Kind == OperationKind.UpdateChecklistItem;

        [JsonIgnore]
        public bool IsDelete => Kind == OperationKind.DeleteList || Kind == OperationKind.DeleteTask || Kind == OperationKind.DeleteChecklistItem;

        /// <summary>Local id of the entity this operation changes.</summary>
        [JsonIgnore]
        public string TargetId
        {
            get
            {
                switch (Kind)
                {
                    case OperationKind.CreateList:
                    case OperationKind.UpdateList:
                    case OperationKind.DeleteList:
                        return ListId;
                    case OperationKind.CreateTask:
                    case OperationKind.UpdateTask:
                    case OperationKind.DeleteTask:
                        return TaskId;
                    default:
                        return ItemId;
                }
            }
        }

        /// <summary>True if this operation touches <paramref name="localId"/> or something contained in it.</summary>
        public bool Involves(string localId)
        {
            return ListId == localId || TaskId == localId || ItemId == localId;
        }
    }

    /// <summary>An operation ready to push, with server ids resolved.</summary>
    public sealed class PreparedOperation
    {
        public PendingOperation Operation { get; set; }

        public string ListServerId { get; set; }

        public string TaskServerId { get; set; }

        public string ItemServerId { get; set; }

        public bool IsResolved
        {
            get
            {
                switch (Operation.Kind)
                {
                    case OperationKind.CreateList:
                        return true;
                    case OperationKind.UpdateList:
                    case OperationKind.DeleteList:
                    case OperationKind.CreateTask:
                        return ListServerId != null;
                    case OperationKind.UpdateTask:
                    case OperationKind.DeleteTask:
                    case OperationKind.CreateChecklistItem:
                        return ListServerId != null && TaskServerId != null;
                    default:
                        return ListServerId != null && TaskServerId != null && ItemServerId != null;
                }
            }
        }
    }
}
