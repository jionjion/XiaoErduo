using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace XiaoErduo
{
    internal static class ServicesTests
    {
        private static void Check(bool passed, string name)
        {
            if (!passed) throw new InvalidOperationException("Services: " + name);
        }

        private static void Reject(Action attempt, string name)
        {
            try { attempt(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Services accepted invalid " + name);
        }

        internal static void Run(string isolatedRoot)
        {
            string root = Path.Combine(isolatedRoot, "services-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Notes(Path.Combine(root, "docs"));
            Timers(Path.Combine(root, "timers"));
            Policies(Path.Combine(root, "policy"));
            Migration(Path.Combine(root, "migration"));
        }

        private static void Notes(string root)
        {
            var notebook = new PetServices(root).Notebook;
            string day = "2024-02-29";
            var s = notebook.Snapshot(day);
            string file = Path.Combine(notebook.Root, "daily", day + ".md");
            string memory = Path.Combine(notebook.Root, "memory.md");
            string original = File.ReadAllText(file);
            File.WriteAllText(file, ("开头\n" + original + "\n手写结尾\n").Replace("\n", "\r\n"), new UTF8Encoding(true));
            var add = new CompanionMutation { type = "task.add", title = @"A [&] <x> #1! \ 🐾" };
            Reject(() => notebook.Mutate(add, day, s.revision), "stale revision");
            Reject(() => notebook.Snapshot("2023-02-29"), "date");
            Reject(() => notebook.Snapshot("../notes"), "unsafe path");
            s = notebook.Mutate(add, day, notebook.Snapshot(day).revision);
            Check(s.tasks.Count == 1 && s.tasks[0].title == add.title, "Markdown escape round trip");
            s = notebook.Mutate(add, day, s.revision);
            string id = s.tasks.Single().id;
            s = notebook.Mutate(new CompanionMutation { type = "task.setDone", id = id, done = true }, day, s.revision);
            Check(s.tasks.Single().done && s.tasks[0].completedAt != null, "task done");
            s = notebook.Mutate(new CompanionMutation { type = "task.setDone", id = id }, day, s.revision);
            Check(!s.tasks.Single().done && s.tasks[0].completedAt == null && s.tasks[0].id == id, "task reopen");
            string note = "一\n\n<!-- companion:tasks:end -->\n第二行 ｜ ** <>&amp;";
            s = notebook.Mutate(new CompanionMutation { type = "note.add", text = note }, day, s.revision);
            Check(s.notes.Single().text == note, "preserve multiline");
            s = notebook.Mutate(new CompanionMutation { type = "memory.add", text = "长期记忆" }, day, s.revision);
            s = notebook.Mutate(new CompanionMutation { type = "context.setEnabled", enabled = false }, day, s.revision);
            var tomorrow = notebook.Snapshot("2024-03-01");
            Check(!tomorrow.contextEnabled && tomorrow.memories.Single().text == "长期记忆" && tomorrow.tasks.Count == 0, "shared memory privacy");
            s = notebook.Mutate(new CompanionMutation { type = "memory.remove", id = s.memories.Single().id }, day, s.revision);
            s = notebook.Mutate(new CompanionMutation { type = "note.remove", id = s.notes.Single().id }, day, s.revision);
            notebook.Mutate(new CompanionMutation { type = "task.remove", id = id }, day, s.revision);
            Check(File.ReadAllText(file) == ("开头\n" + original + "\n手写结尾\n").Replace("\n", "\r\n") &&
                File.ReadAllBytes(file)[0] == 0xef, "preserve bytes outside managed lines");
            string lease = Path.Combine(notebook.Root, ".companion.lock");
            File.WriteAllText(lease, "foreign");
            Reject(() => notebook.Snapshot(day), "lock");
            Check(File.ReadAllText(lease) == "foreign", "never remove stale lock");
            File.Delete(lease);
            File.Move(memory, memory + ".bak");
            Reject(() => notebook.Snapshot(day), "lost privacy setting");
            Check(!File.Exists(memory), "never infer consent on missing memory");
            File.Move(memory + ".bak", memory);
            File.AppendAllText(file, "<!-- companion:unknown -->");
            string before = File.ReadAllText(file);
            Reject(() => notebook.Mutate(add, day), "unknown marker");
            Check(File.ReadAllText(file) == before, "preserve corrupt file");
        }

        private static void Timers(string root)
        {
            var s = new PetServices(root);
            DateTime start = new DateTime(2026, 11, 9, 9, 30, 0);
            Func<int, DesktopSnapshot> tick = seconds => s.Tick(start.AddSeconds(seconds), 1, false, false, 5000 + seconds);
            var state = tick(0);
            string old = state.productivity.revision;
            state = s.Command(new ProductivityCommand { type = "focus.start", label = "准备", minutes = 1 }, old);
            Reject(() => s.Command(new ProductivityCommand { type = "focus.cancel" }, old), "stale command");
            tick(20);
            state = s.Command(new ProductivityCommand { type = "focus.pause" }, state.productivity.revision);
            s = new PetServices(root);
            state = tick(120);
            Check(state.productivity.focus.remainingMs == 40000 && state.productivity.focus.status == "paused", "persist pause");
            s.Command(new ProductivityCommand { type = "focus.resume" }, state.productivity.revision);
            state = tick(160);
            Check(state.productivity.focus.status == "completed" && state.productivity.notices.Single().kind == "focus", "focus due");
            s.Visible = false;
            Check(s.TakeNotice() == null, "hidden notice");
            s.Visible = true;
            var notice = s.TakeNotice();
            Check(notice != null && s.TakeNotice() == null, "claim once");
            s = new PetServices(root);
            state = tick(200);
            Check(s.TakeNotice() == null, "persist claim");
            state = s.Command(new ProductivityCommand { type = "notice.dismiss", id = notice.id }, state.productivity.revision);
            Check(state.productivity.focus == null, "focus dismissed");
            var book = s.Notebook.Mutate(new CompanionMutation { type = "task.add", title = "测试任务" }, "2026-11-09");
            var reference = new TaskReference { id = book.tasks.Single().id, date = book.date };
            state = s.Command(new ProductivityCommand { type = "reminder.set", task = reference,
                dueAt = new DateTimeOffset(start.AddSeconds(205)).ToUnixTimeMilliseconds() }, state.productivity.revision);
            Check(tick(204).productivity.reminders.Single().status == "scheduled", "task not yet due");
            tick(205);
            notice = s.TakeNotice();
            Check(notice?.kind == "task" && notice.title == "测试任务", "task notice");
            s.Command(new ProductivityCommand { type = "notice.snooze", id = notice.id, minutes = 1 }, s.Snapshot().productivity.revision);
            Check(tick(264).productivity.reminders.Single().status == "scheduled", "snooze");
            Check(tick(265).productivity.reminders.Single().status == "pending", "snooze due");
            s.Notebook.Mutate(new CompanionMutation { type = "task.setDone", id = reference.id, done = true }, book.date, book.revision);
            state = tick(266);
            Check(state.productivity.reminders.Single().status == "cancelled" && s.TakeNotice() == null, "completed task suppression");
            string file = Path.Combine(root, "desktop", "productivity.json");
            File.WriteAllText(file, "{\"version\":99}");
            Check(tick(267).runtimeError != null && s.Snapshot().quiet.active && File.ReadAllText(file) == "{\"version\":99}", "corrupt timer store");
        }

        private static void Policies(string root)
        {
            var s = new PetServices(root);
            var monday = new DateTime(2026, 11, 9, 9, 30, 0);
            Func<int, int, DesktopSnapshot> tick = (sec, idle) => s.Tick(monday.AddSeconds(sec), idle, false, false, 100 + sec);
            var state = tick(0, 0);
            Check(state.routine.phase == "work" && state.routine.greeting?.kind == "boot", "boot");
            Check(s.TakeGreeting(state.routine.greeting.id) != null && s.TakeGreeting(state.routine.greeting.id) == null, "single boot");
            s = new PetServices(root);
            state = tick(1, 0);
            Check(s.TakeGreeting(state.routine.greeting.id) == null, "persistent boot claim");
            state = tick(2, 181);
            state = tick(3, 0);
            Check(state.routine.greeting?.kind == "return" && s.TakeGreeting(state.routine.greeting.id) != null, "return");
            tick(4, 181);
            Check(tick(5, 0).routine.greeting == null, "return cooldown");
            var p = state.preferences.value;
            p.breakReminder.enabled = true;
            p.breakReminder.afterMinutes = 10;
            p.quietEnabled = true;
            string old = state.preferences.revision;
            state = s.SetPreferences(p, old);
            Reject(() => s.SetPreferences(p, old), "stale settings");
            Check(s.Tick(monday.AddSeconds(6), 0, null, false, 106).quiet.reason == "unavailable", "fullscreen unknown");
            Check(s.Tick(monday.AddSeconds(7), 0, true, false, 107).quiet.reason == "fullscreen", "fullscreen");
            Check(s.Tick(monday.AddSeconds(8), 0, false, true, 108).quiet.reason == "locked", "locked");
            for (int seconds = 10; seconds <= 610; seconds += 10) state = tick(seconds, 0);
            var id = state.breakReminder.reminder?.id;
            Check(id != null && s.TakeBreakReminder(id) != null && s.TakeBreakReminder(id) == null, "active break");
            Check(tick(1320, 0).breakReminder.reminder == null, "clock gap");
            Check(RoutinePolicy.Quiet(p, monday.Date.AddHours(23), false, false).reason == "schedule" &&
                RoutinePolicy.Quiet(p, monday.Date.AddHours(7), false, false).active &&
                !RoutinePolicy.Quiet(p, monday.Date.AddHours(8), false, false).active, "quiet overnight");
            p.routine.workdays = new List<int> { 1, 2 };
            p.routine.periods = new List<WorkPeriod> { new WorkPeriod { start = "22:00", end = "02:00" } };
            state = s.SetPreferences(p, state.preferences.revision);
            Check(RoutinePolicy.Phase(p.routine, monday.Date.AddHours(25)) == "work", "overnight work");
            p.routine.periods.Add(new WorkPeriod { start = "01:00", end = "03:00" });
            Reject(() => s.SetPreferences(p, state.preferences.revision), "overnight overlap");
            p.routine.periods.RemoveAt(1);
            p.quietNow = true;
            Check(s.SetPreferences(p, state.preferences.revision).quiet.reason == "manual", "manual quiet");
        }

        private static void Migration(string root)
        {
            var d = Path.Combine(root, "desktop");
            Directory.CreateDirectory(d);
            string target = Path.Combine(d, "preferences.json");
            string legacy = "{\"launchAtLogin\":false,\"alwaysOnTop\":true,\"interactionFrequency\":\"normal\",\"quietNow\":false,\"quietEnabled\":false,\"quietStart\":\"22:00\",\"quietEnd\":\"08:00\",\"quietFullscreen\":true}";
            File.WriteAllText(target, legacy);
            var s = new PetServices(root);
            var state = s.Snapshot();
            Check(state.runtimeError == null && state.preferences.value.routine.workdays.Count == 5 &&
                !state.preferences.value.breakReminder.enabled && File.ReadAllText(target) == legacy, "read-only preferences migration");
            string bad = legacy.Replace("false", "\"false\"");
            File.WriteAllText(target, bad);
            Check(s.Snapshot().runtimeError != null && File.ReadAllText(target) == bad, "preserve malformed preference");
        }
    }
}
