using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LiveTask.Core.Graph
{
    /// <summary>Thin client for the Microsoft Graph To Do API (v1.0).</summary>
    public sealed class GraphTodoClient
    {
        public const string BaseUrl = "https://graph.microsoft.com/v1.0/";

        private static readonly HttpMethod Patch = new HttpMethod("PATCH");

        private readonly HttpClient _http;
        private readonly ITokenProvider _tokens;

        public GraphTodoClient(HttpClient http, ITokenProvider tokens)
        {
            _http = http;
            _tokens = tokens;
        }

        public Task<JObject> GetMeAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(HttpMethod.Get, "me?$select=displayName,userPrincipalName,mail", null, cancellationToken);
        }

        public Task<IList<JObject>> GetListsAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return GetPagedAsync("me/todo/lists", cancellationToken);
        }

        /// <summary>
        /// Gets all tasks in a list with their steps. If the service rejects $expand, tasks are returned without a
        /// checklistItems property and callers should keep the steps they already have.
        /// </summary>
        public async Task<IList<JObject>> GetTasksAsync(string listId, CancellationToken cancellationToken = default(CancellationToken))
        {
            try
            {
                return await GetPagedAsync(ListPath(listId) + "/tasks?$expand=checklistItems", cancellationToken).ConfigureAwait(false);
            }
            catch (GraphException ex) when (ex.StatusCode == 400)
            {
                return await GetPagedAsync(ListPath(listId) + "/tasks", cancellationToken).ConfigureAwait(false);
            }
        }

        public Task<JObject> CreateListAsync(JObject list, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(HttpMethod.Post, "me/todo/lists", list, cancellationToken);
        }

        public Task<JObject> UpdateListAsync(string listId, JObject patch, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(Patch, ListPath(listId), patch, cancellationToken);
        }

        public Task DeleteListAsync(string listId, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(HttpMethod.Delete, ListPath(listId), null, cancellationToken);
        }

        public Task<JObject> CreateTaskAsync(string listId, JObject task, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(HttpMethod.Post, ListPath(listId) + "/tasks", task, cancellationToken);
        }

        public Task<JObject> UpdateTaskAsync(string listId, string taskId, JObject patch, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(Patch, TaskPath(listId, taskId), patch, cancellationToken);
        }

        public Task DeleteTaskAsync(string listId, string taskId, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(HttpMethod.Delete, TaskPath(listId, taskId), null, cancellationToken);
        }

        public Task<JObject> CreateChecklistItemAsync(string listId, string taskId, JObject item, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(HttpMethod.Post, TaskPath(listId, taskId) + "/checklistItems", item, cancellationToken);
        }

        public Task<JObject> UpdateChecklistItemAsync(string listId, string taskId, string itemId, JObject patch, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(Patch, ChecklistItemPath(listId, taskId, itemId), patch, cancellationToken);
        }

        public Task DeleteChecklistItemAsync(string listId, string taskId, string itemId, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAsync(HttpMethod.Delete, ChecklistItemPath(listId, taskId, itemId), null, cancellationToken);
        }

        private static string ListPath(string listId)
        {
            return "me/todo/lists/" + Uri.EscapeDataString(listId);
        }

        private static string TaskPath(string listId, string taskId)
        {
            return ListPath(listId) + "/tasks/" + Uri.EscapeDataString(taskId);
        }

        private static string ChecklistItemPath(string listId, string taskId, string itemId)
        {
            return TaskPath(listId, taskId) + "/checklistItems/" + Uri.EscapeDataString(itemId);
        }

        private async Task<IList<JObject>> GetPagedAsync(string url, CancellationToken cancellationToken)
        {
            var results = new List<JObject>();
            while (url != null)
            {
                var page = await SendAsync(HttpMethod.Get, url, null, cancellationToken).ConfigureAwait(false);
                var values = page?["value"] as JArray;
                if (values != null)
                {
                    foreach (var value in values)
                    {
                        var obj = value as JObject;
                        if (obj != null)
                        {
                            results.Add(obj);
                        }
                    }
                }

                url = JsonUtil.GetString(page, "@odata.nextLink");
            }

            return results;
        }

        private async Task<JObject> SendAsync(HttpMethod method, string url, JObject body, CancellationToken cancellationToken)
        {
            var absoluteUrl = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? url : BaseUrl + url;

            for (var attempt = 0; ; attempt++)
            {
                var token = await _tokens.GetAccessTokenAsync(attempt > 0).ConfigureAwait(false);
                using (var request = new HttpRequestMessage(method, absoluteUrl))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
                    if (body != null)
                    {
                        request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                    }

                    using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                    {
                        if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
                        {
                            continue;
                        }

                        var text = response.Content == null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode)
                        {
                            throw GraphException.FromResponse((int)response.StatusCode, text);
                        }

                        return JsonUtil.ParseObject(text);
                    }
                }
            }
        }
    }
}
