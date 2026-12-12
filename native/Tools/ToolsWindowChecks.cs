using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace XiaoErduo
{
    internal sealed partial class ToolsWindow
    {
        // The caller supplies an empty, disposable directory. This never opens the real
        // notebook, runs a model, or accesses the Windows login settings.
        internal static void SelfTest(string emptyRoot)
        {
            if (!Directory.Exists(emptyRoot) || Directory.EnumerateFileSystemEntries(emptyRoot).Any())
                throw new InvalidOperationException("工具窗自测需要新建的空目录。");
            bool login = false;
            var local = new PetServices(emptyRoot);
            local.Behavior.pet = new PetBehaviorReport { mode="auto", activity="active", scene="focus", ready=true };
            local.Tick(DateTime.Now,0,false,false,3600);
            using (var w = new ToolsWindow(local, () => "自动陪伴    阅读\r\n当前有活动，正在安静陪伴。",
                () => login, on => login = on, true))
            {
                w.ShowInTaskbar = false;
                w.StartPosition = FormStartPosition.Manual;
                w.Location = new Point(-22000,-22000);
                w.Opacity = 0;
                w.Show();
                w.ShowTab(0);
                Action<bool,string> check = (ok,label) => {
                    if (!ok) throw new InvalidOperationException("工具窗检查失败 " + label + " " + w.feedback.Text);
                };
                Func<string,Control> find = name => Descendants(w.pages[w.current])
                    .First(c => c.AccessibleName == name || c is Button && c.Text == name);
                Action<string,string> add = (name,text) => {
                    ((TextBox)find(name)).Text = text;
                    Descendants(w.pages[0]).OfType<Button>().First(b=>b.AccessibleName == name).PerformClick();
                };
                check(w.book != null,"读取记事本");
                add("新增待办","整理今日工作记录");
                add("新增待办","核对周五的会议安排");
                add("新增工作记录","整理了新版本的测试清单，明天继续核对。");
                add("新增长期记忆","喜欢在上午安排专注时间。");
                ((CheckBox)find("模型感知")).Checked = true;
                check(w.book.tasks.Count == 2 && w.book.notes.Count == 1 && w.book.memories.Count == 1 &&
                    w.book.contextEnabled,"添加记录与模型感知");
                Descendants(w.pages[0]).OfType<CheckBox>().First(c => c.AccessibleName == "完成待办 整理今日工作记录").Checked = true;
                var task = w.book.tasks.First(t => !t.done);
                Exception dialogError = null;
                w.EditReminder(task, (dialog,when,time,confirm) => {
                    try
                    {
                        when.Value = DateTime.Today.AddDays(-1);
                        confirm.PerformClick();
                        check(dialog.DialogResult != DialogResult.OK, "拒绝已过期的提醒");
                        var due = DateTime.Now.AddMinutes(25);
                        when.Value = due;
                        time.Value = due;
                        using (var image = new Bitmap(dialog.Width,dialog.Height))
                        {
                            dialog.DrawToBitmap(image,new Rectangle(0,0,dialog.Width,dialog.Height));
                            image.Save(Path.Combine(emptyRoot,"reminder.png"),System.Drawing.Imaging.ImageFormat.Png);
                        }
                        confirm.PerformClick();
                    }
                    catch (Exception ex) { dialogError = ex; }
                    finally { if (dialog.DialogResult != DialogResult.OK) dialog.Close(); }
                });
                if (dialogError != null) throw dialogError;
                check(w.FindReminder(task.id) != null,"设置提醒");
                w.CapturePage(emptyRoot,"notebook",940,676);
                w.CapturePage(emptyRoot,"compact",404,554);
                var date = w.day;
                w.Draft.task = "保留草稿";
                w.ReadBook(DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
                check(w.book.tasks.Count == 0 && w.book.memories.Count == 1 && w.Draft.task == "", "分日与长期记忆");
                w.ReadBook(date);
                check(w.book.tasks.Count == 2 && w.Draft.task == "保留草稿","返回当天");
                w.ShowTab(1);
                ((TextBox)find("专注名称")).Text = "阅读与整理";
                ((Button)find("开始")).PerformClick();
                check(w.status.productivity.focus?.status == "running","开始专注");
                ((Button)find("暂停")).PerformClick();
                check(w.status.productivity.focus.status == "paused","暂停专注");
                w.CapturePage(emptyRoot,"focus",696,596);
                ((Button)find("继续")).PerformClick();
                check(w.status.productivity.focus.status == "running","继续专注");
                ((Button)find("取消专注")).PerformClick();
                check(w.status.productivity.focus.status == "cancelled","取消专注");
                ((Button)find("取消提醒")).PerformClick();
                check(w.FindReminder(task.id) == null,"取消提醒");
                w.ShowTab(2);
                ((Button)find("查看原因")).PerformClick();
                check(w.detailsOpen && w.reasonText.Text.Contains("自动陪伴"),"行为说明");
                ((CheckBox)find("开机自启")).Checked = true;
                ((CheckBox)find("工作时段提醒休息")).Checked = true;
                ((NumericUpDown)find("提醒间隔")).Value = 60;
                ((CheckBox)find("周二")).Checked = false;
                ((Button)find("添加时段")).PerformClick();
                check(w.draft.routine.periods.Count == 3 && w.dirty,"工作时段草稿");
                w.ShowTab(0);
                w.ShowTab(2);
                check(w.dirty && w.draft.breakReminder.afterMinutes == 60,"切换后保留草稿");
                w.saveButton.PerformClick();
                var p = local.Snapshot().preferences.value;
                check(login && !w.dirty && p.breakReminder.enabled && p.breakReminder.afterMinutes == 60 &&
                    !p.routine.workdays.Contains(2) && p.routine.periods.Count == 3,"保存设置");
                w.CapturePage(emptyRoot,"settings",700,726);
                w.CapturePage(emptyRoot,"settings-small",404,506);
                w.pages[2].AutoScrollPosition = new Point(0,10000);
                w.CapturePage(emptyRoot,"settings-break",404,640);
                ((CheckBox)find("桌宠置顶")).Checked = false;
                var external = local.Snapshot().preferences;
                external.value.quietNow = true;
                local.SetPreferences(external.value,external.revision);
                w.Reload();
                w.SaveSettings();
                var saved = local.Snapshot().preferences.value;
                check(w.dirty && !w.saveButton.Enabled && saved.quietNow && saved.alwaysOnTop,"刷新时避免以旧草稿覆盖新值");
                w.ShowTab(0);
                ((Button)find("删除工作记录")).PerformClick();
                ((Button)find("删除长期记忆")).PerformClick();
                check(w.book.notes.Count == 0 && w.book.memories.Count == 0,"删除记录");
                w.Close();
            }
        }

        private static IEnumerable<Control> Descendants(Control root)
        {
            foreach (Control child in root.Controls)
            {
                yield return child;
                foreach (var item in Descendants(child)) yield return item;
            }
        }

        private void CapturePage(string path, string name, int width, int height)
        {
            ClientSize = new Size(D(width),D(height));
            Reflow();
            Refresh();
            using (var image = new Bitmap(Width, Height))
            {
                DrawToBitmap(image,new Rectangle(0,0,Width,Height));
                image.Save(Path.Combine(path,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }
}
