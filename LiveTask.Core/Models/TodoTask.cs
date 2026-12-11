using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LiveTask.Core.Models
{
    /// <summary>
    /// A task (Graph todoTask). Dates are local wall-clock values (DateTimeKind.Unspecified).
    /// </summary>
    public sealed class TodoTask
    {
        public string LocalId { get; set; }

        public string ServerId { get; set; }

        public string ListLocalId { get; set; }

        public string Title { get; set; } = string.Empty;

        /// <summary>Graph status: notStarted, inProgress, completed, waitingOnOthers or deferred.</summary>
        public string Status { get; set; } = "notStarted";

        /// <summary>Graph importance: low, normal or high.</summary>
        public string Importance { get; set; } = "normal";

        /// <summary>Due date (date only).</summary>
        public DateTime? DueDate { get; set; }

        public bool IsReminderOn { get; set; }

        public DateTime? ReminderDateTime { get; set; }

        public string Notes { get; set; }

        public bool IsRecurring { get; set; }

        public DateTime? CompletedDateTime { get; set; }

        public DateTime? CreatedDateTime { get; set; }

        public DateTime? LastModifiedDateTime { get; set; }

        public List<ChecklistItem> ChecklistItems { get; set; } = new List<ChecklistItem>();

        [JsonIgnore]
        public bool IsCompleted => Status == "completed";

        [JsonIgnore]
        public bool IsImportant => Importance == "high";

        public TodoTask Clone()
        {
            var copy = (TodoTask)MemberwiseClone();
            copy.ChecklistItems = ChecklistItems.Select(i => i.Clone()).ToList();
            return copy;
        }
    }
}
