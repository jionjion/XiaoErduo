using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace XiaoErduo
{
    internal sealed partial class ToolsWindow
    {
        private bool dirty, detailsOpen, startupAvailable;
        private string settingsRevision, baseline;
        private DesktopPreferences draft;
        private Button saveButton;
        private Label reasonText, liveRoutine, liveBreak, detection;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();

        private void SettingsMessage()
        {
            if (draft == null) return;
            bool conflict = settingsRevision != status.preferences.revision;
            if (saveButton != null) saveButton.Enabled = dirty && !conflict;
            if (conflict) Message("设置已被修改，草稿已保留。请刷新并核对。",true);
            else if (!String.IsNullOrEmpty(status.runtimeError)) Message(status.runtimeError,true);
            else Message(dirty ? "有未保存的更改    Ctrl + S 保存" : "无未保存更改");
        }

        private void Edited()
        {
            dirty = baseline != json.Serialize(draft) || (startupExplicit && draft.launchAtLogin != actualStartup);
            SettingsMessage();
        }

        private void SaveSettings()
        {
            if (draft == null || !dirty || current != 2 || settingsRevision != status.preferences.revision) return;
            try
            {
                bool previous = status.preferences.value.launchAtLogin;
                services.SetPreferences(draft, settingsRevision);
                bool syncStart = startupAvailable && getStartup != null && setStartup != null &&
                    (previous != draft.launchAtLogin || startupExplicit);
                string failed = null;
                if (syncStart)
                {
                    try
                    {
                        setStartup(draft.launchAtLogin);
                        if (getStartup() != draft.launchAtLogin) failed = "系统的开机自启状态未更新。";
                    }
                    catch (Exception ex) { failed = "开机自启设置失败。 " + ex.Message; }
                }
                ReadStatus();
                BuildSettings();
                Message(failed ?? "设置已保存",failed != null);
            }
            catch (Exception ex) { Message(ex.Message,true); }
        }

        private bool startupExplicit;
        private bool actualStartup;
        private string startupError;
        private void BuildSettings()
        {
            var serialized = json.Serialize(status.preferences.value);
            draft = json.Deserialize<DesktopPreferences>(serialized);
            baseline = json.Serialize(draft);
            settingsRevision = status.preferences.revision;
            startupExplicit = false;
            startupAvailable = getStartup != null && setStartup != null;
            startupError = null;
            if (startupAvailable)
            {
                try { actualStartup = getStartup(); }
                catch (Exception ex) { startupError = ex.Message; startupAvailable = false; }
            }
            dirty = false;
            DrawSettings();
        }

        private CheckBox Toggle(string name, bool value, Action<bool> changed)
        {
            var c = new CheckBox { Text = name, Checked = value, AccessibleName = name, Cursor = Cursors.Hand };
            c.CheckedChanged += delegate { changed(c.Checked); Edited(); };
            return c;
        }

        private DateTimePicker TimeInput(string name, string time, Action<string> change)
        {
            var picker = new DateTimePicker { AccessibleName = name, ShowUpDown = true, Format = DateTimePickerFormat.Custom,
                CustomFormat = "HH:mm", Value = DateTime.ParseExact(time,"HH:mm",CultureInfo.InvariantCulture) };
            picker.ValueChanged += delegate { change(picker.Value.ToString("HH:mm",CultureInfo.InvariantCulture)); Edited(); };
            return picker;
        }

        private void UpdateReason()
        {
            if (current != 2 || status == null || liveRoutine == null || liveRoutine.IsDisposed) return;
            var r = status.routine;
            var b = status.breakReminder;
            var p = status.preferences.value;
            var quiet = status.quiet.active;
            var phase = r.phase == "work" ? "工作时段" : r.phase == "off-hours" ? "休息时段" : "作息未启用";
            var mode = status.behavior?.pet?.mode;
            string pauseReason = quiet ? state.Text : mode == "manual" ? "手动模式" : mode == "paused" ? "已暂停" : "";
            var breaks = !p.breakReminder.enabled ? "已关闭" : !String.IsNullOrEmpty(b.error) ? b.error :
                IsActive(status.productivity.focus) ? "专注期间暂停" : pauseReason.Length > 0 ? "暂停 · " + pauseReason :
                r.phase != "work" ? "等待工作时段" : b.reminder != null ? "休息提示待响应" : "工作时段生效";
            var greeting = !p.routine.bootGreeting && !p.routine.returnGreeting ? "问候已关闭" :
                pauseReason.Length > 0 ? "问候暂停 · " + pauseReason :
                r.greeting != null ? (r.greeting.kind == "boot" ? "开机问候待响应" : "返回问候待响应") : "暂无待响应问候";
            string old = liveRoutine.Text + liveBreak.Text + detection.Text + reasonText?.Text;
            liveRoutine.Text = r.error ?? ("当前为" + phase + "  ·  " + greeting);
            liveBreak.Text = "当前状态    " + breaks;
            detection.Text = status.fullscreenDetection == "available" ? "全屏检测可用" :
                status.fullscreenDetection == "checking" ? "正在检查全屏状态" : "全屏检测不可用";
            if (detailsOpen && reasonText != null)
            {
                var report = status.behavior?.pet;
                var modeText = mode == "manual" ? "手动" : mode == "paused" ? "暂停" : mode == "auto" ? "自动" : "等待桌宠";
                var activity = report?.activity == "active" ? "当前活跃" : report?.activity == "idle" ? "短暂空闲" :
                    report?.activity == "away" ? "已离开" : "等待活动采样";
                try { reasonText.Text = modeText + "  ·  " + activity + "  ·  " + state.Text + "\r\n" + (behavior?.Invoke() ?? "桌宠尚未就绪") +
                    "\r\n作息    " + phase + "\r\n问候    " + greeting + "\r\n休息提醒    " + breaks; }
                catch { reasonText.Text = "暂时无法读取桌宠行为。"; }
            }
            if (old != liveRoutine.Text + liveBreak.Text + detection.Text + reasonText?.Text) Reflow();
        }

        private void DrawSettings()
        {
            var page = NewPage();
            var p = draft;
            var r = p.routine;
            var b = p.breakReminder;
            var details = page.Content.Card();
            details.Row(40,TextLine("小耳朵的行为",Brown,heading),0,Btn(detailsOpen ? "收起原因" : "查看原因",
                () => { detailsOpen = !detailsOpen; DrawSettings(); }),101);
            reasonText = null;
            if (detailsOpen)
            {
                reasonText = TextLine("",Muted);
                details.Row(40,reasonText,0);
            }
            var q = page.Content.Card("陪伴与免打扰");
            var start = TimeInput("安静开始时间",p.quietStart,v => p.quietStart=v);
            var end = TimeInput("安静结束时间",p.quietEnd,v => p.quietEnd=v);
            start.Enabled = end.Enabled = p.quietEnabled;
            q.Row(36,Toggle("立即安静",p.quietNow,v => p.quietNow=v),130,
                Toggle("安静时段",p.quietEnabled,v => { p.quietEnabled=v; start.Enabled = end.Enabled = v; }),0);
            q.Row(40,start,92,TextLine("至",Muted),22,end,92);
            detection = TextLine("",Muted,small);
            q.Row(36,Toggle("全屏免打扰",p.quietFullscreen,v => p.quietFullscreen=v),130,detection,0);
            var levels = new[] { "low","normal","high" };
            var freq = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "主动频率" };
            freq.Items.AddRange(new object[] { "低","正常","高" });
            freq.SelectedIndex = Array.IndexOf(levels,p.interactionFrequency);
            freq.SelectedIndexChanged += delegate { p.interactionFrequency = levels[freq.SelectedIndex]; Edited(); };
            q.Row(42,TextLine("主动频率"),130,freq,122);
            var windows = page.Content.Card("窗口与启动");
            var launch = Toggle("开机自启",startupAvailable && !startupExplicit ? actualStartup : p.launchAtLogin,
                v => { p.launchAtLogin = v; startupExplicit = true; });
            launch.Enabled = startupAvailable;
            windows.Row(36,Toggle("桌宠置顶",p.alwaysOnTop,v => p.alwaysOnTop=v),130,launch,0);
            windows.Paragraph(!startupAvailable ? startupError ?? "当前运行方式不支持开机自启" :
                actualStartup ? "系统已开启开机自启" : "系统未开启开机自启");

            var routine = page.Content.Card("作息与问候");
            var related = new List<Control>();
            var enabled = Toggle("按作息陪伴",r.enabled,v => r.enabled = v);
            routine.Row(36,enabled,0);
            liveRoutine = TextLine("",Muted,small);
            routine.Row(28,liveRoutine,0);
            routine.Row(34,TextLine("工作日"),0);
            var days = Enumerable.Range(1,7).Select(i => {
                int weekday = i%7;
                var c = Toggle("周" + "日一二三四五六"[weekday],r.workdays.Contains(weekday),v => {
                    if (v) r.workdays.Add(weekday); else r.workdays.Remove(weekday);
                    r.workdays.Sort();
                });
                related.Add(c);
                return c;
            }).ToArray();
            routine.Row(34,days[0],67,days[1],67,days[2],67,days[3],67);
            routine.Row(34,days[4],67,days[5],67,days[6],67);
            var add = Btn("添加时段", () => {
                if (r.periods.Count >= 4) return;
                int from = (Int32.Parse(r.periods.Last().end.Substring(0,2))+1)%24;
                r.periods.Add(new WorkPeriod { start = from.ToString("00")+":00", end = ((from+1)%24).ToString("00")+":00" });
                Edited();
                DrawSettings();
            });
            if (r.periods.Count < 4) related.Add(add); else add.Enabled = false;
            routine.Row(44,TextLine("工作时段"),0,add,96);
            int number = 0;
            foreach (var period in r.periods)
            {
                var no = (++number).ToString();
                var rollover = TextLine("",Muted,small);
                Action mark = () => rollover.Text = String.CompareOrdinal(period.end,period.start) < 0 ? "次日" : "";
                mark();
                var begin = TimeInput("工作时段 " + no + " 开始时间",period.start,v => { period.start=v; mark(); });
                var finish = TimeInput("工作时段 " + no + " 结束时间",period.end,v => { period.end=v; mark(); });
                var remove = Btn("移除", () => {
                    if (r.periods.Count <= 1) return;
                    r.periods.Remove(period);
                    Edited();
                    DrawSettings();
                },false,"移除工作时段 " + no);
                related.Add(begin); related.Add(finish);
                if (r.periods.Count > 1) related.Add(remove); else remove.Enabled = false;
                routine.Row(42,begin,80,TextLine("至",Muted),18,finish,80,rollover,0,remove,60);
            }
            Action availability = () => { foreach (var c in related) c.Enabled = r.enabled; };
            enabled.CheckedChanged += delegate { availability(); };
            availability();
            routine.Paragraph("支持 1 至 4 个时段。跨午夜的时段计入开始当天。");
            var after = Number("返回问候间隔",1,120,r.returnAfterMinutes,v => { r.returnAfterMinutes=v; Edited(); });
            after.Enabled = r.returnGreeting;
            routine.Row(38,Toggle("开机问候",r.bootGreeting,v=>r.bootGreeting=v),130,
                Toggle("返回问候",r.returnGreeting,v=>{r.returnGreeting=v;after.Enabled=v;}),0);
            routine.Row(38,TextLine("离开多久后问候"),0,after,85,TextLine("分钟",Muted),45);
            var rest = page.Content.Card("休息提醒");
            var duration = Number("提醒间隔",10,180,b.afterMinutes,v => { b.afterMinutes=v; Edited(); });
            var reset = Number("离开多久重新计时",1,30,b.resetAfterMinutes,v => { b.resetAfterMinutes=v; Edited(); });
            duration.Enabled = reset.Enabled = b.enabled;
            rest.Row(38,Toggle("工作时段提醒休息",b.enabled,v => { b.enabled=v;duration.Enabled=reset.Enabled=v; }),0);
            liveBreak = TextLine("",Muted,small);
            rest.Row(28,liveBreak,0);
            rest.Row(40,TextLine("提醒间隔"),0,duration,85,TextLine("分钟",Muted),45);
            rest.Row(40,TextLine("离开多久重新计时"),0,reset,85,TextLine("分钟",Muted),45);
            Present(page);
            UpdateReason();
            SettingsMessage();
        }
    }
}
