using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using LiveTask.Core.Models;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace LiveTask.Services
{
    /// <summary>
    /// Schedules local toasts for task reminders so they fire on this device even when offline.
    /// </summary>
    internal static class ReminderService
    {
        private const int MaxScheduled = 64;
        public const string LaunchPrefix = "task:";

        public static void Update(IReadOnlyList<TodoTask> tasks)
        {
            try
            {
                var notifier = ToastNotificationManager.CreateToastNotifier();
                foreach (var scheduled in notifier.GetScheduledToastNotifications())
                {
                    notifier.RemoveFromSchedule(scheduled);
                }

                var now = DateTime.Now.AddSeconds(5);
                var due = tasks
                    .Where(t => !t.IsCompleted && t.IsReminderOn && t.ReminderDateTime.HasValue && t.ReminderDateTime.Value > now)
                    .OrderBy(t => t.ReminderDateTime.Value)
                    .Take(MaxScheduled);

                foreach (var task in due)
                {
                    var deliveryTime = new DateTimeOffset(DateTime.SpecifyKind(task.ReminderDateTime.Value, DateTimeKind.Local));
                    notifier.AddToSchedule(new ScheduledToastNotification(BuildToast(task), deliveryTime));
                }
            }
            catch (Exception)
            {
                // Reminders are best effort.
            }
        }

        public static void Clear()
        {
            Update(new List<TodoTask>());
        }

        private static XmlDocument BuildToast(TodoTask task)
        {
            var toast = new XElement("toast",
                new XAttribute("scenario", "reminder"),
                new XAttribute("launch", LaunchPrefix + task.LocalId),
                new XElement("visual",
                    new XElement("binding",
                        new XAttribute("template", "ToastGeneric"),
                        new XElement("text", task.Title),
                        new XElement("text", "Reminder"))),
                new XElement("actions",
                    new XElement("action", new XAttribute("activationType", "system"), new XAttribute("arguments", "snooze"), new XAttribute("content", string.Empty)),
                    new XElement("action", new XAttribute("activationType", "system"), new XAttribute("arguments", "dismiss"), new XAttribute("content", string.Empty))));
            var doc = new XmlDocument();
            doc.LoadXml(toast.ToString(SaveOptions.DisableFormatting));
            return doc;
        }
    }
}
