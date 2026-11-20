using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using LiveTask.Core.Models;

namespace LiveTask.Core.Tiles
{
    /// <summary>Builds adaptive live tile XML showing the most pressing tasks.</summary>
    public static class TileContentBuilder
    {
        /// <summary>Number shown on the badge: incomplete tasks due today or overdue.</summary>
        public static int GetBadgeCount(IEnumerable<TodoTask> tasks, DateTime today)
        {
            return tasks.Count(t => TaskQueries.IsDueTodayOrOverdue(t, today));
        }

        /// <summary>Returns tile XML, or null when there is nothing to show.</summary>
        public static string Build(IEnumerable<TodoTask> tasks, DateTime today)
        {
            var all = tasks.ToList();
            var top = TaskQueries.ForTile(all, today, 8);
            if (top.Count == 0)
            {
                return null;
            }

            var dueCount = GetBadgeCount(all, today);
            var activeCount = all.Count(t => !t.IsCompleted);
            var header = dueCount > 0 ? dueCount + " due today" : activeCount + (activeCount == 1 ? " task" : " tasks");

            var visual = new XElement("visual",
                new XAttribute("branding", "nameAndLogo"),
                Binding("TileMedium", null, top.Take(4), today),
                Binding("TileWide", header, top.Take(4), today),
                Binding("TileLarge", header, top.Take(8), today));

            return new XElement("tile", visual).ToString(SaveOptions.DisableFormatting);
        }

        private static XElement Binding(string template, string header, IEnumerable<TodoTask> tasks, DateTime today)
        {
            var binding = new XElement("binding", new XAttribute("template", template));
            if (header != null)
            {
                binding.Add(new XElement("text", new XAttribute("hint-style", "base"), header));
            }

            foreach (var task in tasks)
            {
                var title = task.Title;
                if (template != "TileMedium" && TaskQueries.IsOverdue(task, today))
                {
                    title = "! " + title;
                }

                binding.Add(new XElement("text", new XAttribute("hint-style", "captionSubtle"), title));
            }

            return binding;
        }
    }
}
