using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace XiaoErduo
{
    internal static class Clock
    {
        private static readonly Stopwatch watch = Stopwatch.StartNew();
        public static long Ms => watch.ElapsedMilliseconds;
        public static long Unix => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    internal sealed class DesktopProbe
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct IdleInput
        {
            public uint Size, Last;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Memory
        {
            public uint Size, Load;
            public ulong Physical, Free, Page, FreePage, Virtual, FreeVirtual, ExtendedVirtual;
        }
        [DllImport("user32")]
        private static extern bool GetLastInputInfo(ref IdleInput input);
        [DllImport("kernel32")]
        private static extern ulong GetTickCount64();
        [DllImport("kernel32")]
        private static extern bool GlobalMemoryStatusEx(ref Memory value);
        [DllImport("user32")]
        private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32")]
        private static extern bool CloseDesktop(IntPtr desk);
        [DllImport("user32")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32")]
        private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
        [DllImport("user32", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr handle, StringBuilder name, int size);
        [DllImport("user32")]
        private static extern bool GetWindowRect(IntPtr handle, out NativeRect rect);

        private readonly int pid = Process.GetCurrentProcess().Id;
        public int Idle { get; private set; }
        public bool Locked { get; private set; }
        public bool? Fullscreen { get; private set; }
        public long Uptime => (long)(GetTickCount64() / 1000);
        public volatile bool Suspended, SessionLocked;
        private long last = -1, lastWall;
        private double active, continuous;
        private bool working;
        private bool? DetectFullscreen()
        {
            IntPtr handle = GetForegroundWindow();
            if (handle == IntPtr.Zero) return false;
            uint id;
            if (GetWindowThreadProcessId(handle, out id) == 0) return null;
            if (id == pid) return false;
            var name = new StringBuilder(256);
            if (GetClassName(handle, name, 256) < 1) return null;
            switch (name.ToString())
            {
            case "Progman":
            case "WorkerW":
            case "Shell_TrayWnd":
            case "Shell_SecondaryTrayWnd":
                return false;
            }
            NativeRect rect;
            if (!GetWindowRect(handle, out rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
                return null;
            var monitor = Screen.FromHandle(handle).Bounds;
            if (GetForegroundWindow() != handle) return null;
            return rect.Left <= monitor.Left && rect.Top <= monitor.Top && rect.Right >= monitor.Right &&
                   rect.Bottom >= monitor.Bottom;
        }
        public void Sample(ModelConfig config)
        {
            var input = new IdleInput { Size = 8 };
            bool valid = GetLastInputInfo(ref input);
            Idle = valid ? (int)(unchecked((uint)Environment.TickCount - input.Last) / 1000) : 0;
            var desk = OpenInputDesktop(0, false, 1);
            Locked = !valid || SessionLocked || Suspended || desk == IntPtr.Zero;
            if (desk != IntPtr.Zero) CloseDesktop(desk);
            try
            {
                Fullscreen = Locked ? false : DetectFullscreen();
            }
            catch
            {
                Fullscreen = null;
            }
            long now = Clock.Ms, wall = Clock.Unix;
            double dt = (now - last) / 1000.0;
            bool busy = !Locked && Idle < (config?.activeIdleThresholdSeconds ?? 60);
            if (Locked || Idle >= (config?.breakResetSeconds ?? 300) || dt > 30 ||
                Math.Abs((wall - lastWall) / 1000.0 - dt) > 30)
                continuous = 0;
            else if (last >= 0 && busy && working)
            {
                active += dt;
                continuous += dt;
            }
            working = busy;
            last = now;
            lastWall = wall;
        }
        public object Context()
        {
            var t = DateTime.Now;
            var mem = new Memory { Size = (uint)Marshal.SizeOf(typeof(Memory)) };
            GlobalMemoryStatusEx(ref mem);
            return new { now = t.ToUniversalTime().ToString("o"),
                         localTime = t.ToString("yyyy-MM-dd HH:mm:ss zzz"),
                         timeZone = TimeZoneInfo.Local.Id,
                         uptimeSeconds = Uptime,
                         bootTimeEstimate = t.ToUniversalTime().AddSeconds(-Uptime).ToString("o"),
                         sessionSeconds = Clock.Ms / 1000,
                         activeSeconds = (long)active,
                         continuousWorkSeconds = (long)continuous,
                         idleSeconds = Idle,
                         locked = Locked,
                         memoryUsedPercent = mem.Load };
        }
    }

    internal sealed class Shortcut : NativeWindow, IDisposable
    {
        [DllImport("user32")]
        static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32")]
        static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        private readonly Action toggle;
        public bool Enabled { get; }
        public Shortcut(Action action, bool register)
        {
            toggle = action;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
            Enabled = register && RegisterHotKey(Handle, 1, 0x4006, 0x44); // Ctrl+Shift+D, ignore key repeat
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam == new IntPtr(1))
                toggle();
            else
                base.WndProc(ref m);
        }
        public void Dispose()
        {
            if (Enabled) UnregisterHotKey(Handle, 1);
            DestroyHandle();
        }
    }

    internal static class DesktopFiles
    {
        private const string Startup = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "XiaoErduo.Native";
        private static string Command => "\"" + Application.ExecutablePath + "\"";
        public static bool GetStartup()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Startup)) return string.Equals(
                key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        public static void SetStartup(bool value)
        {
            if (value == GetStartup()) return;
            using (var key = Registry.CurrentUser.CreateSubKey(Startup))
            {
                if (value)
                    key.SetValue(Name, Command, RegistryValueKind.String);
                else
                    key.DeleteValue(Name, false);
            }
            if (GetStartup() != value) throw new InvalidOperationException("无法更改开机启动，请检查系统权限。");
        }
        public static Point Fit(Point pos, Size size)
        {
            var work = Screen.FromRectangle(new Rectangle(pos, size)).WorkingArea;
            return new Point(Math.Max(work.Left, Math.Min(pos.X, work.Right - size.Width)),
                             Math.Max(work.Top, Math.Min(pos.Y, work.Bottom - size.Height)));
        }
        public static void Place(Form pet, string root)
        {
            var work = Screen.PrimaryScreen.WorkingArea;
            var location = new Point(work.Right - pet.Width - 32, work.Bottom - pet.Height - 24);
            try
            {
                string text = StoreIO.Read(Path.Combine(root, "native-window.json"), 2048);
                if (text != null)
                {
                    int[] pair = StoreIO.Json().Deserialize<int[]>(text);
                    if (pair.Length == 2 && Math.Abs((long)pair[0]) < 100000 && Math.Abs((long)pair[1]) < 100000)
                        location = new Point(pair[0], pair[1]);
                }
            }
            catch
            {
            }
            pet.Location = Fit(location, pet.Size);
        }
        public static void Save(Form pet, string root)
        {
            try
            {
                string file = Path.Combine(root, "native-window.json");
                string old = StoreIO.Read(file, 2048);
                var value = StoreIO.Json().Serialize(new[] { pet.Left, pet.Top });
                if (value != old) StoreIO.Write(file, value, old);
            }
            catch
            { /* A read-only profile must not prevent exit. */
            }
        }
    }
}
