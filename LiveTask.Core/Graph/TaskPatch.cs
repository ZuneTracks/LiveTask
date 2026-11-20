using System;
using Newtonsoft.Json.Linq;

namespace LiveTask.Core.Graph
{
    /// <summary>Builders for Graph PATCH/POST payloads.</summary>
    public static class TaskPatch
    {
        public static JObject NewList(string displayName)
        {
            return new JObject { ["displayName"] = displayName };
        }

        public static JObject NewTask(string title, bool important, DateTime? dueDate)
        {
            var json = new JObject { ["title"] = title };
            if (important)
            {
                json["importance"] = "high";
            }

            if (dueDate.HasValue)
            {
                json["dueDateTime"] = GraphMapper.ToDateTimeTimeZone(dueDate.Value.Date);
            }

            return json;
        }

        public static JObject Title(string title)
        {
            return new JObject { ["title"] = title };
        }

        public static JObject Completed(bool completed)
        {
            return new JObject { ["status"] = completed ? "completed" : "notStarted" };
        }

        public static JObject Important(bool important)
        {
            return new JObject { ["importance"] = important ? "high" : "normal" };
        }

        public static JObject DueDate(DateTime? dueDate)
        {
            return new JObject
            {
                ["dueDateTime"] = dueDate.HasValue ? (JToken)GraphMapper.ToDateTimeTimeZone(dueDate.Value.Date) : JValue.CreateNull()
            };
        }

        public static JObject Reminder(DateTime? reminder)
        {
            if (!reminder.HasValue)
            {
                return new JObject { ["isReminderOn"] = false };
            }

            return new JObject
            {
                ["isReminderOn"] = true,
                ["reminderDateTime"] = GraphMapper.ToDateTimeTimeZone(reminder.Value)
            };
        }

        public static JObject Notes(string notes)
        {
            return new JObject
            {
                ["body"] = new JObject { ["content"] = notes ?? string.Empty, ["contentType"] = "text" }
            };
        }

        public static JObject NewChecklistItem(string displayName)
        {
            return new JObject { ["displayName"] = displayName };
        }

        public static JObject ChecklistItemChecked(bool isChecked)
        {
            return new JObject { ["isChecked"] = isChecked };
        }

        public static JObject ChecklistItemName(string displayName)
        {
            return new JObject { ["displayName"] = displayName };
        }

        /// <summary>Shallow merge; later values win.</summary>
        public static void Merge(JObject target, JObject patch)
        {
            foreach (var property in patch.Properties())
            {
                target[property.Name] = property.Value.DeepClone();
            }
        }
    }
}
