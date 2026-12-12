using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace XiaoErduo
{
    internal sealed class PetWindow : Form
    {
        private const int WindowDip = 260;
        private readonly Timer ticker = new Timer { Interval = 50 };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly Func<double> elapsedSeconds;
        private readonly Random random = new Random();
        private int pixels;
        private LayeredSurface surface;
        private PetArt art;
        private string state = "idle", scene;
        private bool carried, quiet, disposed, suspended;
        private double pointer, sleepStart;
        private SceneActionDefinition action;
        private double actionStart, actionDuration;
        private ScenePose? previousAction, lastVisible;
        private double blendStart, restStart;
        private PetMotion.BasePose correction;
        private PetMotion.Fidget? fidget, lastFidget;
        private double fidgetStart, nextFidget;

        public string ActiveAction { get; private set; }
        public event Action<string> ActionChanged;
        internal int CachedPropCount { get { return art == null ? 0 : art.PropCount; } }

        private double Now { get { return elapsedSeconds(); } }
        private bool Calm { get { return Catalog.Scene(action?.scene ?? scene)?.quiet == true; } }

        public PetWindow() : this(null) { }

        internal PetWindow(Func<double> seconds)
        {
            elapsedSeconds = seconds ?? (() => clock.Elapsed.TotalSeconds);
            Text = "小耳朵";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) SetDpi((int)Math.Round(g.DpiX));
            ticker.Tick += Tick;
            ScheduleIdle(Now);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x80000 | 0x80; // WS_EX_LAYERED | WS_EX_TOOLWINDOW
                return p;
            }
        }

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);

        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenRect { public int Left, Top, Right, Bottom; }

        private void SetDpi(int dpi)
        {
            int edge = Math.Max(1, (int)Math.Round(WindowDip * (dpi > 0 ? dpi : 96) / 96.0));
            if (edge == pixels) return;
            pixels = edge;
            ReleaseGraphics();
            ClientSize = new Size(edge, edge);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { SetDpi((int)GetDpiForWindow(Handle)); }
            catch (EntryPointNotFoundException) { } // Older Windows uses the system DPI.
            if (Visible && !disposed) StartDrawing();
        }

        protected override void WndProc(ref Message m)
        {
            const int DpiChangedMessage = 0x02E0;
            if (m.Msg == DpiChangedMessage && m.LParam != IntPtr.Zero && !disposed)
            {
                var bounds = (ScreenRect)Marshal.PtrToStructure(m.LParam, typeof(ScreenRect));
                SetDpi((int)(m.WParam.ToInt64() & 0xffff));
                Location = new Point(bounds.Left, bounds.Top);
                if (Visible) Render();
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            pointer = Math.Max(-1, Math.Min(1, 2.0 * e.X / pixels - 1));
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            pointer = 0;
            base.OnMouseLeave(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (disposed) return;
            if (Visible && IsHandleCreated) StartDrawing();
            else
            {
                ticker.Stop();
                pointer = 0;
                ReleaseGraphics();
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (!disposed) ticker.Stop();
            ReleaseGraphics();
            base.OnHandleDestroyed(e);
        }

        private void StartDrawing()
        {
            if (suspended) return;
            Render();
            if (!disposed && IsHandleCreated && Visible) ticker.Start();
        }

        internal void SuspendDrawing(bool pause)
        {
            if (suspended == pause || disposed) return;
            suspended = pause;
            if (pause)
            {
                ticker.Stop();
                ReleaseGraphics();
            }
            else if (Visible && IsHandleCreated) StartDrawing();
        }

        // Rendering is owned by UpdateLayeredWindow. The standard form paint
        // cycle must not replace the alpha channel with an opaque background.
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        private PetArt Art()
        {
            if (art == null) art = new PetArt(pixels);
            return art;
        }

        private void ReleaseGraphics()
        {
            surface?.Dispose();
            surface = null;
            art?.Dispose();
            art = null;
        }

        public void Play(string id)
        {
            if (disposed) return;
            var incoming = Catalog.Action(id);
            int duration = PetMotion.Duration(id, incoming);
            if (duration <= 0) return;
            // Start the clock after decoding. A cold prop cannot skip keyframes.
            if (Visible && !suspended) Art().Prepare(id, incoming);
            double now = Now;
            var from = RestAt(now);
            previousAction = ActiveAction != null || IsBlending(now) ? (ScenePose?)ActionAt(now) : null;
            blendStart = actionStart = now;
            actionDuration = duration * 0.001;
            ActiveAction = id;
            action = incoming;
            lastVisible = null;
            ScheduleIdle(now);
            Transition(from, now);
            ticker.Interval = 33;
            ActionChanged?.Invoke(id);
        }

        public void SetState(string value)
        {
            if (disposed || value == state) return;
            double now = Now;
            var from = RestAt(now);
            state = value ?? "idle";
            if (state == "sleepy") sleepStart = now;
            ScheduleIdle(now);
            Transition(from, now);
        }

        public void SetScene(string value)
        {
            if (disposed || value == scene) return;
            double now = Now;
            var from = RestAt(now);
            scene = value;
            ScheduleIdle(now);
            Transition(from, now);
        }

        public void SetCarried(bool value)
        {
            if (disposed || value == carried) return;
            carried = value;
            ScheduleIdle(Now);
            if (value) ticker.Interval = 33;
        }

        public void SetQuiet(bool value)
        {
            if (disposed || value == quiet) return;
            quiet = value;
            ScheduleIdle(Now);
        }

        private void ScheduleIdle(double now)
        {
            fidget = null;
            nextFidget = carried || quiet || state != "idle" || ActiveAction != null
                ? double.PositiveInfinity : now + 5 + random.NextDouble() * 10;
        }

        private void AdvanceIdle(double now)
        {
            if (fidget.HasValue)
            {
                if (now - fidgetStart >= PetMotion.FidgetSeconds[(int)fidget.Value]) ScheduleIdle(now);
                return;
            }
            if (now < nextFidget) return;
            int choices = Calm ? 5 : 7;
            do { fidget = (PetMotion.Fidget)random.Next(choices); } while (fidget == lastFidget);
            lastFidget = fidget;
            fidgetStart = now;
        }

        private ScenePose IdleAt(double now)
        {
            return fidget.HasValue
                ? PetMotion.IdleMotion(fidget.Value, (now - fidgetStart) / PetMotion.FidgetSeconds[(int)fidget.Value])
                : default(ScenePose);
        }

        private bool IsBlending(double now)
        {
            return previousAction.HasValue && now - blendStart < PetMotion.BlendSeconds;
        }

        private ScenePose ActionAt(double now)
        {
            var pose = ActiveAction == null ? new ScenePose() :
                PetMotion.Sample(ActiveAction, action, (now - actionStart) / actionDuration);
            return IsBlending(now)
                ? PetMotion.Blend(previousAction.Value, pose, PetMotion.Smooth((now - blendStart) / PetMotion.BlendSeconds))
                : pose;
        }

        private PetMotion.BasePose RestAt(double now, ScenePose? displayed = null)
        {
            var pose = PetMotion.Rest(now, state, ActiveAction, Calm, displayed ?? ActionAt(now), IdleAt(now));
            return pose.Add(correction, 1 - PetMotion.Smooth((now - restStart) / PetMotion.BlendSeconds));
        }

        private void Transition(PetMotion.BasePose from, double now)
        {
            correction = from.Add(PetMotion.Rest(now, state, ActiveAction, Calm, ActionAt(now), IdleAt(now)), -1);
            restStart = now;
        }

        private void FinishAction(double now)
        {
            var from = RestAt(now, lastVisible);
            previousAction = lastVisible;
            blendStart = now;
            ActiveAction = null;
            action = null;
            ScheduleIdle(now);
            Transition(from, now);
            // A subscriber can choose the next action, hide or dispose the pet.
            ActionChanged?.Invoke(null);
        }

        private void Tick(object sender, EventArgs e) { Render(); }

        private void Render()
        {
            if (disposed || suspended || !Visible || !IsHandleCreated) return;
            double now = Now;
            if (ActiveAction != null && now - actionStart >= actionDuration)
            {
                FinishAction(now);
                if (disposed || !Visible || !IsHandleCreated) return;
                now = Now;
            }
            AdvanceIdle(now);
            if (surface == null) surface = new LayeredSurface(pixels);
            var pose = ActionAt(now);
            var rest = RestAt(now, pose);
            Art().Paint(surface.Canvas, state, ActiveAction, action, pose, IdleAt(now),
                rest, now, pointer, carried, now - sleepStart);
            surface.Present(Handle, Location);
            lastVisible = pose;
            bool busy = ActiveAction != null || fidget.HasValue || carried || IsBlending(now);
            ticker.Interval = busy ? 33 : state == "sleepy" || quiet ? 80 : 50;
        }

        // Deterministic offscreen samples use a separate cache for a live pet.
        // An unshown audit window can reuse its cache across all 119 actions.
        public Bitmap RenderFrameForTest(string actionId, double progress)
        {
            if (disposed) throw new ObjectDisposedException(nameof(PetWindow));
            var definition = Catalog.Action(actionId);
            int duration = PetMotion.Duration(actionId, definition);
            if (duration == 0 && actionId != null) throw new ArgumentException("Unknown action", nameof(actionId));
            double t = PetMotion.Clamp(progress);
            double seconds = t * duration / 1000;
            string testState = definition?.scene == "sleepy" ? "sleepy" : "idle";
            var pose = PetMotion.Sample(actionId, definition, t);
            var idle = new ScenePose();
            var rest = PetMotion.Rest(seconds, testState, actionId, Catalog.Scene(definition?.scene)?.quiet == true, pose, idle);
            var frame = new Bitmap(pixels, pixels, PixelFormat.Format32bppPArgb);
            try
            {
                using (var temp = Visible || ActiveAction != null ? new PetArt(pixels) : null)
                using (var g = Graphics.FromImage(frame))
                {
                    var painter = temp ?? Art();
                    painter.Prepare(actionId, definition);
                    painter.Paint(g, testState, actionId, definition, pose, idle, rest, seconds, 0, false, seconds);
                }
                return frame;
            }
            catch
            {
                frame.Dispose();
                throw;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                ticker.Stop();
                ticker.Dispose();
                clock.Stop();
                ReleaseGraphics();
                ActionChanged = null;
            }
            base.Dispose(disposing);
        }
    }
}
