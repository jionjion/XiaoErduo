using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace XiaoErduo
{
    internal sealed partial class PetApplication : ApplicationContext
    {
        private readonly string root;
        private readonly bool isolated;
        private readonly PetServices services;
        private readonly PetWindow pet = new PetWindow();
        private readonly DesktopProbe probe = new DesktopProbe();
        private readonly Speech speech = new Speech();
        private readonly Behavior behavior;
        private readonly Model model;
        private readonly Timer pulse = new Timer { Interval = 160 };
        private readonly NotifyIcon tray;
        private readonly Icon icon;
        private readonly Shortcut shortcut;
        private readonly PetMenu menu;
        private ToolsWindow tools;
        private DesktopSnapshot snapshot;
        private bool exiting, modal, inMenu, tickBusy, manualRequest, hover;
        private string pressRegion, clickRegion, draft = "", serviceError;
        private bool dragging;
        private Point pressPoint, initialLocation;
        private readonly Touch touch = new Touch();
        private long nextSample, nextRequest, nextNotice, clickAt, activity;
        private Task<Decision> pending;
        private DesktopNotice heldNotice;
        private bool Interacting => modal || inMenu || pressRegion != null || clickRegion != null || manualRequest;
        private bool Quiet => snapshot == null || snapshot.quiet.active || serviceError != null;
        private bool CanNotify =>
            !exiting && pet.Visible && !Quiet && !Interacting && pet.ActiveAction == null && !speech.Visible;

        internal PetApplication(string dataRoot, bool testing)
        {
            root = dataRoot;
            isolated = testing;
            StoreIO.EnsureDirectory(root);
            services = new PetServices(root);
            behavior = new Behavior(pet);
            model = new Model(
                isolated ? null
                         : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "model.local.json"),
                () => services.Notebook.Snapshot());
            using (var stream = Catalog.Resource("app.ico")) using (var original = new Icon(stream)) icon =
                (Icon)original.Clone();
            pet.Icon = icon;
            DesktopFiles.Place(pet, root);
            menu = new PetMenu(behavior, Dispatch);
            menu.Opening += (s, e) =>
            {
                Activity();
                inMenu = true;
                model.Reload();
                menu.RefreshState(pet.Visible, snapshot?.preferences.value.quietNow == true, model.Status);
            };
            menu.Closed += (s, e) =>
            {
                inMenu = false;
                behavior.Hold();
            };
            tray = new NotifyIcon { Icon = icon, Text = "小耳朵", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) Reveal();
            };
            shortcut = new Shortcut(Toggle, !isolated);
            SystemEvents.SessionSwitch += Session;
            SystemEvents.PowerModeChanged += Power;
            SystemEvents.DisplaySettingsChanged += Display;
            pet.FormClosing += (s, e) =>
            {
                if (!exiting && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    HidePet();
                }
            };
            pet.FormClosed += (s, e) => ExitThread();
            BindPointer();
            pet.Show();
            pet.Location = DesktopFiles.Fit(pet.Location, pet.Size);
            Sample();
            nextRequest = Clock.Ms + Delay(model.Config?.startupDelayMs ?? 15000);
            pulse.Tick += (s, e) => Pulse();
            pulse.Start();
        }

        private void Power(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.StatusChange) probe.Suspended = e.Mode == PowerModes.Suspend;
            if (probe.Suspended) model.Cancel();
        }
        private void Session(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock)
            {
                probe.SessionLocked = true;
                model.Cancel();
            }
            if (e.Reason == SessionSwitchReason.SessionUnlock) probe.SessionLocked = false;
        }
        private void Display(object sender, EventArgs e)
        {
            if (!exiting && !pet.IsDisposed) pet.Location = DesktopFiles.Fit(pet.Location, pet.Size);
        }
        private void Activity()
        {
            activity++;
            clickRegion = null;
            behavior.Hold();
            behavior.CancelGreeting();
            if (pending != null && !manualRequest) model.Cancel();
        }
        private void BindPointer()
        {
            pet.MouseEnter += (s, e) =>
            {
                if (Quiet || Interacting || pet.ActiveAction != null || behavior.Scene == "sleepy") return;
                hover = true;
                behavior.Hold();
                behavior.SetState("happy", 2600);
            };
            pet.MouseLeave += (s, e) =>
            {
                if (hover && !manualRequest) behavior.SetState("idle");
                hover = false;
            };
            pet.MouseDown += (s, e) =>
            {
                hover = false;
                if (modal) return;
                if (e.Button == MouseButtons.Right)
                {
                    EndPress();
                    Activity();
                    return;
                }
                if (e.Button != MouseButtons.Left) return;
                Activity();
                pressRegion = Touch.Hit(e.Location, pet.ClientSize) ?? "edge";
                pressPoint = pet.PointToScreen(e.Location);
                initialLocation = pet.Location;
                pet.Capture = true;
                if (e.Clicks > 1)
                {
                    EndPress();
                    behavior.Play("jump", "interaction");
                    pet.BeginInvoke(new Action(Chat));
                }
            };
            pet.MouseMove += (s, e) =>
            {
                if (pressRegion == null) return;
                Point current = pet.PointToScreen(e.Location);
                int dx = current.X - pressPoint.X, dy = current.Y - pressPoint.Y;
                if (!dragging)
                {
                    if (Math.Sqrt((double)dx * dx + (double)dy * dy) < 6 * pet.Width / 260.0) return;
                    dragging = true;
                    touch.Reset();
                    speech.Hide();
                    pet.SetCarried(true);
                    behavior.Play("shy", "interaction");
                }
                pet.Location = new Point(initialLocation.X + dx, initialLocation.Y + dy);
            };
            pet.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Right && !modal)
                {
                    menu.Show(pet.PointToScreen(e.Location));
                    return;
                }
                if (e.Button != MouseButtons.Left || pressRegion == null) return;
                var part = pressRegion;
                bool wasDragging = dragging;
                EndPress();
                if (wasDragging)
                    behavior.Play("welcomeBow", "interaction");
                else if (part != "edge")
                {
                    clickRegion = part;
                    clickAt = Clock.Ms + Math.Min(500, SystemInformation.DoubleClickTime);
                }
            };
            pet.MouseCaptureChanged += (s, e) =>
            {
                if (pressRegion != null && !pet.Capture) EndPress();
            };
            pet.Deactivate += (s, e) =>
            {
                EndPress();
                clickRegion = null;
            };
        }

        private void EndPress()
        {
            if (pressRegion == null) return;
            pressRegion = null;
            if (dragging)
            {
                dragging = false;
                touch.Reset();
                pet.SetCarried(false);
                pet.Location = DesktopFiles.Fit(pet.Location, pet.Size);
                DesktopFiles.Save(pet, root);
            }
            pet.Capture = false;
        }
        private void HidePet()
        {
            if (modal) return;
            EndPress();
            Activity();
            speech.Hide();
            pet.Hide();
            services.Visible = false;
        }
        internal void Reveal()
        {
            if (exiting) return;
            if (!pet.Visible)
            {
                pet.Show();
                services.Visible = true;
                behavior.Hold(600);
                nextSample = 0;
            }
            pet.Location = DesktopFiles.Fit(pet.Location, pet.Size);
            pet.BringToFront();
        }
        private void Toggle()
        {
            if (pet.Visible)
                HidePet();
            else
                Reveal();
        }
        private void OpenTab(int index)
        {
            if (tools == null || tools.IsDisposed)
            {
                tools = new ToolsWindow(services, behavior.Describe,
                                        isolated ? null : (Func<bool>)DesktopFiles.GetStartup,
                                        isolated ? null : (Action<bool>)DesktopFiles.SetStartup);
                tools.Icon = icon;
                tools.FormClosed += (s, e) =>
                { tools = null; };
            }
            tools.ShowTab(index);
        }
        private void Dispatch(string command, string value)
        {
            if (exiting) return;
            Activity();
            switch (command)
            {
            case "quit":
                Quit();
                return;
            case "toggle":
                Toggle();
                return;
            case "tab":
                OpenTab(int.Parse(value));
                return;
            case "chat":
                Reveal();
                pet.BeginInvoke(new Action(Chat));
                return;
            case "quiet":
                try
                {
                    var pref = services.Snapshot().preferences;
                    pref.value.quietNow = !pref.value.quietNow;
                    services.SetPreferences(pref.value, pref.revision);
                    Sample();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "无法更改免打扰");
                }
                return;
            case "status":
                modal = true;
                try
                {
                    MessageBox.Show("模型　" + (model.Config?.model ?? "离线") + "\n状态　" + model.Status +
                                        "\n\n" + behavior.Describe() + "\n\n" +
                                        (snapshot?.runtimeError ?? serviceError ?? "") +
                                        "\n显隐快捷键　Ctrl + Shift + D" +
                                        (shortcut?.Enabled == false ? "（已被占用）" : "") + "\n数据位置　" + root,
                                    "小耳朵 · 运行状态", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                finally
                {
                    modal = false;
                }
                return;
            case "mode":
                behavior.SetMode(value);
                break;
            case "scene":
                Reveal();
                behavior.Select(value);
                break;
            case "action":
                Reveal();
                behavior.Select(Catalog.Action(value)?.scene, value);
                break;
            }
            nextRequest = Clock.Ms + Delay(model.Config?.pollIntervalMs ?? 300000);
        }

        private void Chat()
        {
            if (exiting || modal || manualRequest) return;
            Activity();
            modal = true;
            speech.Hide();
            try
            {
                using (var chat = new QuickChat(pet, draft))
                {
                    bool send = chat.ShowDialog(pet) == DialogResult.OK;
                    draft = chat.Value;
                    if (!send || draft.Length == 0) return;
                }
            }
            finally
            {
                modal = false;
            }
            string text = draft;
            draft = "";
            Request(text);
        }

        private void Confirm(Decision d)
        {
            if (d.Basis == null || d.suggestions.Count == 0) return;
            modal = true;
            var book = d.Basis;
            try
            {
                foreach (var suggestion in d.suggestions)
                {
                    string prompt;
                    switch (suggestion.type)
                    {
                    case "task.add":
                        prompt = "添加待办\n" + suggestion.title;
                        break;
                    case "note.add":
                        prompt = "添加工作记录\n" + suggestion.text;
                        break;
                    case "memory.add":
                        prompt = "保存为长期记忆\n" + suggestion.text;
                        break;
                    case "task.setDone":
                        var task = book.tasks.Find(t => t.id == suggestion.id);
                        if (task == null) continue;
                        prompt = (suggestion.done ? "标记为已完成\n" : "恢复为待办\n") + task.title;
                        break;
                    default:
                        continue;
                    }
                    var answer = MessageBox.Show(pet, prompt + "\n\n确认写入 " + book.date + " 的记事本吗？",
                                                 "小耳朵 · 确认建议", MessageBoxButtons.YesNoCancel,
                                                 MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                    if (answer == DialogResult.Cancel) break;
                    if (answer != DialogResult.Yes) continue;
                    book = services.Notebook.Mutate(suggestion, book.date, book.revision);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(pet, ex.Message, "记事本未能保存", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                modal = false;
            }
        }

        private long Delay(int ms) => behavior.Frequency == 1 ? ms : (long)Math.Max(60000, ms *behavior.Frequency);
        private async void Request(string text)
        {
            bool auto = text == null;
            if (exiting || manualRequest || (auto && pending != null)) return;
            long version = activity;
            if (!auto)
            {
                manualRequest = true;
                hover = false;
            }
            try
            {
                if (!auto)
                {
                    if (pending != null)
                    {
                        model.Cancel();
                        await pending;
                    }
                    if (exiting) return;
                    behavior.SetState("thinking");
                    speech.Say(pet, "正在想…");
                }
                Sample();
                if (probe.Locked || probe.Suspended || probe.SessionLocked)
                {
                    if (!auto)
                    {
                        draft = text;
                        behavior.SetState("idle");
                        speech.Hide();
                    }
                    return;
                }
                if (auto && (!CanNotify || !behavior.Automatic || !behavior.Ready || version != activity)) return;
                var request = model.Ask(text, behavior.Scene, pet.ActiveAction, probe.Context());
                pending = request;
                Decision d;
                try
                {
                    d = await request;
                }
                finally
                {
                    if (pending == request) pending = null;
                }
                if (exiting) return;
                Sample();
                if (probe.Locked || probe.Suspended || probe.SessionLocked)
                {
                    if (!auto)
                    {
                        draft = text;
                        behavior.SetState("idle");
                        speech.Hide();
                    }
                    return;
                }
                if (auto)
                {
                    if (!CanNotify || activity != version || !behavior.Automatic) return;
                }
                if (d == null)
                {
                    if (!auto)
                    {
                        behavior.SetState("error", 2600);
                        speech.Say(pet, model.Status);
                        draft = text;
                    }
                    return;
                }
                bool played = version == activity && !inMenu && !modal && pet.Visible &&
                              behavior.Apply(d, auto, model.Config.pollIntervalMs);
                if (!auto && !played) behavior.SetState("idle");
                if (!auto || played)
                {
                    speech.Say(pet, d.message);
                    if (!auto && pet.Visible) Confirm(d);
                }
            }
            catch (Exception)
            {
                if (!auto && !exiting)
                {
                    behavior.SetState("error", 2600);
                    draft = text;
                    speech.Say(pet, "暂时无法回复，请稍后重试。");
                }
            }
            finally
            {
                if (!auto) manualRequest = false;
                nextRequest = Clock.Ms + Delay(model.Config?.pollIntervalMs ?? 300000);
            }
        }
    }
}
