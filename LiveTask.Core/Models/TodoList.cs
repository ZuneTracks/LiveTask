using Newtonsoft.Json;

namespace LiveTask.Core.Models
{
    /// <summary>A Microsoft To Do task list (Graph todoTaskList).</summary>
    public sealed class TodoList
    {
        /// <summary>Stable id used inside the app, even before the list exists on the server.</summary>
        public string LocalId { get; set; }

        /// <summary>Graph id; null until the list has been created on the server.</summary>
        public string ServerId { get; set; }

        public string DisplayName { get; set; }

        /// <summary>Graph wellknownListName: none, defaultList or flaggedEmails.</summary>
        public string WellknownListName { get; set; }

        public bool IsOwner { get; set; } = true;

        public bool IsShared { get; set; }

        [JsonIgnore]
        public bool IsDefaultList => WellknownListName == "defaultList";

        [JsonIgnore]
        public bool IsFlaggedEmails => WellknownListName == "flaggedEmails";

        [JsonIgnore]
        public bool CanRenameOrDelete => IsOwner && (string.IsNullOrEmpty(WellknownListName) || WellknownListName == "none");

        public TodoList Clone()
        {
            return (TodoList)MemberwiseClone();
        }
    }
}
