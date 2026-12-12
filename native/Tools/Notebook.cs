using System;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace XiaoErduo
{
    internal sealed partial class ToolsWindow
    {
        private sealed class DayDraft { internal string task = "", note = ""; }
        private readonly Dictionary<string, DayDraft> drafts = new Dictionary<string, DayDraft>();
        private readonly Dictionary<string, Button> taskButtons = new Dictionary<string, Button>();
        private string day = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        private CompanionSnapshot book;
        private string memoryDraft = "";
        private int taskLimit = 24, noteLimit = 24, memoryLimit = 24;

        private DayDraft Draft
        {
            get
            {
                if (!drafts.ContainsKey(day)) drafts.Add(day, new DayDraft());
                return drafts[day];
            }
        }

        private void ReadBook(string date)
        {
            try
            {
                var next = services.Notebook.Snapshot(date);
                var changed = day != date;
                if (changed) { taskLimit = 24; noteLimit = 24; }
                day = next.date;
                book = next;
                BuildNotebook(!changed);
                Message("待办按回车添加，记录和长期记忆按 Ctrl + Enter 添加");
            }
            catch (Exception ex)
            {
                if (pages[0] == null || book != null)
                {
                    book = null;
                    day = date;
                    BuildNotebook(false);
                }
                Message(ex.Message + "   请刷新后核对。", true);
            }
        }

        private bool Mutate(CompanionMutation mutation)
        {
            if (book == null) return false;
            try
            {
                book = services.Notebook.Mutate(mutation, day, book.revision);
                if (mutation.type == "task.add") Draft.task = "";
                if (mutation.type == "note.add") Draft.note = "";
                if (mutation.type == "memory.add") memoryDraft = "";
                BuildNotebook();
                Message("已保存到本机");
                return true;
            }
            catch (Exception ex)
            {
                // Keep the user's drafts and their old revision. Never retry an edit against
                // a file that was modified elsewhere without making the user review it.
                BuildNotebook();
                Message(ex.Message + "   请刷新后核对。", true);
                return false;
            }
        }

        private void AddEntry(string kind)
        {
            string text = (kind == "task" ? Draft.task : kind == "note" ? Draft.note : memoryDraft).Trim();
            if (text.Length == 0) { Message("请输入内容。", true); return; }
            var change = new CompanionMutation { type = kind + ".add" };
            if (kind == "task") change.title = text;
            else change.text = text;
            Mutate(change);
        }

        private Button DeleteEntry(string type, string id, string title)
        {
            var b = Btn("删除", () => {
                if (!testing && MessageBox.Show(this, "删除这条" + title + "？", "小耳朵", MessageBoxButtons.OKCancel,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
                Mutate(new CompanionMutation { type = type + ".remove", id = id });
            }, false, "删除" + title);
            b.ForeColor = Alert;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(254,239,232);
            return b;
        }

        private void OpenFolder()
        {
            try
            {
                var path = services.Notebook.Root;
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch { Message("无法打开记事本目录，请检查访问权限。", true); }
        }

        private void BuildNotebook(bool keepScroll = true)
        {
            var page = NewPage(keepScroll);
            taskButtons.Clear();
            var body = page.Content;
            var date = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd",
                AccessibleName = "记事日期", Value = DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture) };
            date.ValueChanged += delegate {
                var next = date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (next == day) return;
                // Do not destroy the native calendar while its notification is being dispatched.
                BeginInvoke(new Action(() => {
                    if (!date.IsDisposed && current == 0 && next != day) ReadBook(next);
                }));
            };
            body.Row(36,date,141,Btn("今天", () => ReadBook(DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))),58,
                TextLine("", Muted),0,Btn("打开目录",OpenFolder,false,"打开记事本文件夹"),91);
            if (book == null) { body.Paragraph("没有读到这一天的内容，请检查记事本文件后刷新。"); Present(page); return; }
            var context = new CheckBox { Text = "模型感知", AccessibleName = "模型感知", Checked = book.contextEnabled };
            context.CheckedChanged += delegate {
                Mutate(new CompanionMutation { type = "context.setEnabled", enabled = context.Checked });
            };
            body.Row(40,context,99,TextLine("开启后，记事本摘要将发送给当前模型服务商。",Muted,small),0);
            body.Gap(6);
            body.Columns(left => {
                var tasks = left.Card("待办     " + book.tasks.Count(t => t.done) + " / " + book.tasks.Count);
                AddEditor(tasks,"task","新增待办",Draft.task,v => Draft.task = v);
                if (book.tasks.Count == 0) tasks.Paragraph("当天暂无待办");
                foreach (var task in book.tasks.Take(taskLimit))
                {
                    var toggle = new CheckBox { Checked = task.done, AccessibleName = "完成待办 " + task.title };
                    toggle.CheckedChanged += delegate {
                        Mutate(new CompanionMutation { type = "task.setDone", id = task.id, done = toggle.Checked });
                    };
                    var description = TextLine(task.title, task.done ? Muted : Ink, task.done ? strike : normal);
                    description.Cursor = Cursors.Hand;
                    description.Click += delegate { toggle.Checked = !toggle.Checked; };
                    var remind = Btn("提醒", () => EditReminder(task),false,"设置待办提醒");
                    remind.Enabled = !task.done;
                    taskButtons.Add(task.id,remind);
                    tasks.Row(42,toggle,18,description,0,remind,66,DeleteEntry("task",task.id,"待办"),49);
                }
                if (book.tasks.Count > taskLimit) tasks.Row(42,Btn("显示更多待办", () => { taskLimit += 24; BuildNotebook(); }),0);
                AddNotes(left.Card("工作记录     " + book.notes.Count),false);
            }, right => AddNotes(right.Card("长期记忆     " + book.memories.Count,"跨日期保留"),true));
            RefreshTaskButtons();
            Present(page);
        }

        private void AddEditor(Stack section, string kind, string name, string value, Action<string> update)
        {
            var button = Btn("添加", () => AddEntry(kind), true, name);
            button.Enabled = !string.IsNullOrWhiteSpace(value);
            var box = Input(name, kind == "task" ? 160 : 600, kind != "task", value,
                v => { update(v); button.Enabled = !string.IsNullOrWhiteSpace(v); }, () => AddEntry(kind));
            section.Row(kind == "task" ? 46 : 70,box,0,button,68);
        }

        private void AddNotes(Stack section, bool global)
        {
            var notes = global ? book.memories : book.notes;
            var title = global ? "长期记忆" : "工作记录";
            var type = global ? "memory" : "note";
            var limit = global ? memoryLimit : noteLimit;
            AddEditor(section,type,"新增" + title,global ? memoryDraft : Draft.note,
                value => { if (global) memoryDraft = value; else Draft.note = value; });
            if (notes.Count == 0) section.Paragraph(global ? "暂无长期记忆" : "当天暂无工作记录");
            foreach (var n in notes.Take(limit)) section.Row(42,TextLine(n.text),0,DeleteEntry(type,n.id,title),49);
            if (notes.Count > limit) section.Row(42,Btn("显示更多" + title,() => {
                if (global) memoryLimit += 24; else noteLimit += 24;
                BuildNotebook();
            }),0);
        }

        private TaskReminder FindReminder(string id)
        {
            return status.productivity.reminders.FirstOrDefault(r => r.task.date == day && r.task.id == id &&
                (r.status == "scheduled" || r.status == "pending"));
        }

        private void RefreshTaskButtons()
        {
            foreach (var pair in taskButtons)
            {
                var r = FindReminder(pair.Key);
                var b = pair.Value;
                b.Text = r == null ? "提醒" : r.status == "pending" ? "已到期" : "已设";
                b.BackColor = r == null ? Color.White : Tint;
                b.ForeColor = r == null ? Muted : Leaf;
                tips.SetToolTip(b,!b.Enabled ? "已完成待办不可设置提醒" : r == null ? "设置待办提醒" : "修改提醒  " + TimeText(r.dueAt));
            }
        }

        private void EditReminder(CompanionTask task, Action<Form, DateTimePicker, DateTimePicker, Button> exercise = null)
        {
            var currentReminder = FindReminder(task.id);
            var now = DateTimeOffset.Now;
            var due = currentReminder != null && currentReminder.dueAt > now.ToUnixTimeMilliseconds()
                ? DateTimeOffset.FromUnixTimeMilliseconds(currentReminder.dueAt).LocalDateTime : DateTime.Now.AddMinutes(10);
            var revision = status.productivity.revision;
            var taskDate = day;
            using (var dialog = new Form {
                Text = "待办提醒", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, BackColor = Paper, Font = normal,
                AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(D(388),D(250)) })
            {
                var content = new Stack(this,dialog);
                content.Row(32,TextLine("待办日期    " + taskDate,Brown,heading),0);
                var name = TextLine(task.title);
                name.AutoEllipsis = true;
                name.SetBounds(D(16),D(48),D(356),D(46));
                dialog.Controls.Add(name);
                content.Gap(52);
                var when = new DateTimePicker { Value = due, AccessibleName = "提醒日期", Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd" };
                var time = new DateTimePicker { Value = due, AccessibleName = "提醒时间", Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true };
                content.Row(38,TextLine("提醒时间"),0,when,146,time,91);
                var error = TextLine("",Alert,small);
                when.ValueChanged += delegate { error.Text = ""; };
                time.ValueChanged += delegate { error.Text = ""; };
                content.Row(42,error,0);
                var dismiss = Btn("取消",dialog.Close);
                var confirm = Btn("确认设置", () => {
                    var dateTime = DateTime.SpecifyKind(when.Value.Date.AddHours(time.Value.Hour).AddMinutes(time.Value.Minute), DateTimeKind.Unspecified);
                    if (TimeZoneInfo.Local.IsInvalidTime(dateTime) || dateTime <= DateTime.Now)
                    { error.Text = "请选择未来的有效日期和时间。"; return; }
                    try
                    {
                        var cmd = new ProductivityCommand { type = "reminder.set", dueAt = new DateTimeOffset(dateTime).ToUnixTimeMilliseconds(),
                            task = new TaskReference { date = taskDate, id = task.id } };
                        services.Command(cmd,revision);
                        dialog.DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex) { error.Text = ex.Message; }
                },true);
                content.Row(42,TextLine(""),0,dismiss,74,confirm,105);
                content.Place(D(16),D(16),D(356));
                dialog.AcceptButton = confirm;
                dialog.CancelButton = dismiss;
                if (testing && exercise != null)
                {
                    dialog.Opacity = 0;
                    dialog.StartPosition = FormStartPosition.Manual;
                    dialog.Location = Location;
                    dialog.Shown += delegate { exercise(dialog,when,time,confirm); };
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    try { ReadStatus(); RefreshTaskButtons(); Message("待办提醒已设置"); }
                    catch (Exception ex) { Message(ex.Message,true); }
                }
            }
        }
    }
}
