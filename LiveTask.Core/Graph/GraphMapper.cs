using System;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using LiveTask.Core.Models;
using Newtonsoft.Json.Linq;

namespace LiveTask.Core.Graph
{
    /// <summary>
    /// Converts between Graph To Do JSON and the local models. The same Apply* methods are used for
    /// full server objects and for partial PATCH payloads, so local edits and server data share one code path.
    /// </summary>
    public static class GraphMapper
    {
        private const string GraphDateFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff";

        public static void ApplyList(TodoList list, JObject json)
        {
            foreach (var property in json.Properties())
            {
                var value = property.Value;
                switch (property.Name)
                {
                    case "displayName":
                        list.DisplayName = AsString(value) ?? string.Empty;
                        break;
                    case "wellknownListName":
                        list.WellknownListName = AsString(value);
                        break;
                    case "isOwner":
                        list.IsOwner = AsBool(value, true);
                        break;
                    case "isShared":
                        list.IsShared = AsBool(value, false);
                        break;
                }
            }
        }

        /// <param name="now">Local time used when a task becomes completed without a completedDateTime.</param>
        public static void ApplyTask(TodoTask task, JObject json, DateTime now)
        {
            DateTime? completed = null;
            var hasCompleted = false;

            foreach (var property in json.Properties())
            {
                var value = property.Value;
                switch (property.Name)
                {
                    case "title":
                        task.Title = AsString(value) ?? string.Empty;
                        break;
                    case "status":
                        task.Status = AsString(value) ?? "notStarted";
                        break;
                    case "importance":
                        task.Importance = AsString(value) ?? "normal";
                        break;
                    case "isReminderOn":
                        task.IsReminderOn = AsBool(value, false);
                        break;
                    case "reminderDateTime":
                        task.ReminderDateTime = ParseDateTimeTimeZone(value, false);
                        break;
                    case "dueDateTime":
                        task.DueDate = ParseDateTimeTimeZone(value, true);
                        break;
                    case "completedDateTime":
                        hasCompleted = true;
                        completed = ParseDateTimeTimeZone(value, false);
                        break;
                    case "body":
                        task.Notes = ParseBody(value as JObject);
                        break;
                    case "recurrence":
                        task.IsRecurring = value != null && value.Type == JTokenType.Object;
                        break;
                    case "createdDateTime":
                        task.CreatedDateTime = ParseOffset(value);
                        break;
                    case "lastModifiedDateTime":
                        task.LastModifiedDateTime = ParseOffset(value);
                        break;
                }
            }

            if (!task.IsCompleted)
            {
                task.CompletedDateTime = null;
            }
            else if (hasCompleted && completed.HasValue)
            {
                task.CompletedDateTime = completed;
            }
            else if (!task.CompletedDateTime.HasValue)
            {
                task.CompletedDateTime = now;
            }
        }

        public static void ApplyChecklistItem(ChecklistItem item, JObject json)
        {
            foreach (var property in json.Properties())
            {
                var value = property.Value;
                switch (property.Name)
                {
                    case "displayName":
                        item.DisplayName = AsString(value) ?? string.Empty;
                        break;
                    case "isChecked":
                        item.IsChecked = AsBool(value, false);
                        break;
                    case "createdDateTime":
                        item.CreatedDateTime = ParseOffset(value);
                        break;
                }
            }
        }

        /// <summary>
        /// Parses a Graph dateTimeTimeZone into local wall-clock time. Due dates are date-only: To Do stores them as
        /// local midnight converted to UTC, so a midnight value is taken literally and anything else is converted.
        /// </summary>
        public static DateTime? ParseDateTimeTimeZone(JToken token, bool dateOnly)
        {
            var obj = token as JObject;
            var text = JsonUtil.GetString(obj, "dateTime");
            if (text == null)
            {
                return null;
            }

            DateTime parsed;
            if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
            {
                return null;
            }

            var timeZone = JsonUtil.GetString(obj, "timeZone");
            var isUtc = string.IsNullOrEmpty(timeZone)
                || string.Equals(timeZone, "UTC", StringComparison.OrdinalIgnoreCase)
                || string.Equals(timeZone, "Etc/UTC", StringComparison.OrdinalIgnoreCase)
                || string.Equals(timeZone, "Coordinated Universal Time", StringComparison.OrdinalIgnoreCase);

            if (parsed.Kind == DateTimeKind.Local)
            {
                parsed = parsed.ToUniversalTime();
                isUtc = true;
            }

            if (dateOnly)
            {
                if (!isUtc || parsed.TimeOfDay == TimeSpan.Zero)
                {
                    return DateTime.SpecifyKind(parsed.Date, DateTimeKind.Unspecified);
                }

                return DateTime.SpecifyKind(DateTime.SpecifyKind(parsed, DateTimeKind.Utc).ToLocalTime().Date, DateTimeKind.Unspecified);
            }

            if (isUtc)
            {
                return DateTime.SpecifyKind(DateTime.SpecifyKind(parsed, DateTimeKind.Utc).ToLocalTime(), DateTimeKind.Unspecified);
            }

            return DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
        }

        /// <summary>Builds a Graph dateTimeTimeZone (always UTC) from a local wall-clock time.</summary>
        public static JObject ToDateTimeTimeZone(DateTime localWallClock)
        {
            var utc = DateTime.SpecifyKind(localWallClock, DateTimeKind.Local).ToUniversalTime();
            return new JObject
            {
                ["dateTime"] = utc.ToString(GraphDateFormat, CultureInfo.InvariantCulture),
                ["timeZone"] = "UTC"
            };
        }

        private static DateTime? ParseOffset(JToken token)
        {
            var text = AsString(token);
            DateTimeOffset value;
            if (text != null && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out value))
            {
                return DateTime.SpecifyKind(value.LocalDateTime, DateTimeKind.Unspecified);
            }

            return null;
        }

        private static string ParseBody(JObject body)
        {
            var content = JsonUtil.GetString(body, "content");
            if (string.IsNullOrEmpty(content))
            {
                return null;
            }

            if (string.Equals(JsonUtil.GetString(body, "contentType"), "html", StringComparison.OrdinalIgnoreCase))
            {
                content = Regex.Replace(content, @"<\s*(br|/p|/div|/li)\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
                content = Regex.Replace(content, "<[^>]+>", string.Empty);
                content = WebUtility.HtmlDecode(content);
            }

            content = content.Replace("\r\n", "\n").Trim();
            return content.Length == 0 ? null : content;
        }

        private static string AsString(JToken token)
        {
            return token == null || token.Type == JTokenType.Null ? null : (string)token;
        }

        private static bool AsBool(JToken token, bool fallback)
        {
            return token != null && token.Type == JTokenType.Boolean ? (bool)token : fallback;
        }
    }
}
