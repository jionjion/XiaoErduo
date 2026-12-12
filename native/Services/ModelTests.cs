using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace XiaoErduo
{
    // Every Model in this suite is constructed with this handler. It never forwards a request.
    internal static class ModelTests
    {
        private sealed class OfflineHandler : HttpMessageHandler
        {
            public int Calls;
            public string Body, Endpoint, Authorization;
            public Func<CancellationToken, Task<HttpResponseMessage>> Reply = token => Answer(Valid());
            public JsonObject Request => (JsonObject)StoreIO.Json().DeserializeObject(Body);
            public object[] Messages => (object[])Request["messages"];
            public JsonObject LastInput => (JsonObject)StoreIO.Json().DeserializeObject((string)((JsonObject)Messages.Last())["content"]);

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Calls++;
                Endpoint = request.RequestUri.AbsoluteUri;
                Authorization = request.Headers.Authorization?.ToString();
                Body = await request.Content.ReadAsStringAsync();
                Check(request.Method == HttpMethod.Post && request.Content.Headers.ContentType.MediaType == "application/json", "HTTP request");
                return await Reply(token);
            }
        }

        private static string Serialize(object value) => StoreIO.Json().Serialize(value);
        private static string Envelope(object value, string finish = "stop") =>
            Serialize(new { choices = new[] { new { finish_reason = finish, message = new { content = Serialize(value) } } } });
        private static string Valid(params object[] suggestions)
        {
            var action = Catalog.Actions[0];
            return Envelope(new { action = action.id, scene = action.scene, state = "happy", message = "陪你一会儿", suggestions });
        }
        private static Task<HttpResponseMessage> Answer(string content, int status = 200)
        {
            var reply = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
            if (status == 429) reply.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(1));
            return Task.FromResult(reply);
        }
        private static void Check(bool result, string name)
        {
            if (!result) throw new InvalidOperationException("Offline model check failed: " + name);
        }
        private static Task<Decision> Ask(Model model, string text = "你好") =>
            model.Ask(text, Catalog.Actions[0].scene, Catalog.Actions[0].id, new { locked = false, idleSeconds = 1 });

        private static void Config(string path, string provider = "auto", string url = "https://localhost.invalid/v1",
            string model = "fixture", string key = "offline-key", int quota = 60, int timeout = 4000)
        {
            File.WriteAllText(path, Serialize(new { provider, baseUrl = url, model, apiKey = key, timeoutMs = timeout,
                maxRequestsPerHour = quota, maxReplyCharacters = 160 }), new UTF8Encoding(false));
        }

        internal static void Run(string emptyRoot)
        {
            string directory = Path.Combine(emptyRoot, "offline-model-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "fixture.json");
            string[] keys = { "QINGRAIL_MODEL_BASE_URL", "QINGRAIL_MODEL_NAME", "QINGRAIL_MODEL_API_KEY" };
            string[] original = keys.Select(k => Environment.GetEnvironmentVariable(k, EnvironmentVariableTarget.Process)).ToArray();
            try
            {
                foreach (string key in keys) Environment.SetEnvironmentVariable(key, null, EnvironmentVariableTarget.Process);
                Task.Run(async () => {
                    await Protocols(path);
                    await InvalidResponses(path);
                    await Limits(path);
                    await Cancellations(path);
                    await Notebook(path, directory);
                }).GetAwaiter().GetResult();
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++)
                    Environment.SetEnvironmentVariable(keys[i], original[i], EnvironmentVariableTarget.Process);
            }
        }

        private static async Task Protocols(string path)
        {
            var mock = new OfflineHandler();
            Config(path, "auto", "https://dashscope.aliyuncs.com/compatible-mode/v1/", "qwen-fixture");
            using (var client = new Model(path, () => null, mock))
            {
                var first = await Ask(client);
                Check(first?.action == Catalog.Actions[0].id && first.state == "happy" && first.message == "陪你一会儿", "valid response");
                var aliyun = mock.Request;
                Check(mock.Endpoint == "https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions" &&
                    mock.Authorization == "Bearer offline-key" && !mock.Body.Contains("offline-key"), "endpoint and secret separation");
                Check(!(bool)aliyun["enable_thinking"] && !(bool)aliyun["preserve_thinking"] && !aliyun.ContainsKey("thinking") &&
                    !(bool)aliyun["stream"] && (string)((JsonObject)aliyun["response_format"])["type"] == "json_object", "Aliyun dialect");
                Check((string)mock.LastInput["kind"] == "conversation" && !(bool)((JsonObject)mock.LastInput["companion"])["available"], "unavailable notebook");
                Config(path, "auto", "https://api.deepseek.com", "deepseek-fixture");
                Check(await Ask(client) != null, "DeepSeek response");
                var deepseek = mock.Request;
                Check((string)((JsonObject)deepseek["thinking"])["type"] == "disabled" &&
                    !deepseek.ContainsKey("enable_thinking") && !deepseek.ContainsKey("preserve_thinking") &&
                    mock.Messages.Length == 3, "DeepSeek dialect, new identity clears history");
                Config(path, "openai-compatible", model: "qwen-fixture");
                Check(await Ask(client) != null, "compatible response");
                Check(!mock.Request.ContainsKey("thinking") && !mock.Request.ContainsKey("enable_thinking") &&
                    !mock.Request.ContainsKey("preserve_thinking"), "compatible dialect");
                for (int i = 0; i < 8; i++) Check(await Ask(client, "history-" + i) != null, "manual history");
                Check(mock.Messages.Length == 15 && !mock.Body.Contains("history-0"), "bounded history");
                int calls = mock.Calls;
                Check(await Ask(client, new string('a', 2001)) == null && await Ask(client, "  ") == null && mock.Calls == calls, "invalid input");
                Config(path, url: "http://localhost.invalid");
                Check(await Ask(client) == null && !client.Available && mock.Calls == calls, "reject HTTP");
                Config(path, key: "");
                Check(await Ask(client) == null && !client.Available && mock.Calls == calls, "missing key");
            }
        }

        private static async Task InvalidResponses(string path)
        {
            Config(path);
            var action = Catalog.Actions[0];
            var mock = new OfflineHandler();
            var book = new CompanionSnapshot { contextEnabled = true, date = "2026-01-02", revision = "one" };
            using (var client = new Model(path, () => book, mock))
            {
                string[] bad = {
                    "{", "{}", "{\"choices\":[]}", Envelope(new { }, "length"),
                    Envelope(new { action = "no-such-action", scene = action.scene, state = "idle", message = "x" }),
                    Envelope(new { action = action.id, scene = "no-such-scene", state = "idle", message = "x" }),
                    Envelope(new { action = action.id, scene = action.scene, state = "unknown", message = "x" }),
                    Envelope(new { action = action.id, scene = action.scene, state = "idle", message = new string('x',161) }),
                    Valid(new { type = "task.remove", id = "unknown" }),
                    Valid(new { type = "task.setDone", id = "unknown", done = true }),
                    Valid(new { type = "task.add", title = "a\nb" }),
                    Valid(new { type = "note.add", text = " ", extra = true }),
                    Valid(new { type = "memory.add", text = new string('x',601) }),
                    Valid(Enumerable.Range(0,6).Select(i => (object)new { type = "task.add", title = "a" + i }).ToArray()),
                    Valid() + new string(' ', 262145)
                };
                for (int i = 0; i < bad.Length; i++)
                {
                    string payload = bad[i];
                    mock.Reply = token => Answer(payload);
                    Check(await Ask(client) == null && !client.Busy && client.Error != null, "invalid response " + i);
                }
                mock.Reply = token => Answer(Valid());
                Check(await Ask(client) != null && client.Error == null, "recover after malformed response");
            }
        }

        private static async Task Limits(string path)
        {
            foreach (int status in new[] { 401, 403, 402, 429 })
            {
                Config(path);
                var mock = new OfflineHandler { Reply = token => Answer("private upstream message", status) };
                using (var client = new Model(path, () => null, mock))
                {
                    Check(await Ask(client) == null && !client.Error.Contains("private upstream message"), "status " + status);
                    Check(await Ask(client) == null && mock.Calls == 1, "suppress retry " + status);
                    Config(path, key: "new-offline-key");
                    mock.Reply = token => Answer(Valid());
                    Check(await Ask(client) != null && mock.Calls == 2, "configuration recovery " + status);
                }
            }
            Config(path, quota: 1);
            var quota = new OfflineHandler();
            using (var client = new Model(path, () => null, quota))
                Check(await Ask(client) != null && await Ask(client) == null && quota.Calls == 1, "hourly request quota");
        }

        private static async Task Cancellations(string path)
        {
            Config(path, timeout: 1000);
            bool cancelled = false;
            var mock = new OfflineHandler {
                Reply = async token => {
                    try { await Task.Delay(5000, token); }
                    catch (OperationCanceledException) { cancelled = true; throw; }
                    return await Answer(Valid());
                }
            };
            using (var client = new Model(path, () => null, mock))
            {
                var pending = Ask(client);
                Check(client.Busy && await Ask(client) == null && mock.Calls == 1, "only one active request");
                client.Cancel();
                Check(await pending == null && cancelled && !client.Busy, "explicit cancellation");
                cancelled = false;
                Check(await Ask(client) == null && cancelled && !client.Busy, "timeout cancelled transport");
                mock.Reply = token => { Config(path, model: "new-model"); return Answer(Valid()); };
                Check(await Ask(client) == null && !client.Busy, "discard after provider change");
            }
        }

        private static async Task Notebook(string path, string directory)
        {
            Config(path);
            const string day = "2026-01-02";
            var local = new NotebookStore(Path.Combine(directory, "mock-notebook"));
            var start = local.Mutate(new CompanionMutation { type = "task.add", title = "private-task" }, day);
            string id = start.tasks.Single().id;
            var book = local.Mutate(new CompanionMutation { type = "memory.add", text = "private-memory" }, day, start.revision);
            var mock = new OfflineHandler();
            var valid = Valid(new { type = "task.add", title = "待确认" }, new { type = "task.setDone", id, done = true },
                new { type = "note.add", text = "记录" }, new { type = "memory.add", text = "记忆" });
            mock.Reply = token => Answer(valid);
            using (var client = new Model(path, () => local.Snapshot(day), mock))
            {
                var automatic = await Ask(client, null);
                Check(automatic != null && automatic.suggestions.Count == 0 &&
                    (string)mock.LastInput["kind"] == "automatic_companion" && mock.Body.Contains("private-memory"), "automatic read only");
                var manual = await Ask(client, "private-chat");
                Check(manual?.suggestions.Count == 4 && manual.Basis.revision == book.revision &&
                    local.Snapshot(day).revision == book.revision && mock.Messages.Length == 3, "manual suggestions need confirmation");
                var saved = local.Mutate(manual.suggestions[0], day, manual.Basis.revision);
                Check(saved.tasks.Count == 2 && !saved.tasks.Any(t => t.done) && saved.notes.Count == 0, "one confirmed command only");
                book = local.Mutate(new CompanionMutation { type = "context.setEnabled", enabled = false }, day, saved.revision);
                mock.Reply = token => Answer(Valid());
                Check(await Ask(client) != null && !mock.Body.Contains("private-memory") && !mock.Body.Contains("private-task") &&
                    !mock.Body.Contains("private-chat") && mock.Messages.Length == 3 && !(bool)((JsonObject)mock.LastInput["companion"])["enabled"],
                    "disabled summary and stale history removed");
                mock.Reply = token => Answer(Valid(new { type = "task.setDone", id, done = true }));
                Check(await Ask(client) == null, "opt-out hides task IDs");
                book = local.Mutate(new CompanionMutation { type = "context.setEnabled", enabled = true }, day, book.revision);
                mock.Reply = token => {
                    local.Mutate(new CompanionMutation { type = "note.add", text = "在途变更" }, day, book.revision);
                    return Answer(valid);
                };
                Check(await Ask(client) == null && client.Error != null && local.Snapshot(day).tasks.Count == 2,
                    "discard after notebook edit");
                mock.Reply = token => {
                    local.Mutate(new CompanionMutation { type = "context.setEnabled", enabled = false }, day);
                    return Answer(valid);
                };
                Check(await Ask(client) == null, "discard after opt-out");
            }
            var large = new CompanionSnapshot { contextEnabled = true, date = day };
            for (int i = 0; i < 40; i++)
            {
                large.tasks.Add(new CompanionTask { id = "task-" + i, title = new string('<', 160) });
                large.notes.Add(new CompanionNote { id = "note-" + i, text = new string('文', 600) });
            }
            string summary = Serialize(Model.Summary(large));
            Check(summary.Length <= 9000 && !summary.Contains("task-19") && !summary.Contains("task-20"), "summary budget");
            var trimmed = new OfflineHandler { Reply = token => Answer(Valid(new { type = "task.setDone", id = "task-19", done = true })) };
            using (var client = new Model(path, () => large, trimmed))
            {
                Check(await Ask(client) == null, "discard task ID omitted from actual summary");
                trimmed.Reply = token => Answer(Valid(new { type = "task.setDone", id = "task-0", done = true }));
                Check((await Ask(client))?.suggestions.Single().id == "task-0", "allow task ID present in actual summary");
            }
        }
    }
}
