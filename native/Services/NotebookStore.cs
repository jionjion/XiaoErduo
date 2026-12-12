using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using static XiaoErduo.StoreIO;

namespace XiaoErduo
{
    internal sealed class NotebookStore
    {
        private const string BadInput = "记事本请求无效，请检查日期、字段和文本长度。";
        private const string BadFile = "记事本文件缺失或格式有误，已保留原文件，请检查 Markdown。";
        private const string Missing = "未找到要修改的记录，请刷新后重试。";
        private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
        private const string MemoryTemplate = "# Companion Memory\n<!-- companion:memory:v1 -->\n\n## Settings\n<!-- companion:settings:start -->\ncontextEnabled: true\n<!-- companion:settings:end -->\n\n## Memories\n<!-- companion:memories:start -->\n<!-- companion:memories:end -->\n";
        private const string EscapeChars = @"[\x60\\*_{}\[\]()#+.!|~\-]";
        private readonly object gate = new object();
        private readonly string daily;
        public string Root { get; }

        public NotebookStore(string root)
        {
            Root = Path.GetFullPath(root);
            daily = Path.Combine(Root, "daily");
        }

        internal static string DateKey(string value)
        {
            DateTime parsed;
            Require(DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed), BadInput);
            return value;
        }

        internal static string Id(string id)
        {
            Require(id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,80}\z"), BadInput);
            return id;
        }

        internal static string Clean(string input, int max = 600, bool multiline = true, bool allowEmpty = false)
        {
            Require(input != null, BadInput);
            string value = input.Replace("\r\n", "\n").Replace('\r', '\n');
            Require(multiline || value.IndexOf('\n') < 0, BadInput);
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] == '\n' || value[i] == '\t') continue;
                var category = CharUnicodeInfo.GetUnicodeCategory(value, i);
                Require(category != UnicodeCategory.Control && category != UnicodeCategory.Format &&
                    category != UnicodeCategory.Surrogate && category != UnicodeCategory.LineSeparator &&
                    category != UnicodeCategory.ParagraphSeparator, BadInput);
                if (char.IsHighSurrogate(value[i])) i++;
            }
            value = value.Trim();
            Require(value.Length <= max && (allowEmpty || value.Length > 0), BadInput);
            return value;
        }

        private static string Encode(string value) => Regex.Replace(value.Replace("&", "&amp;")
            .Replace("<", "&lt;").Replace(">", "&gt;"), EscapeChars, m => "\\" + m.Value);
        private static string Decode(string value) => Regex.Replace(value, @"\\(" + EscapeChars + ")", "$1")
            .Replace("&gt;", ">").Replace("&lt;", "<").Replace("&amp;", "&");

        private static string Time(object input)
        {
            DateTime parsed;
            Require(DateTime.TryParseExact(input as string, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed));
            return (string)input;
        }

        private static string Entry(string kind, string text, string id, string created, string completed, string eol)
        {
            string meta = "{\"id\":\"" + id + "\",\"createdAt\":\"" + created + "\"" +
                (completed == null ? "" : ",\"completedAt\":\"" + completed + "\"") + "}";
            string[] lines = text.Split('\n');
            var output = new StringBuilder("- ");
            if (kind == "task") output.Append(completed == null ? "[ ] " : "[x] ");
            output.Append(Encode(lines[0])).Append(" <!-- companion:").Append(kind).Append(' ').Append(meta).Append(" -->").Append(eol);
            for (int i = 1; i < lines.Length; i++) output.Append("  | ").Append(Encode(lines[i])).Append(eol);
            return output.ToString();
        }

        // Offsets refer to the original UTF-16 string, including its BOM and original line endings.
        private sealed class Document
        {
            private readonly Dictionary<string, Tuple<int, int>> spans = new Dictionary<string, Tuple<int, int>>();
            private readonly Dictionary<string, int> ends = new Dictionary<string, int>();
            public readonly string raw;
            public readonly string eol;

            public Document(string content, string date, CompanionSnapshot result)
            {
                raw = content ?? (date == null ? MemoryTemplate : "# Companion - " + date +
                    "\n<!-- companion:daily:" + date + ":v1 -->\n\n## Tasks\n<!-- companion:tasks:start -->\n<!-- companion:tasks:end -->\n\n## Notes\n<!-- companion:notes:start -->\n<!-- companion:notes:end -->\n");
                eol = raw.Contains("\r\n") ? "\r\n" : "\n";
                try { Parse(date, result); }
                catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException || ex is FormatException || ex is OverflowException)
                {
                    throw new InvalidOperationException(BadFile, ex);
                }
            }

            public string Append(string kind, string entry) => raw.Insert(ends[kind], entry);

            public string Change(string key, string replacement)
            {
                Tuple<int, int> span;
                Require(spans.TryGetValue(key, out span), Missing);
                return raw.Remove(span.Item1, span.Item2 - span.Item1).Insert(span.Item1, replacement);
            }

            private void Parse(string date, CompanionSnapshot result)
            {
                Require(!Regex.IsMatch(raw, @"[\x00-\x08\x0b\x0c\x0e-\x1f\x7f-\x9f]|\r(?!\n)"));
                string[] names = date == null ? new[] { "settings", "memories" } : new[] { "tasks", "notes" };
                string signature = date == null ? "<!-- companion:memory:v1 -->" : "<!-- companion:daily:" + date + ":v1 -->";
                var ids = new HashSet<string>();
                int phase = -1, start = 0;
                var json = Json();
                while (start < raw.Length)
                {
                    int end = raw.IndexOf('\n', start);
                    end = end < 0 ? raw.Length : end + 1;
                    string line = raw.Substring(start, end - start).TrimEnd('\r', '\n');
                    string expected = phase < 0 ? signature : phase >= 4 ? null :
                        "<!-- companion:" + names[phase / 2] + (phase % 2 == 0 ? ":start -->" : ":end -->");
                    if (line == expected)
                    {
                        if (phase == 1 || phase == 3) ends[names[phase / 2]] = start;
                        phase++;
                    }
                    else if (phase != 1 && phase != 3)
                    {
                        Require(!line.Contains("<!-- companion:"));
                    }
                    else if (names[phase / 2] == "settings")
                    {
                        Require(!line.Contains("<!-- companion:"));
                        if (Regex.IsMatch(line, @"^\s*contextEnabled\b"))
                        {
                            Require(!spans.ContainsKey("setting") && (line == "contextEnabled: true" || line == "contextEnabled: false"));
                            result.contextEnabled = line == "contextEnabled: true";
                            spans["setting"] = Tuple.Create(start, end);
                        }
                    }
                    else if (line.StartsWith("- ", StringComparison.Ordinal))
                    {
                        string name = names[phase / 2];
                        bool task = name == "tasks";
                        string kind = task ? "task" : name == "notes" ? "note" : "memory";
                        var match = Regex.Match(line, (task ? @"^- \[([ xX])\] (.+)" : @"^- ()(.*)") +
                            " <!-- companion:" + kind + @" (\{.*\}) -->$");
                        Require(match.Success);
                        var meta = Fields(json.DeserializeObject(match.Groups[3].Value), "id createdAt", task ? "completedAt" : "");
                        string id = Id(meta["id"] as string);
                        Require(ids.Add(id));
                        string created = Time(meta["createdAt"]);
                        string body = Decode(match.Groups[2].Value);
                        if (task)
                        {
                            bool done = match.Groups[1].Value != " ";
                            string completed = meta.ContainsKey("completedAt") ? Time(meta["completedAt"]) : null;
                            result.tasks.Add(new CompanionTask { id = id, title = Clean(body, 160, false),
                                done = done, createdAt = created, completedAt = done ? completed : null });
                            Require(result.tasks.Count <= 100);
                        }
                        else
                        {
                            var text = new StringBuilder(body);
                            while (end + 4 <= raw.Length && string.CompareOrdinal(raw, end, "  | ", 0, 4) == 0)
                            {
                                int next = raw.IndexOf('\n', end);
                                next = next < 0 ? raw.Length : next + 1;
                                string extra = raw.Substring(end + 4, next - end - 4).TrimEnd('\r', '\n');
                                Require(!extra.Contains("<!-- companion:"));
                                text.Append('\n').Append(Decode(extra));
                                end = next;
                            }
                            var items = name == "notes" ? result.notes : result.memories;
                            items.Add(new CompanionNote { id = id, text = Clean(text.ToString()), createdAt = created });
                            Require(items.Count <= (name == "notes" ? 100 : 50));
                        }
                        spans[kind + "/" + id] = Tuple.Create(start, end);
                    }
                    else Require(!line.Contains("<!-- companion:") && !Regex.IsMatch(line, @"^  \|(?: |$)"));
                    start = end;
                }
                Require(phase == 4 && (date != null || spans.ContainsKey("setting")));
            }
        }

        public CompanionSnapshot Snapshot(string date = null) => Access(date, null, null);
        public CompanionSnapshot Mutate(CompanionMutation command, string date = null, string expectedRevision = null)
        {
            Require(command != null, BadInput);
            return Access(date, command, expectedRevision);
        }

        private CompanionSnapshot Access(string date, CompanionMutation command, string expectedRevision)
        {
            date = DateKey(date ?? DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            lock (gate) return Locked(Root, "companion", () => {
                EnsureDirectory(daily);
                string dayPath = Path.Combine(daily, date + ".md");
                string memoryPath = Path.Combine(Root, "memory.md");
                string day = Read(dayPath), memory = Read(memoryPath);
                if (memory == null)
                    Require(!Directory.EnumerateFiles(daily, "*.md").Any(f => Regex.IsMatch(Path.GetFileName(f), @"^\d{4}-\d\d-\d\d\.md$")), BadFile);
                var snapshot = new CompanionSnapshot { date = date, storagePath = Root, revision = Revision(date, day, memory) };
                Require(expectedRevision == null || expectedRevision == snapshot.revision, Conflict);
                var d = new Document(day, date, snapshot);
                var m = new Document(memory, null, snapshot);
                string nextDay = d.raw, nextMemory = m.raw;
                if (command != null)
                {
                    string stamp = DateTime.UtcNow.ToString(TimeFormat, CultureInfo.InvariantCulture);
                    string id = Guid.NewGuid().ToString();
                    switch (command.type)
                    {
                        case "task.add":
                            string title = Clean(command.title, 160, false);
                            if (snapshot.tasks.Any(t => t.title == title)) break;
                            Require(snapshot.tasks.Count < 100, Limit);
                            nextDay = d.Append("tasks", Entry("task", title, id, stamp, null, d.eol));
                            break;
                        case "task.setDone":
                            var task = snapshot.tasks.Find(t => t.id == command.id);
                            Require(task != null, Missing);
                            if (task.done != command.done)
                                nextDay = d.Change("task/" + task.id, Entry("task", task.title, task.id, task.createdAt, command.done ? stamp : null, d.eol));
                            break;
                        case "task.remove": nextDay = d.Change("task/" + Id(command.id), ""); break;
                        case "note.remove": nextDay = d.Change("note/" + Id(command.id), ""); break;
                        case "memory.remove": nextMemory = m.Change("memory/" + Id(command.id), ""); break;
                        case "note.add":
                        case "memory.add":
                            bool persistent = command.type == "memory.add";
                            var list = persistent ? snapshot.memories : snapshot.notes;
                            string text = Clean(command.text);
                            if (list.Any(item => item.text == text)) break;
                            Require(list.Count < (persistent ? 50 : 100), Limit);
                            if (persistent) nextMemory = m.Append("memories", Entry("memory", text, id, stamp, null, m.eol));
                            else nextDay = d.Append("notes", Entry("note", text, id, stamp, null, d.eol));
                            break;
                        case "context.setEnabled":
                            if (snapshot.contextEnabled != command.enabled)
                                nextMemory = m.Change("setting", "contextEnabled: " + (command.enabled ? "true" : "false") + m.eol);
                            break;
                        default: throw new InvalidOperationException(BadInput);
                    }
                }
                if (day == nextDay && memory == nextMemory) return snapshot;
                var updated = new CompanionSnapshot { date = date, storagePath = Root, revision = Revision(date, nextDay, nextMemory) };
                new Document(nextDay, date, updated);
                new Document(nextMemory, null, updated);
                // Validate both documents first. Publish privacy settings before any daily file.
                if (memory != nextMemory) Write(memoryPath, nextMemory, memory, () => Read(dayPath) == day);
                if (day != nextDay) Write(dayPath, nextDay, day, () => Read(memoryPath) == nextMemory);
                return updated;
            });
        }

        private static string Revision(string date, string day, string memory) =>
            Hash("[" + Quote(date) + "," + Quote(day) + "," + Quote(memory) + "]");
    }
}
