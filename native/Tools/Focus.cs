using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace XiaoErduo
{
    internal sealed partial class ToolsWindow
    {
        private Label clockLabel, clockState;
        private Button pause;
        private int focusMinutes = 25;
        private string focusName = "";

        private static string TimeText(long ms)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        }

        private static bool IsActive(FocusSession f)
        {
            return f != null && (f.status == "running" || f.status == "paused");
        }

        private bool SendCommand(ProductivityCommand command)
        {
            try
            {
                services.Command(command,status.productivity.revision);
                ReadStatus();
                if (current == 1) BuildFocus();
                else if (current == 0) RefreshTaskButtons();
                Message("已更新");
                return true;
            }
            catch (Exception ex) { Message(ex.Message + "   请刷新后核对。",true); return false; }
        }

        private void UpdateClock()
        {
            if (clockLabel == null || clockLabel.IsDisposed || status == null) return;
            var f = status.productivity.focus;
            var ms = IsActive(f) ? f.status == "running" && f.deadline.HasValue ?
                Math.Min(f.remainingMs, f.deadline.Value - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) : f.remainingMs :
                f == null ? focusMinutes * 60000L : 0;
            var seconds = (Math.Max(0,ms)+999)/1000;
            clockLabel.Text = (seconds/60).ToString("00") + ":" + (seconds%60).ToString("00");
            clockState.Text = f == null ? "未开始" : f.status == "paused" ? "已暂停" :
                f.status == "completed" ? "已完成" : f.status == "cancelled" ? "已取消" : seconds > 0 ? "专注中" : "等待确认";
            if (pause != null && !pause.IsDisposed) pause.Enabled = f.status == "paused" || seconds > 0;
        }

        private NumericUpDown Number(string label, int min, int max, int value, Action<int> change)
        {
            var box = new NumericUpDown { AccessibleName = label, Minimum = min, Maximum = max, Value = value,
                TextAlign = HorizontalAlignment.Center, Font = normal };
            box.ValueChanged += delegate { change((int)box.Value); };
            return box;
        }

        private void StartFocus()
        {
            SendCommand(new ProductivityCommand { type = "focus.start", minutes = focusMinutes, label = focusName.Trim() });
        }

        private void BuildFocus()
        {
            var page = NewPage();
            var p = status.productivity;
            var f = p.focus;
            var section = page.Content.Card("专注计时");
            clockLabel = TextLine("",Leaf,timerFace);
            clockLabel.AccessibleName = "剩余时间";
            clockState = TextLine("",Brown,heading);
            section.Row(72,clockLabel,172,clockState,0);
            pause = null;
            if (IsActive(f))
            {
                if (!String.IsNullOrWhiteSpace(f.label)) section.Row(38,TextLine(f.label),0);
                bool paused = f.status == "paused";
                pause = Btn(paused ? "继续" : "暂停", () => SendCommand(new ProductivityCommand { type = paused ? "focus.resume" : "focus.pause" }), true);
                section.Row(44,pause,90,Btn("取消专注", () => SendCommand(new ProductivityCommand { type = "focus.cancel" })),102);
            }
            else
            {
                var minutes = Number("专注分钟",1,180,focusMinutes,v => { focusMinutes = v; UpdateClock(); });
                section.Row(40,TextLine("专注名称",Muted),68,Input("专注名称",80,false,focusName,v => focusName=v,StartFocus),0);
                section.Row(44,TextLine("专注时长",Muted),68,minutes,74,TextLine("分钟",Muted),0,Btn("开始",StartFocus,true),82);
            }
            UpdateClock();

            var notices = p.notices.Where(n => n.status == "pending").OrderBy(n => n.createdAt).ToList();
            var due = page.Content.Card("已到期提醒     " + notices.Count);
            if (notices.Count == 0) due.Paragraph("暂无待处理提醒");
            foreach (var notice in notices)
            {
                due.Gap(6);
                due.Row(30,TextLine(notice.title),0);
                due.Paragraph((notice.kind == "focus" ? "专注" : "待办") + "  ·  " + TimeText(notice.createdAt) +
                    (notice.deliveredAt == null ? "  ·  未送达" : ""));
                var dismiss = Btn("关闭", () => SendCommand(new ProductivityCommand { type = "notice.dismiss", id = notice.id }));
                if (notice.kind == "task")
                {
                    Func<int,Button> later = m => Btn(m + " 分钟后",() => SendCommand(
                        new ProductivityCommand { type = "notice.snooze", id = notice.id, minutes = m }));
                    due.Row(42,dismiss,64,later(5),90,later(10),96);
                }
                else due.Row(42,dismiss,64);
            }
            var planned = p.reminders.Where(r => r.status == "scheduled" || r.status == "pending").OrderBy(r => r.dueAt).ToList();
            var todo = page.Content.Card("待办提醒计划     " + planned.Count);
            if (planned.Count == 0) todo.Paragraph("暂无待办提醒");
            foreach (var item in planned)
            {
                todo.Row(44,TextLine(item.title),0,Btn("取消提醒", () => SendCommand(
                    new ProductivityCommand { type = "reminder.cancel", id = item.id })),90);
                todo.Paragraph(TimeText(item.dueAt) + (item.status == "pending" ? "  ·  已到期" : "  ·  已计划") + "  ·  待办日期 " + item.task.date);
            }
            Present(page);
            Message("专注时长可设为 1 至 180 分钟");
        }
    }
}
