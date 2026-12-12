using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace XiaoErduo
{
    // Build each tab on demand. Switching tabs keeps the controls and all unsubmitted input.
    internal sealed partial class ToolsWindow : Form
    {
        private readonly PetServices services;
        private readonly Func<string> behavior;
        private readonly Func<bool> getStartup;
        private readonly Action<bool> setStartup;
        private readonly Timer clock = new Timer { Interval = 1000 };
        private readonly ToolTip tips = new ToolTip { ShowAlways = true };
        private readonly Button[] tabs = new Button[3];
        private readonly Sheet[] pages = new Sheet[3];
        private readonly Label state, feedback;
        private readonly Button refresh;
        private readonly Font normal, heading, small, timerFace, strike;
        private readonly Icon windowIcon;
        private static readonly Color Paper = Color.FromArgb(249, 248, 245);
        private static readonly Color Ink = Color.FromArgb(54, 45, 39);
        private static readonly Color Muted = Color.FromArgb(105, 99, 93);
        private static readonly Color Leaf = Color.FromArgb(48, 104, 79);
        private static readonly Color Tint = Color.FromArgb(230, 242, 234);
        private static readonly Color Brown = Color.FromArgb(137, 82, 51);
        private static readonly Color Alert = Color.FromArgb(166, 60, 45);
        private static readonly Color Hairline = Color.FromArgb(230, 225, 217);
        private int current = -1;
        private bool updating, transitioning, pendingRead;
        private DesktopSnapshot status;
        private readonly bool testing;
        private float scale;

        internal ToolsWindow(PetServices services, Func<string> behavior, Func<bool> getStartup, Action<bool> setStartup)
            : this(services, behavior, getStartup, setStartup, false) { }

        private ToolsWindow(PetServices services, Func<string> behavior, Func<bool> getStartup, Action<bool> setStartup, bool testing)
        {
            this.services = services;
            this.behavior = behavior;
            this.getStartup = getStartup;
            this.setStartup = setStartup;
            this.testing = testing;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            DoubleBuffered = true;
            Text = "小耳朵";
            using (var resource = typeof(ToolsWindow).Assembly.GetManifestResourceStream("app.ico"))
            {
                if (resource != null)
                {
                    using (var icon = new Icon(resource)) windowIcon = (Icon)icon.Clone();
                    Icon = windowIcon;
                }
            }
            BackColor = Paper;
            ForeColor = Ink;
            normal = new Font("Microsoft YaHei UI", 10f);
            heading = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            small = new Font("Microsoft YaHei UI", 9f);
            strike = new Font(normal, FontStyle.Strikeout);
            timerFace = new Font("Segoe UI", 30f, FontStyle.Bold);
            Font = normal;
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            MinimumSize = new Size(D(408), D(396));
            var area = Screen.FromControl(this).WorkingArea;
            ClientSize = new Size(Math.Min(D(738), area.Width - D(36)), Math.Min(D(704), area.Height - D(62)));
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                tabs[i] = Btn(new[] { "记事本", "专注", "设置" }[i], () => SelectPage(index));
                tabs[i].FlatAppearance.BorderSize = 0;
                tabs[i].AccessibleName = tabs[i].Text;
                Controls.Add(tabs[i]);
            }
            state = TextLine("", Leaf, small);
            state.TextAlign = ContentAlignment.MiddleRight;
            refresh = Btn("刷新", Reload, false, "重新读取当前页");
            saveButton = Btn("保存设置", SaveSettings,true);
            saveButton.Visible = false;
            feedback = TextLine("", Muted, small);
            feedback.AutoEllipsis = true;
            Controls.AddRange(new Control[] { state, refresh, feedback, saveButton });
            SizeChanged += delegate { Reflow(); };
            DpiChanged += (s,e) => {
                scale = e.DeviceDpiNew / 96f;
                MinimumSize = new Size(D(408), D(396));
                Reflow();
            };
            KeyDown += (s,e) => {
                if (e.Control && e.KeyCode == Keys.Tab) { SelectPage((current + (e.Shift ? 2 : 1)) % 3); e.SuppressKeyPress = true; }
                if (e.Control && e.KeyCode == Keys.S && current == 2) { SaveSettings(); e.SuppressKeyPress = true; }
                if (e.KeyCode == Keys.F5) { Reload(); e.SuppressKeyPress = true; }
            };
            services.Changed += OnServiceChange;
            clock.Tick += delegate {
                if (current == 1) UpdateClock();
                if (current == 2 && detailsOpen) UpdateReason();
            };
            if (!testing) clock.Start();
            FormClosing += (s,e) => {
                if (!testing && dirty && e.CloseReason == CloseReason.UserClosing &&
                    MessageBox.Show(this, "设置尚未保存。放弃这些修改并关闭？", "小耳朵", MessageBoxButtons.OKCancel,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) e.Cancel = true;
            };
        }

        internal void ShowTab(int index)
        {
            SelectPage(index);
            if (!Visible && !testing) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!testing) Activate();
        }

        private void SelectPage(int index)
        {
            if (index < 0 || index > 2 || transitioning) return;
            transitioning = true;
            try
            {
                if (current >= 0 && pages[current] != null) pages[current].Visible = false;
                current = index;
                for (var i=0; i<3; i++)
                {
                    tabs[i].BackColor = i == index ? Tint : Paper;
                    tabs[i].ForeColor = i == index ? Leaf : Muted;
                    tabs[i].Font = i == index ? heading : normal;
                }
                Text = "小耳朵  ·  " + tabs[current].AccessibleName;
                Message("");
                ReadStatus();
                if (current == 0) ReadBook(day);
                else if (current == 1) BuildFocus();
                else if (pages[2] == null || !dirty) BuildSettings();
                else SettingsMessage();
                if (pages[index] != null) pages[index].Visible = true;
                Reflow();
            }
            catch (Exception ex) { Message(ex.Message, true); }
            finally { transitioning = false; }
        }

        private void Reload()
        {
            try
            {
                ReadStatus();
                if (current == 0) ReadBook(day);
                else if (current == 1) BuildFocus();
                else if (current == 2)
                {
                    if (!dirty) BuildSettings();
                    else if (settingsRevision != status.preferences.revision)
                    {
                        if (!testing && MessageBox.Show(this,
                            "其他窗口已修改设置。要舍弃草稿并载入最新设置吗？选择“否”将保留草稿并暂停保存。",
                            "设置已更改", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                            MessageBoxDefaultButton.Button2) == DialogResult.Yes) BuildSettings();
                        else SettingsMessage();
                    }
                    else { UpdateReason(); SettingsMessage(); }
                }
            }
            catch (Exception ex) { Message(ex.Message, true); }
        }

        private void OnServiceChange()
        {
            if (IsDisposed || Disposing || pendingRead || !IsHandleCreated) return;
            pendingRead = true;
            BeginInvoke(new Action(() => {
                pendingRead = false;
                if (IsDisposed || Disposing || current < 0) return;
                try
                {
                    var before = status;
                    ReadStatus();
                    if (before == null || before.productivity.revision != status.productivity.revision)
                    {
                        if (current == 1) BuildFocus();
                        if (current == 0) RefreshTaskButtons();
                    }
                    if (current == 2 && (before == null || before.preferences.revision != status.preferences.revision))
                    {
                        if (!dirty) BuildSettings();
                        else SettingsMessage();
                    }
                    if (current == 2) UpdateReason();
                }
                catch (Exception ex) { Message(ex.Message,true); }
            }));
        }

        private void ReadStatus()
        {
            status = services.Snapshot();
            var q = status.quiet;
            state.Text = !q.active ? "陪伴中" : q.reason == "manual" ? "手动免打扰" : q.reason == "schedule" ? "定时免打扰" :
                q.reason == "fullscreen" ? "全屏免打扰" : q.reason == "locked" ? "已锁屏" : "暂停陪伴";
            state.ForeColor = q.active ? Brown : Leaf;
            var pending = status.productivity.notices.Count(n => n.status == "pending");
            tabs[1].Text = pending == 0 ? "专注" : "专注 · " + pending;
            if (!String.IsNullOrEmpty(status.runtimeError)) Message(status.runtimeError, true);
        }

        private void Message(string text, bool error = false)
        {
            feedback.Text = text ?? "";
            feedback.ForeColor = error ? Alert : Muted;
            tips.SetToolTip(feedback, feedback.Text);
        }

        private int D(int n) { return (int)Math.Round(n * scale); }

        private void Reflow()
        {
            if (current < 0 || updating || IsDisposed || Disposing) return;
            updating = true;
            try
            {
                var width = ClientSize.Width;
                int x = D(16), gap = D(3), tabWidth = width < D(500) ? D(76) : D(94);
                foreach (var tab in tabs) { tab.SetBounds(x, D(10), tabWidth, D(36)); x += tabWidth + gap; }
                refresh.SetBounds(width - D(74), D(12), D(58), D(32));
                state.SetBounds(x, D(10), Math.Max(0,refresh.Left - x - D(10)), D(36));
                state.Visible = state.Width >= D(78);
                saveButton.Visible = current == 2;
                saveButton.SetBounds(width-D(114),ClientSize.Height-D(34),D(98),D(32));
                feedback.SetBounds(D(18),ClientSize.Height-D(34),width-D(current == 2 ? 146 : 36),D(30));
                var page = pages[current];
                if (page == null) return;
                page.SetBounds(0,D(56),width,Math.Max(1,ClientSize.Height-D(92)));
                page.Arrange();
                Invalidate();
            }
            finally { updating = false; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Hairline))
            {
                e.Graphics.DrawLine(pen,0,D(55),ClientSize.Width,D(55));
                e.Graphics.DrawLine(pen,0,ClientSize.Height-D(36),ClientSize.Width,ClientSize.Height-D(36));
            }
        }

        private Sheet NewPage(bool keepScroll = true)
        {
            var old = pages[current];
            var y = old != null && keepScroll ? -old.AutoScrollPosition.Y : 0;
            if (old != null) old.Dispose();
            var page = new Sheet(this) { Visible = false, RestoreScroll = y };
            pages[current] = page;
            Controls.Add(page);
            return page;
        }

        private void Present(Sheet page)
        {
            page.Visible = true;
            Reflow();
        }

        private Button Btn(string text, Action action, bool main = false, string tip = null)
        {
            var b = new Button {
                Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                Font = normal, UseMnemonic = false, UseVisualStyleBackColor = false,
                BackColor = main ? Leaf : Color.White, ForeColor = main ? Color.White : Ink,
                AccessibleName = tip ?? text, AutoEllipsis = true
            };
            b.FlatAppearance.BorderColor = main ? Leaf : Hairline;
            b.FlatAppearance.MouseOverBackColor = main ? Color.FromArgb(36,86,64) : Tint;
            b.FlatAppearance.MouseDownBackColor = main ? Color.FromArgb(27,70,52) : Color.FromArgb(211,232,219);
            if (main) b.EnabledChanged += delegate {
                b.BackColor = b.Enabled ? Leaf : Color.FromArgb(240,242,239);
                b.FlatAppearance.BorderColor = b.Enabled ? Leaf : Hairline;
            };
            if (tip != null)
            {
                tips.SetToolTip(b,tip);
                b.Disposed += delegate { if (!Disposing && !IsDisposed) tips.SetToolTip(b,null); };
            }
            b.Click += delegate { action(); };
            return b;
        }

        private Label TextLine(string text, Color? color = null, Font font = null)
        {
            return new Label { Text = text, ForeColor = color ?? Ink, Font = font ?? normal,
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AutoSize = false };
        }

        private TextBox Input(string name, int max, bool multiline, string value, Action<string> change, Action submit)
        {
            var box = new TextBox { AccessibleName = name, MaxLength = max, BorderStyle = BorderStyle.FixedSingle,
                Multiline = multiline, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
                Text = value, Font = normal, ForeColor = Ink, BackColor = Color.White };
            box.TextChanged += delegate { change(box.Text); };
            box.KeyDown += (s,e) => {
                if (e.KeyCode == Keys.Enter && e.Control == multiline) { e.SuppressKeyPress = true; submit(); }
            };
            return box;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                services.Changed -= OnServiceChange;
                clock.Dispose();
                tips.Dispose();
            }
            base.Dispose(disposing);
            if (disposing)
            {
                windowIcon?.Dispose();
                normal.Dispose(); heading.Dispose(); small.Dispose(); strike.Dispose(); timerFace.Dispose();
            }
        }

        // Coordinates are in logical pixels. Text rows expand for wrapping and the notebook
        // uses a second column only when it can fit without shrinking the two editors.
        private sealed class Sheet : Panel
        {
            private readonly ToolsWindow host;
            private readonly Panel surface;
            public readonly Stack Content;
            public int RestoreScroll = -1;
            public Sheet(ToolsWindow host)
            {
                this.host = host;
                AutoScroll = true;
                DoubleBuffered = true;
                surface = new Panel { BackColor = Paper };
                Controls.Add(surface);
                Content = new Stack(host, surface);
            }

            public void Arrange()
            {
                var y = RestoreScroll >= 0 ? RestoreScroll : -AutoScrollPosition.Y;
                RestoreScroll = -1;
                var margin = host.D(16);
                var width = Math.Max(host.D(315), Width - 2 * margin - SystemInformation.VerticalScrollBarWidth);
                SuspendLayout();
                surface.SuspendLayout();
                var height = Content.Place(margin, margin, width) + 2 * margin;
                surface.Size = new Size(width + margin * 2, height);
                surface.ResumeLayout(false);
                ResumeLayout(true);
                AutoScrollPosition = new Point(0, Math.Max(0,y));
            }
        }

        private sealed class Stack
        {
            private readonly ToolsWindow owner;
            private readonly Control parent;
            private readonly List<Func<int,int,int,int>> items = new List<Func<int,int,int,int>>();
            public Stack(ToolsWindow owner, Control parent) { this.owner = owner; this.parent = parent; }
            public int Place(int x, int top, int width)
            {
                int y = top;
                foreach (var item in items) y += item(x,y,width);
                return y-top;
            }
            public void Gap(int height) { items.Add((x,y,w) => owner.D(height)); }

            public Stack Card(string title = null, string caption = null)
            {
                var box = new Panel { BackColor = Color.White };
                box.Paint += (s,e) => ControlPaint.DrawBorder(e.Graphics,box.ClientRectangle,Hairline,ButtonBorderStyle.Solid);
                parent.Controls.Add(box);
                var child = new Stack(owner,box);
                items.Add((x,y,w) => {
                    var pad = owner.D(16);
                    box.SuspendLayout();
                    var h = child.Place(pad,owner.D(10),w - 2 * pad) + owner.D(22);
                    box.SetBounds(x,y,w,h);
                    box.ResumeLayout(false);
                    return h + owner.D(12);
                });
                if (title != null) child.Row(32, owner.TextLine(title, Brown, owner.heading), 0);
                if (caption != null) child.Paragraph(caption);
                return child;
            }

            public void Columns(Action<Stack> left, Action<Stack> right)
            {
                var a = new Stack(owner,parent);
                var b = new Stack(owner,parent);
                left(a);
                right(b);
                items.Add((x,y,w) => {
                    if (w < owner.D(800)) {
                        int h = a.Place(x,y,w);
                        return h + b.Place(x,y+h,w);
                    }
                    int first = w * 56 / 100;
                    int gap = owner.D(14);
                    return Math.Max(a.Place(x,y,first),b.Place(x+first+gap,y,w-first-gap));
                });
            }

            public void Paragraph(string text)
            {
                Row(26, owner.TextLine(text, Muted, owner.small), 0);
            }

            // Alternating Control, width pairs. A single width of zero consumes remaining space.
            public void Row(int logicalHeight, params object[] parts)
            {
                var controls = new List<Control>();
                int fixedWidth = 0;
                for (int i=0; i<parts.Length; i+=2)
                {
                    var control = (Control)parts[i];
                    controls.Add(control);
                    parent.Controls.Add(control);
                    fixedWidth += (int)parts[i+1];
                }
                items.Add((x,y,w) => {
                    int gap = owner.D(8);
                    int height = owner.D(logicalHeight);
                    int flex = Math.Max(1,w-owner.D(fixedWidth)-gap*(controls.Count-1));
                    for (int i=0; i<controls.Count; i++)
                    {
                        int width = (int)parts[i*2+1];
                        if (width != 0 || !(controls[i] is Label)) continue;
                        var label = (Label)controls[i];
                        var size = TextRenderer.MeasureText(label.Text,label.Font,new Size(flex,Int32.MaxValue),
                            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
                        height = Math.Max(height,size.Height + owner.D(8));
                    }
                    for (int i=0;i<controls.Count;i++)
                    {
                        var c=controls[i];
                        int width = (int)parts[i*2+1] == 0 ? flex : owner.D((int)parts[i*2+1]);
                        int h = c is Button ? owner.D(32) : c is Label ? height :
                            c is TextBox && ((TextBox)c).Multiline ? height-owner.D(8) : Math.Min(height,c.PreferredSize.Height);
                        c.SetBounds(x,y+(height-h)/2,width,h);
                        x += width+gap;
                    }
                    return height;
                });
            }
        }
    }
}
