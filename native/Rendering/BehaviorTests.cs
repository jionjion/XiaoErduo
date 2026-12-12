using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace XiaoErduo
{
    internal static class BehaviorTests
    {
        private static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Pet behavior test failed: " + name);
        }

        private static void PumpUntil(Func<bool> done, string name)
        {
            var elapsed = Stopwatch.StartNew();
            while (!done() && elapsed.ElapsedMilliseconds < 5000)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            Check(done(), name);
        }

        private static Point Offscreen()
        {
            var screen = SystemInformation.VirtualScreen;
            return new Point(screen.Left - 2048, screen.Top - 2048);
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendDpi(IntPtr hwnd, int message, IntPtr wParam, ref NativeBounds bounds);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeBounds { public int Left, Top, Right, Bottom; }

        // Only the test window receives messages. Never move the cursor, simulate
        // system input, activate another window, or access the user's files.
        private static void WindowLifecycle()
        {
            using (var pet = new PetWindow { Location = Offscreen() })
            {
                pet.Show();
                var handle = pet.Handle;
                Check(pet.Visible && !pet.Bounds.IntersectsWith(SystemInformation.VirtualScreen), "offscreen window");
                Point move = Point.Empty;
                pet.MouseMove += (sender, e) => move = e.Location;
                SendMessage(handle, 0x0200, IntPtr.Zero, (IntPtr)((90 << 16) | 121));
                Check(move == new Point(121, 90), "mouse move message");
                pet.Play("snackNibble");
                Check(pet.CachedPropCount == 2, "both snack sprites");
                pet.SetCarried(true);
                foreach (int dpi in new[] { 144, 192, 96 })
                {
                    var at = Offscreen();
                    var bounds = new NativeBounds { Left = at.X, Top = at.Y, Right = at.X + 512, Bottom = at.Y + 512 };
                    SendDpi(handle, 0x02E0, (IntPtr)(dpi + (dpi << 16)), ref bounds);
                    Check(pet.Width == 260 * dpi / 96 && pet.Height == pet.Width, "DPI " + dpi);
                }
                pet.SetCarried(false);
                pet.Hide();
                Check(!pet.Visible && pet.CachedPropCount == 0, "hidden resources");
                pet.Show();
                Check(pet.Handle == handle && pet.Visible, "restore window");
                var events = new List<string>();
                pet.ActionChanged += id => {
                    events.Add(id);
                    if (id == null && events.Count == 2) pet.Play("jump");
                };
                pet.Play("tap");
                PumpUntil(() => events.Count >= 4, "completed on the real timer");
                Check(events.SequenceEqual(new[] { "tap", null, "jump", null }), "reentrant playback");
                pet.ActionChanged += id => { if (id == null) pet.Dispose(); };
                pet.Play("tap");
                PumpUntil(() => pet.IsDisposed, "dispose during callback");
            }
        }

        private static void TouchPolicy()
        {
            foreach (int scale in new[] { 1, 2 })
            {
                var size = new Size(260 * scale, 260 * scale);
                string Hit(int x, int y) => Touch.Hit(new Point(x * scale, y * scale), size);
                Check(Hit(130, 100) == "head" && Hit(61, 126) == "head" && Hit(199, 126) == "head", "head and ears");
                Check(Hit(123, 183) == "body", "chest");
                Check(Hit(130, 145) == null && Hit(130, 230) == null && Hit(0, 0) == null, "avoid snack and props");
                Check(Hit(-1, 80) == null && Touch.Hit(Point.Empty, Size.Empty) == null, "invalid points");
            }
            var t = new Touch();
            Check(t.Tap("head", 0) == "tap" && t.Tap("body", 449) == "tap", "tap cooldown");
            Check(t.Tap("head", 450) == "shy" && t.Tap("head", 2650) == "comfortTilt", "combo boundary");
            Check(t.Tap("head", 3100) == "comfortStay" && t.Tap("body", 6299) == "comfortStay", "rest");
            Check(t.Tap("body", 6300) == "welcomeBow" && t.Tap("body", 6750) == "comfortLean", "body");
            Check(t.Tap("body", 7200) == "comfortNuzzle" && t.Tap("head", 7650) == "tap", "change region");
            t.Reset();
            Check(t.Tap("body", 7651) == "welcomeBow" && t.Tap("head", 12) == "tap", "drag reset and clock rewind");
        }

        private static Decision Request(string id)
        {
            return new Decision { action = id, scene = Catalog.Action(id).scene, state = "idle" };
        }

        // Independent monotonic clocks let the scheduler run ahead of a real
        // WinForms tick. This exercises both sides of the playback guard.
        private static void Rotation()
        {
            long now = 0;
            double seconds = 0;
            using (var pet = new PetWindow(() => seconds) { Location = Offscreen() })
            {
                void Finish()
                {
                    seconds += 30;
                    PumpUntil(() => pet.ActiveAction == null, "renderer end");
                }
                pet.Show();
                var b = new Behavior(pet, () => now);
                now = 4000;
                b.Configure(29, "disabled", "normal", false);
                b.Step();
                Check(b.Scene == "focus" && pet.ActiveAction == "focusWatch", "active threshold");
                now += 60000;
                b.Configure(30, "disabled", "normal", false);
                b.Step();
                Check(!b.Ready && b.Scene == "focus" && b.Report().pendingScene == "idle", "wait for actual end");
                b.Hold(3000);
                Finish();
                now += 2999;
                b.Step();
                Check(!b.Ready && b.Scene == "focus" && b.Report().actionSource == "none", "wait for hold");
                now++;
                b.Step();
                Check(b.Scene == "idle" && pet.ActiveAction == "idleGaze", "idle threshold");
                Finish();
                b.Configure(180, "disabled", "high", true);
                now += 60000;
                b.Step();
                Check(b.Scene == "idle" && b.Blocked && b.Report().pendingScene == "sleepy", "blocked");
                Check(b.Frequency == 0.75 && !b.Apply(Request("codingRead"), true, 30000), "automatic blocked");
                b.Select("coding");
                Check(b.Mode == "manual" && pet.ActiveAction == "codingRead", "manual override");
                b.Select("coding", "codingSave");
                Check(pet.ActiveAction == "codingSave", "manual specific action");
                b.SetMode("paused");
                b.Configure(180, "disabled", "normal", false);
                Finish();
                now += 100000;
                b.Step();
                Check(pet.ActiveAction == null && !b.Apply(Request("codingRead"), true, 30000), "paused");
                Check(b.Apply(Request("codingSave"), false, 30000) && b.Mode == "paused", "explicit repeat");
                Finish();
                b.SetMode("auto");
                var recent = new Queue<string>();
                for (int i = 0; i < 8; i++)
                {
                    now += 100000;
                    b.Step();
                    var id = pet.ActiveAction;
                    Check(b.Scene == "sleepy" && Catalog.Action(id)?.scene == "sleepy" && id != "sleepyWake", "sleepy pool");
                    Check(!recent.Contains(id), "recent three");
                    recent.Enqueue(id);
                    if (recent.Count > 3) recent.Dequeue();
                    Finish();
                }
                now += 50000;
                b.Configure(0, "disabled", "normal", false);
                b.Greet();
                Check(b.Scene == "welcome" && pet.ActiveAction == "sleepyWake", "wake first");
                now += Catalog.Action("sleepyWake").durationMs;
                b.Step();
                Check(pet.ActiveAction == "sleepyWake", "no premature greeting");
                Finish();
                b.Step();
                Check(Catalog.Action(pet.ActiveAction)?.scene == "welcome", "greet after waking");
                Finish();
                now += 10000;
                b.Step();
                Check(b.Scene == "focus" && pet.ActiveAction != "focusWatch", "remember across scene changes");
                Finish();
                now += 50000;
                b.Play("comfortTilt", "interaction");
                Finish();
                now += 50000;
                Check(!b.Apply(Request("comfortTilt"), true, 30000), "interaction remembered");
                b.Configure(300, "off-hours", "normal", false);
                Check(b.Frequency == 2 && !b.Apply(Request("codingRead"), true, 30000), "off-hours");
                Check(b.Apply(Request("comfortStay"), true, 30000), "allowed automatic model");
                Finish();
                now += 7000;
                foreach (string state in new[] { "thinking", "working" })
                {
                    b.SetState(state);
                    Check(!b.FreeToGreet && !b.Apply(Request("idleSniff"), true, 30000), "busy protections");
                    b.Step();
                    Check(b.Scene == "focus" && b.Report().reason == "busy", "business priority");
                    Finish();
                    now += 50000;
                }
            }
        }

        internal static void Run()
        {
            TouchPolicy();
            WindowLifecycle();
            Rotation();
        }
    }
}
