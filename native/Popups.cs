using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace XiaoErduo
{
    internal static class Look
    {
        internal static readonly Color Ink = Color.FromArgb(58, 46, 39), Green = Color.FromArgb(46, 101, 78),
                                       Paper = Color.FromArgb(255, 253, 249),
                                       Border = Color.FromArgb(217, 209, 198),
                                       Tint = Color.FromArgb(231, 241, 232);
        internal static Font Font(float size = 9.5f) => new Font("Microsoft YaHei UI", size);
        internal static Point Near(Form pet, Size size)
        {
            var work = Screen.FromControl(pet).WorkingArea;
            int center = pet.Left + pet.Width / 2;
            int top = pet.Top + pet.Height / 8 - size.Height - 6;
            if (top < work.Top) top = pet.Bottom - 10;
            return DesktopFiles.Fit(new Point(center - size.Width / 2, top), size);
        }
        internal static void Round(Form form, int radius)
        {
            using (var path = new GraphicsPath())
            {
                int d = radius * 2;
                var box = form.ClientRectangle;
                path.AddArc(0, 0, d, d, 180, 90);
                path.AddArc(box.Right - d, 0, d, d, 270, 90);
                path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
                path.AddArc(0, box.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                form.Region = new Region(path);
            }
        }
        internal static Button Button(string text)
        {
            var btn = new Button { Text = text, BackColor = Green, ForeColor = Color.White,
                                   FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }
    }
    internal sealed class PetMenu : ContextMenuStrip
    {
        private sealed class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Look.Paper;
            public override Color ImageMarginGradientBegin => Look.Paper;
            public override Color ImageMarginGradientMiddle => Look.Paper;
            public override Color ImageMarginGradientEnd => Look.Paper;
            public override Color MenuItemSelected => Look.Tint;
            public override Color MenuItemBorder => Look.Tint;
            public override Color MenuBorder => Look.Border;
            public override Color SeparatorDark => Look.Border;
            public override Color SeparatorLight => Look.Paper;
            public override Color CheckBackground => Look.Tint;
            public override Color CheckSelectedBackground => Look.Tint;
        }
        private readonly Font face = Look.Font();
        private readonly ToolStripMenuItem status, active, mode, quiet, toggle;
        private readonly Behavior behavior;
        private readonly Action<string, string> run;
        private ToolStripMenuItem Item(ToolStripItemCollection group, string label, string command = null,
                                       string value = null)
        {
            var item = new ToolStripMenuItem(label) { ForeColor = Look.Ink, Tag = value,
                                                      Padding = new Padding(3, 4, 6, 4) };
            if (command != null) item.Click += (s, e) => run(command, value);
            group.Add(item);
            return item;
        }
        public PetMenu(Behavior behavior, Action<string, string> dispatch)
        {
            this.behavior = behavior;
            run = dispatch;
            Font = face;
            Renderer = new ToolStripProfessionalRenderer(new Colors()) { RoundedEdges = true };
            ShowImageMargin = false;
            ShowCheckMargin = true;
            active = Item(Items, "小耳朵");
            active.Enabled = false;
            Items.Add(new ToolStripSeparator());
            Item(Items, "和小耳朵聊聊", "chat");
            Item(Items, "记事本", "tab", "0");
            Item(Items, "专注与提醒", "tab", "1");
            Item(Items, "设置", "tab", "2");
            Items.Add(new ToolStripSeparator());
            foreach (string key in new[] { "work", "daily", "social" })
            {
                var group = Item(Items, key == "work"    ? "工作与 AI 协作"
                                        : key == "daily" ? "日常与休息"
                                                         : "互动与心情");
                foreach (var scene in Catalog.Scenes.Where(g => g.group == key))
                {
                    var branch = Item(group.DropDownItems, scene.label);
                    Item(branch.DropDownItems, "使用此场景", "scene", scene.id);
                    branch.DropDownItems.Add(new ToolStripSeparator());
                    foreach (var motion in Catalog.Actions.Where(a => a.scene == scene.id))
                        Item(branch.DropDownItems, motion.label, "action", motion.id);
                }
            }
            var legacy = Item(Items, "基础动作");
            foreach (string id in Catalog.Legacy)
                Item(legacy.DropDownItems, Catalog.Name(id), "action", id);
            mode = Item(Items, "播放模式");
            Item(mode.DropDownItems, "自动", "mode", "auto");
            Item(mode.DropDownItems, "手动", "mode", "manual");
            Item(mode.DropDownItems, "暂停", "mode", "paused");
            quiet = Item(Items, "免打扰", "quiet");
            Items.Add(new ToolStripSeparator());
            status = Item(Items, "模型状态", "status");
            toggle = Item(Items, "隐藏小耳朵", "toggle");
            Item(Items, "退出", "quit");
        }
        public void RefreshState(bool visible, bool dnd, string model)
        {
            active.Text = (Catalog.Scene(behavior.Scene)?.label ?? "小耳朵") + "  ·  " +
                          Catalog.Name(behavior.Report().action);
            status.Text =
                "模型  ·  " + (model.Length > 22 ? model.Substring(0, 21) + "…" : model).Replace("&", "&&");
            toggle.Text = visible ? "隐藏小耳朵" : "显示小耳朵";
            quiet.Checked = dnd;
            foreach (ToolStripMenuItem item in mode.DropDownItems)
                item.Checked = (string)item.Tag == behavior.Mode;
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) face.Dispose();
        }
    }

    internal sealed class Speech : Form
    {
        private readonly Font face = Look.Font(10);
        private readonly Label content;
        private long expires;
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000080;
                return cp;
            }
        }
        internal Speech()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Look.Border;
            content = new Label {
                BackColor = Look.Paper, ForeColor = Look.Ink, Font = face, TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,    AutoEllipsis = true
            };
            Controls.Add(content);
            content.MouseClick += (s, e) =>
            {
                Hide();
                if (content.Text.Length > 120 || content.Text.Contains("\n"))
                    MessageBox.Show(Owner, content.Text, "小耳朵", MessageBoxButtons.OK, MessageBoxIcon.None);
            };
        }
        internal void Say(Form pet, string message)
        {
            if (string.IsNullOrWhiteSpace(message) || !pet.Visible)
            {
                Hide();
                return;
            }
            float dpi = pet.Width / 260f;
            int pad = (int)(12 * dpi);
            var text = TextRenderer.MeasureText(message, face, new Size((int)(300 * dpi), 0),
                                                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix |
                                                    TextFormatFlags.TextBoxControl);
            int width = Math.Max(60, (int)Math.Min(300 * dpi, text.Width + 4));
            int height = (int)Math.Min(300 * dpi, text.Height + 4);
            ClientSize = new Size(width + pad * 2, height + pad * 2);
            content.Padding = new Padding(pad - 1);
            content.Bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            content.Text = message;
            Look.Round(this, (int)(10 * dpi));
            Location = Look.Near(pet, Size);
            TopMost = pet.TopMost;
            expires = Clock.Ms + Math.Max(6000, Math.Min(22000, message.Length * 135));
            if (!Visible) Show(pet);
        }
        public void Step()
        {
            if (Visible && Clock.Ms >= expires) Hide();
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) face.Dispose();
        }
    }

    internal sealed class QuickChat : Form
    {
        private readonly Font face = Look.Font(10);
        private readonly TextBox input;
        internal string Value => input.Text.Trim();
        internal QuickChat(Form pet, string draft)
        {
            AutoScaleMode = AutoScaleMode.None;
            Font = face;
            Text = "和小耳朵聊聊";
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            BackColor = Look.Paper;
            ForeColor = Look.Ink;
            TopMost = pet.TopMost;
            int D(int n) => (int)Math.Round(n * pet.Width / 260.0);
            ClientSize = new Size(D(354), D(108));
            var submit = Look.Button("发送");
            submit.SetBounds(D(276), D(65), D(64), D(30));
            input = new TextBox { Text = draft,
                                  AccessibleName = "对小耳朵说",
                                  MaxLength = 2000,
                                  Multiline = true,
                                  AcceptsReturn = true,
                                  BorderStyle = BorderStyle.FixedSingle,
                                  ScrollBars = ScrollBars.Vertical,
                                  BackColor = Color.White,
                                  ForeColor = Look.Ink };
            input.SetBounds(D(14), D(12), D(326), D(46));
            var hint = new Label { Text = "回车发送，Shift + 回车换行", TextAlign = ContentAlignment.MiddleLeft,
                                   ForeColor = Color.DimGray };
            hint.SetBounds(D(14), D(65), D(252), D(30));
            Controls.AddRange(new Control[] { input, hint, submit });
            void Send()
            {
                if (Value.Length > 0) DialogResult = DialogResult.OK;
            }
            submit.Click += (s, e) => Send();
            input.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    Send();
                }
                if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    DialogResult = DialogResult.Cancel;
                }
            };
            Shown += (s, e) =>
            {
                input.Select();
                input.SelectionStart = input.Text.Length;
            };
            Location = Look.Near(pet, Size);
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) face.Dispose();
        }
    }
}
