using System;

namespace LiveTask.Core.Models
{
    /// <summary>A step within a task (Graph checklistItem).</summary>
    public sealed class ChecklistItem
    {
        public string LocalId { get; set; }

        public string ServerId { get; set; }

        public string DisplayName { get; set; }

        public bool IsChecked { get; set; }

        public DateTime? CreatedDateTime { get; set; }

        public ChecklistItem Clone()
        {
            return (ChecklistItem)MemberwiseClone();
        }
    }
}
