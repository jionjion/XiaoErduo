using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static XiaoErduo.StoreIO;

namespace XiaoErduo
{
    internal sealed class ProductivityStore
    {
        private const string Invalid = "当前状态不支持此操作，请刷新后重试。";
        private const string Bad = "时间或专注内容无效，请检查后重试。";
        private const string Missing = "待办已完成或不存在，不能设置或稍后提醒。";
        private const long Minute = 60000L;
        private const int MaxItems = 200;
        private readonly string directory;
        private readonly string path;
        private readonly NotebookStore notebook;
        private bool seenFile;

        internal ProductivityStore(string root, NotebookStore source)
        {
            directory = root;
            path = Path.Combine(root, "productivity.json");
            notebook = source;
        }

        private static void Timestamp(long? value) => Require(value >= 0 && value <= 8640000000000000L);

        private static void Validate(ProductivitySnapshot doc)
        {
            Require(doc.reminders.Count <= MaxItems && doc.notices.Count <= MaxItems, Limit);
            var keys = new HashSet<string>();
            var tasks = new HashSet<string>();
            var ids = new HashSet<string>();
            var pending = new Dictionary<string, DesktopNotice>();
            foreach (var r in doc.reminders)
            {
                Require(keys.Add(NotebookStore.Id(r.id)) &&
                    tasks.Add(NotebookStore.DateKey(r.task.date) + "/" + NotebookStore.Id(r.task.id)));
                Require(r.status == "scheduled" || r.status == "pending" || r.status == "dismissed" || r.status == "cancelled");
                Require(NotebookStore.Clean(r.title, 160, false) == r.title);
                Timestamp(r.dueAt);
                Timestamp(r.createdAt);
            }
            foreach (var n in doc.notices)
            {
                Require(ids.Add(NotebookStore.Id(n.id)) && !keys.Contains(n.id));
                Require(n.status == "pending" || n.status == "dismissed");
                Require(NotebookStore.Clean(n.title, 160, false) == n.title);
                Timestamp(n.createdAt);
                if (n.deliveredAt != null) Timestamp(n.deliveredAt);
                if (n.kind == "task")
                {
                    Require(keys.Contains(n.reminderId));
                    if (n.status == "pending")
                    {
                        Require(!pending.ContainsKey(n.reminderId));
                        pending[n.reminderId] = n;
                    }
                }
                else Require(n.kind == "focus" && n.reminderId == null);
            }
            foreach (var r in doc.reminders)
            {
                DesktopNotice n;
                Require(pending.TryGetValue(r.id, out n) == (r.status == "pending") && (n == null || n.createdAt == r.dueAt));
            }
            var f = doc.focus;
            if (f == null) return;
            Require(!keys.Contains(NotebookStore.Id(f.id)) && NotebookStore.Clean(f.label, 80, false, true) == f.label);
            Require(f.durationMs >= Minute && f.durationMs <= 180 * Minute && f.durationMs % Minute == 0 &&
                f.remainingMs >= 0 && f.remainingMs <= f.durationMs);
            Timestamp(f.startedAt);
            var notice = doc.notices.Find(n => n.id == f.id);
            switch (f.status)
            {
                case "running":
                case "paused":
                    Require(f.remainingMs > 0 && notice == null && f.completedAt == null);
                    if (f.status == "running") Timestamp(f.deadline);
                    else Require(f.deadline == null);
                    break;
                case "completed":
                    Timestamp(f.completedAt);
                    Require(f.deadline == null && f.remainingMs == 0 && notice != null && notice.kind == "focus" &&
                        notice.status == "pending" && notice.createdAt == f.completedAt);
                    break;
                case "cancelled":
                    Require(f.deadline == null && f.completedAt == null &&
                        (notice == null || (notice.kind == "focus" && notice.status == "dismissed")));
                    break;
                default: throw new InvalidOperationException(Corrupt);
            }
        }

        private static ProductivitySnapshot Parse(string raw)
        {
            try
            {
                var json = Json();
                var root = Fields(json.DeserializeObject(raw), "version focus reminders notices");
                Require(Equals(root["version"], 1));
                if (root["focus"] != null)
                {
                    var f = Fields(root["focus"], "id label durationMs remainingMs deadline status startedAt", "completedAt");
                    Types(f, "id label status", "durationMs remainingMs startedAt");
                    if (f["deadline"] != null) Types(f, numbers: "deadline");
                    if (f.ContainsKey("completedAt")) Types(f, numbers: "completedAt");
                }
                foreach (object value in List(root["reminders"], MaxItems))
                {
                    var r = Fields(value, "id task title dueAt createdAt status");
                    Types(r, "id title status", "dueAt createdAt");
                    Types(Fields(r["task"], "id date"), "id date");
                }
                foreach (object value in List(root["notices"], MaxItems))
                {
                    var n = Fields(value, "id kind title createdAt deliveredAt status", "reminderId");
                    Types(n, "id kind title status", "createdAt");
                    if (n["deliveredAt"] != null) Types(n, numbers: "deliveredAt");
                    if (n.ContainsKey("reminderId")) Types(n, "reminderId");
                }
                root.Remove("version");
                var result = json.ConvertToType<ProductivitySnapshot>(root);
                Validate(result);
                return result;
            }
            catch (Exception ex) { throw new InvalidOperationException("专注或提醒格式有误，已保留原文件，请检查 productivity.json。", ex); }
        }

        private static string Serialize(ProductivitySnapshot doc)
        {
            // Keep absent optional properties absent. The original store rejects explicit
            // null for completedAt and reminderId while requiring null for deadline/deliveredAt.
            var json = Json();
            var obj = (Dictionary<string, object>)json.DeserializeObject(json.Serialize(new {
                version = 1, doc.focus, doc.reminders, doc.notices
            }));
            if (doc.focus != null && doc.focus.completedAt == null)
                ((Dictionary<string, object>)obj["focus"]).Remove("completedAt");
            foreach (Dictionary<string, object> n in (object[])obj["notices"])
                if (n["reminderId"] == null) n.Remove("reminderId");
            return json.Serialize(obj) + "\n";
        }

        private static void Compact(ProductivitySnapshot doc)
        {
            while (doc.notices.Count > MaxItems)
            {
                int index = doc.notices.FindIndex(n => n.status == "dismissed");
                Require(index >= 0, Limit);
                doc.notices.RemoveAt(index);
            }
            while (doc.reminders.Count > MaxItems)
            {
                var r = doc.reminders.Find(t => (t.status == "dismissed" || t.status == "cancelled") &&
                    !doc.notices.Any(n => n.reminderId == t.id && n.status == "pending"));
                Require(r != null, Limit);
                doc.reminders.Remove(r);
                doc.notices.RemoveAll(n => n.reminderId == r.id);
            }
        }

        private static long Remaining(FocusSession f, long now) => f.status == "running" ?
            Math.Max(0, Math.Min(f.remainingMs, f.deadline.Value - now)) : f.remainingMs;

        private static void Complete(ProductivitySnapshot doc)
        {
            var f = doc.focus;
            f.completedAt = f.deadline;
            f.deadline = null;
            f.remainingMs = 0;
            f.status = "completed";
            doc.notices.Add(new DesktopNotice { id = f.id, kind = "focus", status = "pending",
                createdAt = f.completedAt.Value, title = f.label.Length > 0 ? "专注完成：" + f.label : "专注已完成" });
        }

        private static void Cancel(ProductivitySnapshot doc, TaskReminder r)
        {
            r.status = "cancelled";
            foreach (var n in doc.notices) if (n.reminderId == r.id) n.status = "dismissed";
        }

        private CompanionTask ReadTask(TaskReference reference, Dictionary<string, CompanionSnapshot> days)
        {
            Require(reference != null, Bad);
            string day = NotebookStore.DateKey(reference.date);
            NotebookStore.Id(reference.id);
            CompanionSnapshot snapshot;
            if (!days.TryGetValue(day, out snapshot)) days[day] = snapshot = notebook.Snapshot(day);
            return snapshot.tasks.Find(t => t.id == reference.id);
        }

        private bool Advance(ProductivitySnapshot doc, long now, Dictionary<string, CompanionSnapshot> days)
        {
            bool changed = false;
            if (doc.focus?.status == "running" && doc.focus.deadline <= now)
            {
                Complete(doc);
                changed = true;
            }
            foreach (var r in doc.reminders)
            {
                if (r.status != "scheduled" && r.status != "pending") continue;
                var task = ReadTask(r.task, days);
                if (task == null || task.done)
                {
                    Cancel(doc, r);
                    changed = true;
                }
                else if (r.status == "scheduled" && r.dueAt <= now)
                {
                    r.status = "pending";
                    r.title = task.title;
                    doc.notices.Add(new DesktopNotice { id = Guid.NewGuid().ToString(), kind = "task",
                        status = "pending", createdAt = r.dueAt, title = r.title, reminderId = r.id });
                    changed = true;
                }
            }
            return changed;
        }

        private void Apply(ProductivitySnapshot doc, ProductivityCommand command, long now, Dictionary<string, CompanionSnapshot> days)
        {
            var f = doc.focus;
            switch (command.type)
            {
                case "focus.start":
                    Require(f?.status != "running" && f?.status != "paused", Invalid);
                    Require(command.minutes >= 1 && command.minutes <= 180, Bad);
                    long duration = command.minutes * Minute;
                    doc.focus = new FocusSession { id = Guid.NewGuid().ToString(), label = NotebookStore.Clean(command.label ?? "", 80, false, true),
                        durationMs = duration, remainingMs = duration, startedAt = now, deadline = now + duration, status = "running" };
                    break;
                case "focus.pause":
                    Require(f?.status == "running", Invalid);
                    if (f.deadline <= now) Complete(doc);
                    else { f.remainingMs = Remaining(f, now); f.deadline = null; f.status = "paused"; }
                    break;
                case "focus.resume":
                    Require(f?.status == "paused", Invalid);
                    f.deadline = now + f.remainingMs;
                    f.status = "running";
                    break;
                case "focus.cancel":
                    Require(f != null, Invalid);
                    f.remainingMs = Remaining(f, now);
                    f.status = "cancelled";
                    f.deadline = null;
                    f.completedAt = null;
                    foreach (var n in doc.notices) if (n.id == f.id) n.status = "dismissed";
                    break;
                case "reminder.set":
                    Require(command.dueAt > now && command.dueAt - now <= 366 * 24 * 60 * Minute, Bad);
                    var task = ReadTask(command.task, days);
                    Require(task != null && !task.done, Missing);
                    var old = doc.reminders.Find(r => r.task.date == command.task.date && r.task.id == command.task.id);
                    if (old != null)
                    {
                        doc.reminders.Remove(old);
                        doc.notices.RemoveAll(n => n.reminderId == old.id);
                    }
                    doc.reminders.Add(new TaskReminder { id = Guid.NewGuid().ToString(),
                        task = new TaskReference { date = command.task.date, id = task.id }, title = task.title,
                        dueAt = command.dueAt, createdAt = now, status = "scheduled" });
                    break;
                case "reminder.cancel":
                    var reminder = doc.reminders.Find(r => r.id == command.id);
                    Require(reminder != null, Invalid);
                    Cancel(doc, reminder);
                    break;
                case "notice.dismiss":
                case "notice.snooze":
                    var notice = doc.notices.Find(n => n.id == command.id);
                    Require(notice != null, Invalid);
                    var parent = doc.reminders.Find(r => r.id == notice.reminderId);
                    if (command.type == "notice.dismiss")
                    {
                        if (notice.status == "dismissed") break;
                        if (parent != null) parent.status = "dismissed";
                        else if (f?.id == notice.id) doc.focus = null;
                    }
                    else
                    {
                        Require(parent != null && notice.status == "pending", Invalid);
                        Require(command.minutes >= 1 && command.minutes <= 120, Bad);
                        var current = ReadTask(parent.task, days);
                        Require(current != null && !current.done, Missing);
                        parent.status = "scheduled";
                        parent.dueAt = now + command.minutes * Minute;
                        parent.title = current.title;
                    }
                    notice.status = "dismissed";
                    break;
                default: throw new InvalidOperationException(Invalid);
            }
        }

        // One locked transaction per sample. A failed Markdown read aborts the whole change.
        // Reuse a date only within this transaction so manual edits are visible next time.
        internal ProductivitySnapshot Process(long now, bool advance, ProductivityCommand command = null,
            string expected = null, Action<DesktopNotice> claim = null)
        {
            return Locked(directory, "productivity", () => {
                string raw = Read(path);
                Require(raw != null || !seenFile);
                if (raw != null) seenFile = true;
                string revision = Hash(Quote(raw));
                if (command != null) Require(revision == expected, Conflict);
                var doc = raw == null ? new ProductivitySnapshot() : Parse(raw);
                var days = new Dictionary<string, CompanionSnapshot>();
                bool changed = raw == null;
                if (command != null) { Apply(doc, command, now, days); changed = true; }
                if (advance) changed |= Advance(doc, now, days);
                DesktopNotice selected = null;
                if (claim != null)
                {
                    selected = doc.notices.Find(n => n.status == "pending" && n.deliveredAt == null);
                    if (selected != null) { selected.deliveredAt = now; changed = true; }
                }
                if (changed)
                {
                    Compact(doc);
                    Validate(doc);
                    string next = Serialize(doc);
                    if (next != raw) Write(path, next, raw);
                    seenFile = true;
                    revision = Hash(Quote(next));
                }
                if (doc.focus != null) doc.focus.remainingMs = Remaining(doc.focus, now);
                doc.revision = revision;
                if (selected != null) claim(selected);
                return doc;
            });
        }
    }
}
