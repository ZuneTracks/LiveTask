using System;
using System.Collections.Generic;
using LiveTask.Core.Graph;
using LiveTask.Core.Models;
using LiveTask.Core.Tiles;
using Newtonsoft.Json.Linq;
using Xunit;

namespace LiveTask.Core.Tests
{
    public class MapperTests
    {
        [Fact]
        public void DueDateRoundTripsThroughUtc()
        {
            var due = new DateTime(2026, 11, 21);
            var json = TaskPatch.DueDate(due);
            Assert.Equal("UTC", (string)json["dueDateTime"]["timeZone"]);

            var task = new TodoTask();
            GraphMapper.ApplyTask(task, json, DateTime.Now);
            Assert.Equal(due, task.DueDate);
        }

        [Fact]
        public void MidnightUtcDueDateIsTakenLiterally()
        {
            var json = JObject.Parse("{\"dueDateTime\":{\"dateTime\":\"2026-11-21T00:00:00.0000000\",\"timeZone\":\"UTC\"}}");
            var task = new TodoTask();
            GraphMapper.ApplyTask(task, JsonUtil.ParseObject(json.ToString()), DateTime.Now);
            Assert.Equal(new DateTime(2026, 11, 21), task.DueDate);
        }

        [Fact]
        public void ClearingDueDateAndCompletionStateAreApplied()
        {
            var task = new TodoTask { DueDate = DateTime.Today };
            var now = new DateTime(2026, 11, 20, 9, 30, 0);
            GraphMapper.ApplyTask(task, TaskPatch.DueDate(null), now);
            Assert.Null(task.DueDate);

            GraphMapper.ApplyTask(task, TaskPatch.Completed(true), now);
            Assert.True(task.IsCompleted);
            Assert.Equal(now, task.CompletedDateTime);

            GraphMapper.ApplyTask(task, TaskPatch.Completed(false), now);
            Assert.Null(task.CompletedDateTime);
        }

        [Fact]
        public void HtmlNotesAreConvertedToText()
        {
            var json = JsonUtil.ParseObject("{\"body\":{\"content\":\"<html><body><p>Buy &amp; bring</p><p>soon</p></body></html>\",\"contentType\":\"html\"}}");
            var task = new TodoTask();
            GraphMapper.ApplyTask(task, json, DateTime.Now);
            Assert.Equal("Buy & bring\nsoon", task.Notes);
        }

        [Fact]
        public void TileShowsOverdueTasksFirstAndCountsThem()
        {
            var today = new DateTime(2026, 11, 20);
            var tasks = new List<TodoTask>
            {
                new TodoTask { Title = "Later", CreatedDateTime = today },
                new TodoTask { Title = "Late & urgent", DueDate = today.AddDays(-2) },
                new TodoTask { Title = "Done", Status = "completed", DueDate = today.AddDays(-1) }
            };

            var xml = TileContentBuilder.Build(tasks, today);
            Assert.Equal(1, TileContentBuilder.GetBadgeCount(tasks, today));
            Assert.Contains("1 due today", xml);
            Assert.True(xml.IndexOf("Late &amp; urgent", StringComparison.Ordinal) < xml.IndexOf("Later", StringComparison.Ordinal));
            Assert.DoesNotContain("Done", xml);
            Assert.Null(TileContentBuilder.Build(new List<TodoTask>(), today));
        }
    }
}
