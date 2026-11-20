using System;
using System.Collections.Generic;
using System.Linq;
using LiveTask.Core.Models;

namespace LiveTask.Core
{
    public enum TaskSortOrder
    {
        Newest,
        DueDate,
        Importance,
        Alphabetical
    }

    /// <summary>Filtering and ordering shared by the task views and the live tile.</summary>
    public static class TaskQueries
    {
        public static bool IsOverdue(TodoTask task, DateTime today)
        {
            return !task.IsCompleted && task.DueDate.HasValue && task.DueDate.Value.Date < today.Date;
        }

        public static bool IsDueTodayOrOverdue(TodoTask task, DateTime today)
        {
            return !task.IsCompleted && task.DueDate.HasValue && task.DueDate.Value.Date <= today.Date;
        }

        public static IList<TodoTask> SortActive(IEnumerable<TodoTask> tasks, TaskSortOrder order)
        {
            var active = tasks.Where(t => !t.IsCompleted);
            switch (order)
            {
                case TaskSortOrder.DueDate:
                    return active.OrderBy(t => t.DueDate.HasValue ? 0 : 1)
                        .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
                        .ThenByDescending(t => t.CreatedDateTime ?? DateTime.MinValue)
                        .ToList();
                case TaskSortOrder.Importance:
                    return active.OrderByDescending(t => t.IsImportant)
                        .ThenByDescending(t => t.CreatedDateTime ?? DateTime.MinValue)
                        .ToList();
                case TaskSortOrder.Alphabetical:
                    return active.OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
                default:
                    return active.OrderByDescending(t => t.CreatedDateTime ?? DateTime.MinValue).ToList();
            }
        }

        public static IList<TodoTask> SortCompleted(IEnumerable<TodoTask> tasks)
        {
            return tasks.Where(t => t.IsCompleted)
                .OrderByDescending(t => t.CompletedDateTime ?? DateTime.MinValue)
                .ToList();
        }

        /// <summary>Incomplete tasks for the live tile: overdue and due today first, then important, then upcoming, then newest.</summary>
        public static IList<TodoTask> ForTile(IEnumerable<TodoTask> tasks, DateTime today, int max)
        {
            return tasks.Where(t => !t.IsCompleted)
                .OrderBy(t => IsDueTodayOrOverdue(t, today) ? 0 : t.IsImportant ? 1 : t.DueDate.HasValue ? 2 : 3)
                .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
                .ThenByDescending(t => t.CreatedDateTime ?? DateTime.MinValue)
                .Take(max)
                .ToList();
        }
    }
}
