using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace XiaoErduo
{
    internal sealed partial class PetApplication
    {
        internal bool Checked { get; private set; }
        [DllImport("user32", EntryPoint = "SendMessageW")]
        private static extern IntPtr TestMouse(IntPtr handle, int message, IntPtr flags, IntPtr point);
        [DllImport("user32")]
        private static extern int GetGuiResources(IntPtr process, int flag);

        private static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Application check failed: " + name);
        }
        internal void BeginCheck(string mode, string directory, Action<string> log)
        {
            if (!isolated) throw new InvalidOperationException();
            pet.BeginInvoke(new Action(async () =>
                                       {
                                           try
                                           {
                                               if (mode == "--measure")
                                                   await Measure(directory, log);
                                               else
                                                   await Smoke(directory, log);
                                               Checked = true;
                                           }
                                           catch (Exception ex)
                                           {
                                               log(ex.ToString());
                                           }
                                           finally
                                           {
                                               Quit();
                                           }
                                       }));
        }
        private async Task Measure(string directory, Action<string> log)
        {
            var rows = new List<object>();
            using (var process = Process.GetCurrentProcess())
            {
                async Task Record(string phase, int seconds)
                {
                    for (int i = 0; i < seconds; i++)
                    {
                        await Task.Delay(1000);
                        process.Refresh();
                        rows.Add(new { phase, time = Clock.Ms, pid = process.Id,
                                       privateBytes = process.PrivateMemorySize64,
                                       workingSet = process.WorkingSet64,
                                       cpuMs = process.TotalProcessorTime.TotalMilliseconds,
                                       gdi = GetGuiResources(process.Handle, 0),
                                       user = GetGuiResources(process.Handle, 1), petVisible = pet.Visible,
                                       notebookVisible = tools?.Visible == true, props = pet.CachedPropCount,
                                       scene = behavior.Scene, action = pet.ActiveAction });
                    }
                    File.WriteAllText(Path.Combine(directory, "samples.json"), StoreIO.Json().Serialize(rows));
                    log(phase + " OK");
                }
                await Task.Delay(5500);
                Check(pet.Visible && behavior.Mode == "auto", "default startup");
                await Record("default", 5);
                Dispatch("scene", "focus");
                await Task.Delay(5000);
                Check(pet.Visible && pet.CachedPropCount > 0, "visible focus scene");
                await Record("pet", 5);
                OpenTab(0);
                await Task.Delay(2100);
                Check(tools?.Visible == true, "opened tools");
                await Record("open", 5);
                tools.Close();
                await Task.Delay(1500);
                Check(tools == null, "tools released");
                await Record("closed", 5);
                HidePet();
                await Task.Delay(1500);
                Check(!pet.Visible && pet.CachedPropCount == 0, "hidden");
                await Record("hidden", 5);
                Reveal();
                for (int i = 1; i <= 3; i++)
                {
                    foreach (var scene in Catalog.Scenes)
                    {
                        Dispatch("scene", scene.id);
                        await Task.Delay(90);
                        Check(pet.CachedPropCount <= 2, "switch cache");
                    }
                    await Record("round-" + i, 1);
                }
                Dispatch("scene", "focus");
                await Task.Delay(5000);
                await Record("returned", 5);
            }
        }

        private async Task Smoke(string directory, Action<string> log)
        {
            void Save(Control control, string name)
            {
                using (var bitmap = new Bitmap(control.Width, control.Height))
                {
                    control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, control.Size));
                    bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            await Task.Delay(450);
            Check(pet.Visible && tray.Visible && pet.IsHandleCreated, "startup");
            int x = pet.Width / 2, y = pet.Height * 100 / 260;
            IntPtr point = (IntPtr)((y << 16) + x);
            TestMouse(pet.Handle, 0x0201, (IntPtr)1, point);
            TestMouse(pet.Handle, 0x0202, IntPtr.Zero, point);
            await Task.Delay(720);
            Check(pet.ActiveAction == "tap", "head tap");
            log("real window click OK");
            var before = pet.Location;
            TestMouse(pet.Handle, 0x0201, (IntPtr)1, point);
            TestMouse(pet.Handle, 0x0200, (IntPtr)1, (IntPtr)((y << 16) + x - 20));
            Check(dragging && pet.Left == before.X - 20 && pet.ActiveAction == "shy", "lift and drag");
            TestMouse(pet.Handle, 0x0202, IntPtr.Zero, point);
            Check(!dragging && !pet.Capture && pet.ActiveAction == "welcomeBow", "drop");
            log("drag and release OK");
            TestMouse(pet.Handle, 0x0204, (IntPtr)2, point);
            TestMouse(pet.Handle, 0x0205, IntPtr.Zero, point);
            await Task.Delay(200);
            Check(menu.Visible && inMenu, "open context menu");
            Save(menu, "menu");
            var choices = new Dictionary<string, ToolStripMenuItem>();
            void Find(ToolStripItemCollection items)
            {
                foreach (var item in items.OfType<ToolStripMenuItem>())
                {
                    string id = item.Tag as string;
                    if (Catalog.Action(id) != null ||
                        (id != null && Catalog.Legacy.Contains(id) && item.Text == Catalog.Name(id)))
                        choices[id] = item;
                    if (item.HasDropDownItems) Find(item.DropDownItems);
                }
            }
            Find(menu.Items);
            Check(choices.Count == 119, "menu inventory " + choices.Count);
            menu.Close();
            foreach (string id in choices.Keys)
            {
                choices[id].PerformClick();
                Check(pet.ActiveAction == id && pet.CachedPropCount <= 2, "menu action " + id);
            }
            log("119 menu selections OK");
            Dispatch("mode", "paused");
            Dispatch("quiet", null);
            Check(Quiet, "manual quiet");
            Dispatch("quiet", null);
            Check(!snapshot.preferences.value.quietNow, "quiet disabled");
            Dispatch("mode", "auto");
            for (int i = 0; i < 3; i++)
            {
                OpenTab(i);
                await Task.Delay(200);
                Check(tools != null && tools.Visible, "tools tab " + i);
            }
            tools.Close();
            Check(tools == null, "close tools");
            TestMouse(shortcut.Handle, 0x312, (IntPtr)1, IntPtr.Zero);
            Check(!pet.Visible, "hotkey hide");
            TestMouse(shortcut.Handle, 0x312, (IntPtr)1, IntPtr.Zero);
            Check(pet.Visible, "hotkey show");
            pet.Play("snackNibble");
            probe.SessionLocked = true;
            Sample();
            Check(Quiet && pet.CachedPropCount == 0 && !behavior.Automatic, "lock suppresses drawing");
            probe.SessionLocked = false;
            Sample();
            Check(pet.Visible && pet.CachedPropCount > 0, "resume drawing");
            log("tabs and visibility OK");
            using (var close = new Timer { Interval = 350 })
            {
                close.Tick += (s, e) =>
                {
                    var dialog = Application.OpenForms.OfType<QuickChat>().FirstOrDefault();
                    if (dialog == null) return;
                    close.Stop();
                    Save(dialog, "chat");
                    dialog.DialogResult = DialogResult.Cancel;
                };
                close.Start();
                TestMouse(pet.Handle, 0x0203, (IntPtr)1, point);
                TestMouse(pet.Handle, 0x0202, IntPtr.Zero, point);
                await Task.Delay(900);
            }
            Check(File.Exists(Path.Combine(directory, "chat.png")), "chat");
            speech.Say(pet, "今天也在这里陪你。");
            await Task.Delay(300);
            Check(speech.Visible, "bubble");
            Save(speech, "speech");
            log("chat and bubble OK");
        }
    }
}
