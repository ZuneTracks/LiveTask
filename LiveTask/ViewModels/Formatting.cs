using System;
using System.Collections.Generic;
using System.Globalization;
using LiveTask.Core;
using LiveTask.Core.Models;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace LiveTask.ViewModels
{
    /// <summary>Display helpers, also used as x:Bind functions.</summary>
    public static class Formatting
    {
        private static Brush _overdueBrush;

        public const string StarOutlineGlyph = "\uE734";
        public const string StarFilledGlyph = "\uE735";

        public static string DueText(DateTime due, DateTime today)
        {
            var days = (due.Date - today.Date).Days;
            if (days == 0)
            {
                return "Due today";
            }

            if (days == 1)
            {
                return "Due tomorrow";
            }

            if (days == -1)
            {
                return "Due yesterday";
            }

            var format = due.Year == today.Year ? "ddd, MMM d" : "ddd, MMM d, yyyy";
            return (days < 0 ? "Overdue, " : "Due ") + due.ToString(format, CultureInfo.CurrentCulture);
        }

        public static string ReminderText(DateTime reminder, DateTime today)
        {
            var time = reminder.ToString("t", CultureInfo.CurrentCulture);
            var days = (reminder.Date - today.Date).Days;
            if (days == 0)
            {
                return "Remind me at " + time;
            }

            if (days == 1)
            {
                return "Remind me tomorrow at " + time;
            }

            return "Remind me " + reminder.ToString("ddd, MMM d", CultureInfo.CurrentCulture) + " at " + time;
        }

        /// <summary>Secondary line for a task row: list name, steps, reminder, note and repeat indicators.</summary>
        public static string Details(TodoTask task, string listName, DateTime today)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(listName))
            {
                parts.Add(listName);
            }

            if (task.ChecklistItems.Count > 0)
            {
                var done = 0;
                foreach (var item in task.ChecklistItems)
                {
                    if (item.IsChecked)
                    {
                        done++;
                    }
                }

                parts.Add(done + " of " + task.ChecklistItems.Count);
            }

            if (task.IsReminderOn && task.ReminderDateTime.HasValue && !task.IsCompleted)
            {
                parts.Add("Reminder");
            }

            if (task.IsRecurring)
            {
                parts.Add("Repeats");
            }

            if (!string.IsNullOrWhiteSpace(task.Notes))
            {
                parts.Add("Note");
            }

            return string.Join(" \u2022 ", parts);
        }

        public static Brush DueBrush(bool overdue)
        {
            if (!overdue)
            {
                return (Brush)Application.Current.Resources["SystemControlForegroundBaseMediumBrush"];
            }

            if (_overdueBrush == null)
            {
                _overdueBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xD1, 0x34, 0x38));
            }

            return _overdueBrush;
        }

        public static Brush StarBrush(bool important)
        {
            return (Brush)Application.Current.Resources[important ? "SystemControlForegroundAccentBrush" : "SystemControlForegroundBaseMediumBrush"];
        }

        public static string StarGlyph(bool important)
        {
            return important ? StarFilledGlyph : StarOutlineGlyph;
        }

        public static bool IsOverdue(TodoTask task, DateTime today)
        {
            return TaskQueries.IsOverdue(task, today);
        }
    }
}
