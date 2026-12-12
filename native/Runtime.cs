using System;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace XiaoErduo
{
    internal sealed partial class PetApplication
    {
        private void Sample()
        {
            probe.Sample(model.Config);
            try
            {
                services.Visible = pet.Visible;
                services.Behavior.pet = behavior.Report();
                var fresh = services.Tick(DateTime.Now, probe.Idle, probe.Fullscreen, probe.Locked, probe.Uptime);
                bool changed = snapshot == null || snapshot.preferences.revision != fresh.preferences.revision ||
                               snapshot.quiet.active != fresh.quiet.active ||
                               snapshot.routine.phase != fresh.routine.phase ||
                               snapshot.productivity.focus?.status != fresh.productivity.focus?.status;
                if (changed)
                {
                    behavior.CancelGreeting();
                    if (!manualRequest && pending != null)
                    {
                        activity++;
                        model.Cancel();
                    }
                    if (fresh.quiet.active && !manualRequest) speech.Hide();
                }
                snapshot = fresh;
                serviceError = null;
                bool top = fresh.preferences.value.alwaysOnTop &&
                           !(fresh.preferences.value.quietFullscreen && probe.Fullscreen == true);
                if (pet.TopMost != top) pet.TopMost = top;
                if (heldNotice != null &&
                    !fresh.productivity.notices.Any(n => n.id == heldNotice.id && n.status == "pending"))
                    heldNotice = null;
            }
            catch (Exception)
            {
                serviceError = "本地数据暂时不可用，已暂停主动提醒。";
            }
            nextSample = Clock.Ms + 1000;
            pet.SuspendDrawing(probe.Locked);
            pet.SetQuiet(Quiet);
            Configure();
        }
        private void Configure()
        {
            behavior.Configure(probe.Idle, snapshot?.routine.phase ?? "disabled",
                               snapshot?.preferences.value.interactionFrequency ?? "normal",
                               !pet.Visible || Quiet || Interacting);
        }
        private void AutomaticNotices()
        {
            if (!CanNotify) return;
            if (heldNotice == null && snapshot.routine.greeting == null &&
                snapshot.breakReminder.reminder == null &&
                !snapshot.productivity.notices.Any(n => n.status == "pending" && n.deliveredAt == null))
                return;
            Sample();
            if (!CanNotify) return;
            if (heldNotice == null &&
                snapshot.productivity.notices.Any(n => n.status == "pending" && n.deliveredAt == null))
                heldNotice = services.TakeNotice();
            if (heldNotice != null)
            {
                Sample();
                if (heldNotice == null || !CanNotify) return;
                var delivered = heldNotice;
                heldNotice = null;
                behavior.Play(delivered.kind == "focus" ? "breakReset" : "welcomeNotice", "notice");
                behavior.Hold(15000);
                speech.Say(pet, delivered.title);
                return;
            }
            if (!behavior.FreeToGreet ||
                snapshot.productivity.notices.Any(n => n.status == "pending" && n.deliveredAt == null))
                return;
            string revision = snapshot.preferences.revision;
            var greeting = snapshot.routine.greeting;
            if (greeting != null && snapshot.routine.error == null)
            {
                var item = services.TakeGreeting(greeting.id);
                Sample();
                if (item == null || !CanNotify || !behavior.FreeToGreet || Clock.Unix >= item.expiresAt ||
                    snapshot.preferences.revision != revision || snapshot.routine.error != null)
                    return;
                var setting = snapshot.preferences.value.routine;
                if (!(item.kind == "boot" ? setting.bootGreeting : setting.returnGreeting)) return;
                activity++;
                behavior.Greet();
                speech.Say(pet, item.message);
                return;
            }
            var reminder = snapshot.breakReminder.reminder;
            if (reminder == null || snapshot.breakReminder.error != null || snapshot.routine.phase != "work")
                return;
            var rest = services.TakeBreakReminder(reminder.id);
            Sample();
            if (rest == null || !CanNotify || !behavior.FreeToGreet || Clock.Unix >= rest.expiresAt ||
                snapshot.preferences.revision != revision || !snapshot.preferences.value.breakReminder.enabled ||
                probe.Idle >= 30 || snapshot.routine.phase != "work" || snapshot.breakReminder.error != null ||
                snapshot.productivity.focus?.status == "running" ||
                snapshot.productivity.focus?.status == "paused" ||
                snapshot.productivity.notices.Any(n => n.status == "pending" && n.deliveredAt == null))
                return;
            activity++;
            behavior.Play("breakStretch", "break", 400);
            speech.Say(pet, rest.message);
        }
        private void Pulse()
        {
            if (tickBusy || exiting) return;
            tickBusy = true;
            try
            {
                long now = Clock.Ms;
                speech.Step();
                if (now >= nextSample) Sample();
                if (clickRegion != null && now >= clickAt)
                {
                    string id = touch.Tap(clickRegion, now);
                    clickRegion = null;
                    behavior.Hold();
                    if (pet.ActiveAction != id) behavior.Play(id, "interaction");
                }
                Configure();
                if (now >= nextNotice && CanNotify)
                {
                    nextNotice = now + 3000;
                    try
                    {
                        AutomaticNotices();
                    }
                    catch (InvalidOperationException)
                    {
                        nextSample = 0;
                    }
                }
                behavior.Step();
                if (!isolated && now >= nextRequest && pending == null && behavior.Automatic && !probe.Locked)
                {
                    model.Reload();
                    nextRequest = now + Delay(model.Config?.pollIntervalMs ?? 300000);
                    if (CanNotify && model.Available && behavior.Ready) Request(null);
                }
            }
            finally
            {
                tickBusy = false;
            }
        }
        internal void Quit()
        {
            if (exiting) return;
            if (tools != null && !tools.IsDisposed)
            {
                tools.Close();
                if (tools != null && !tools.IsDisposed) return;
            }
            exiting = true;
            ExitThread();
        }
        private bool cleaned;
        protected override void Dispose(bool disposing)
        {
            if (disposing && !cleaned)
            {
                exiting = cleaned = true;
                pulse.Stop();
                pulse.Dispose();
                SystemEvents.SessionSwitch -= Session;
                SystemEvents.PowerModeChanged -= Power;
                SystemEvents.DisplaySettingsChanged -= Display;
                shortcut?.Dispose();
                tray.Visible = false;
                tray.Dispose();
                menu.Dispose();
                model.Dispose();
                if (!pet.IsDisposed) DesktopFiles.Save(pet, root);
                tools?.Dispose();
                speech.Dispose();
                pet.Dispose();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
