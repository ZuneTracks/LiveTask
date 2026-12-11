using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LiveTask.Core;
using LiveTask.Core.Graph;
using LiveTask.Core.Storage;
using Newtonsoft.Json.Linq;

namespace LiveTask.Core.Tests
{
    internal sealed class MemoryFileStore : IFileStore
    {
        public readonly Dictionary<string, string> Files = new Dictionary<string, string>();

        public Task<string> ReadTextAsync(string name)
        {
            string content;
            return Task.FromResult(Files.TryGetValue(name, out content) ? content : null);
        }

        public Task WriteTextAsync(string name, string content)
        {
            Files[name] = content;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string name)
        {
            Files.Remove(name);
            return Task.CompletedTask;
        }
    }

    internal sealed class StaticTokenProvider : ITokenProvider
    {
        public Task<string> GetAccessTokenAsync(bool forceRefresh)
        {
            return Task.FromResult("token");
        }
    }

    /// <summary>An in-memory stand-in for the Graph To Do API.</summary>
    internal sealed class FakeGraph : HttpMessageHandler
    {
        private int _nextId = 1;

        public readonly List<JObject> Lists = new List<JObject>();
        public readonly Dictionary<string, List<JObject>> Tasks = new Dictionary<string, List<JObject>>();
        public readonly List<string> Requests = new List<string>();

        public bool Offline { get; set; }

        /// <summary>Requests whose "METHOD path" starts with this prefix fail with the given status.</summary>
        public readonly Dictionary<string, int> Failures = new Dictionary<string, int>();

        public JObject AddList(string name, string wellknown = "none")
        {
            var list = new JObject { ["id"] = NextId("list"), ["displayName"] = name, ["wellknownListName"] = wellknown, ["isOwner"] = true, ["isShared"] = false };
            Lists.Add(list);
            Tasks[(string)list["id"]] = new List<JObject>();
            return list;
        }

        public JObject AddTask(string listId, string title)
        {
            var task = new JObject
            {
                ["id"] = NextId("task"),
                ["title"] = title,
                ["status"] = "notStarted",
                ["importance"] = "normal",
                ["isReminderOn"] = false,
                ["createdDateTime"] = "2026-11-01T10:00:00Z",
                ["body"] = new JObject { ["content"] = "", ["contentType"] = "text" },
                ["checklistItems"] = new JArray()
            };
            Tasks[listId].Add(task);
            return task;
        }

        public JObject FindTask(string title)
        {
            return Tasks.Values.SelectMany(t => t).FirstOrDefault(t => (string)t["title"] == title);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline)
            {
                throw new HttpRequestException("No connection");
            }

            var path = request.RequestUri.AbsolutePath.Substring("/v1.0/".Length);
            var key = request.Method.Method + " " + path;
            Requests.Add(key);

            foreach (var failure in Failures)
            {
                if (key.StartsWith(failure.Key, StringComparison.Ordinal))
                {
                    return Json((HttpStatusCode)failure.Value, new JObject { ["error"] = new JObject { ["code"] = "fail", ["message"] = "Simulated failure" } });
                }
            }

            var body = request.Content == null ? null : JsonUtil.ParseObject(await request.Content.ReadAsStringAsync());
            var segments = path.Split('/').Select(Uri.UnescapeDataString).ToArray();

            // me/todo/lists[/{list}[/tasks[/{task}[/checklistItems[/{item}]]]]]
            if (segments.Length == 3)
            {
                if (request.Method == HttpMethod.Get)
                {
                    return Json(HttpStatusCode.OK, new JObject { ["value"] = new JArray(Lists) });
                }

                var list = AddList((string)body["displayName"]);
                return Json(HttpStatusCode.Created, list);
            }

            var listJson = Lists.FirstOrDefault(l => (string)l["id"] == segments[3]);
            if (listJson == null)
            {
                return NotFound();
            }

            var listId = (string)listJson["id"];
            if (segments.Length == 4)
            {
                if (request.Method == HttpMethod.Delete)
                {
                    Lists.Remove(listJson);
                    Tasks.Remove(listId);
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }

                TaskPatch.Merge(listJson, body);
                return Json(HttpStatusCode.OK, listJson);
            }

            if (segments.Length == 5)
            {
                if (request.Method == HttpMethod.Get)
                {
                    return Json(HttpStatusCode.OK, new JObject { ["value"] = new JArray(Tasks[listId]) });
                }

                var created = AddTask(listId, (string)body["title"]);
                TaskPatch.Merge(created, body);
                return Json(HttpStatusCode.Created, created);
            }

            var task = Tasks[listId].FirstOrDefault(t => (string)t["id"] == segments[5]);
            if (task == null)
            {
                return NotFound();
            }

            if (segments.Length == 6)
            {
                if (request.Method == HttpMethod.Delete)
                {
                    Tasks[listId].Remove(task);
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }

                TaskPatch.Merge(task, body);
                return Json(HttpStatusCode.OK, task);
            }

            var items = (JArray)task["checklistItems"];
            if (segments.Length == 7)
            {
                var item = new JObject { ["id"] = NextId("item"), ["displayName"] = body["displayName"], ["isChecked"] = false };
                items.Add(item);
                return Json(HttpStatusCode.Created, item);
            }

            var existing = items.OfType<JObject>().FirstOrDefault(i => (string)i["id"] == segments[7]);
            if (existing == null)
            {
                return NotFound();
            }

            if (request.Method == HttpMethod.Delete)
            {
                existing.Remove();
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            TaskPatch.Merge(existing, body);
            return Json(HttpStatusCode.OK, existing);
        }

        private string NextId(string prefix)
        {
            // Real Graph ids are base64 and may contain characters that need escaping.
            return prefix + "+" + (_nextId++) + "=";
        }

        private static HttpResponseMessage NotFound()
        {
            return Json(HttpStatusCode.NotFound, new JObject { ["error"] = new JObject { ["code"] = "ErrorItemNotFound", ["message"] = "Not found" } });
        }

        private static HttpResponseMessage Json(HttpStatusCode status, JObject json)
        {
            return new HttpResponseMessage(status) { Content = new StringContent(json.ToString(), Encoding.UTF8, "application/json") };
        }
    }
}
