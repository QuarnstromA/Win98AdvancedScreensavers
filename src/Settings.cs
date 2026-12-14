// Everything that can be customized, and the settings window that does it.
// Stored in HKEY_CURRENT_USER\Software\Win98AdvancedScreensavers; only values that differ from the defaults are written.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

static partial class Program
{
    static class Options
    {
        // Screens
        public static bool UsePipes = true, UseMaze = true, UseFlower = true; // what Random may pick
        public static bool SameSaver = false, SameLook = false, WakeOnMove = false;
        public static string Screens = "";            // Random only: "\\.\DISPLAY1=maze|\\.\DISPLAY2=black"
        public static int SceneMinutes = 5;
        // Pipes. Ticked choices are bits, first choice = 1. "Sometimes" choices: 0 never, 1 sometimes, 2 always.
        public static int PipeJoints = 15, PipeTextured = 50, PipesMin = 1, PipesMax = 4, PipeSpeedMin = 10, PipeSpeedMax = 18;
        public static bool PipeOwnTexture = true, PipeAnimate = true;
        // Maze. Speeds are percentages of the original's.
        public static int MazeWalk = 52, MazePace = 75, Creatures = 1;
        public static int CreatureKind = 0, TextKind = 0, PhotoKind = 0; // 0 = your own, 1 = Maze's own, 2 = none (text only)
        public static bool MazeMap = false, PhotoFrames = true, PhotoSubfolders = true;
            public static int PhotoQuality = 0, CreatureQuality = 3; // 0 = best ... 4 = blockiest, see Qualities
        // FlowerBox
        public static int FlowerShapes = 31, FlowerColors = 7, FlowerSpin = 1, FlowerBloom = 1, FlowerCycle = 1, FlowerSmooth = 1, FlowerSlanted = 1, FlowerTwoSided = 1;
        public static int FlowersMin = 1, FlowersMax = 4, FlowerDetailMin = 3, FlowerDetailMax = 10, FlowerSizeMin = 60, FlowerSizeMax = 100;
        // Where things are. Empty = the usual place.
        public static string WallFolder = "", FloorFolder = "", CeilingFolder = "", CreatureFolder = "", PipeFolder = "", PhotoFolder = "", TextFile = "";

        public const string Key = @"Software\Win98AdvancedScreensavers", KeyBefore = @"Software\windows98AdvancedScreensavers"; // the name until version 1.9
        static readonly Dictionary<string, object> defaults = new Dictionary<string, object>();
        static FieldInfo[] All { get { return Array.FindAll(typeof(Options).GetFields(BindingFlags.Public | BindingFlags.Static), f => !f.IsLiteral); } }
        public static FieldInfo Field(string n) { return typeof(Options).GetField(n); }

        public static string DefaultPath(string name)
        {
            switch (name)
            {
                case "PhotoFolder": return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                case "TextFile": return System.IO.Path.Combine(MazeFolder, "floating_text.txt");
                case "CeilingFolder": return System.IO.Path.Combine(MazeFolder, "Cielings");
                default: return System.IO.Path.Combine(MazeFolder, name.Replace("Folder", "s"));
            }
        }
        public static string Path(string name) { string p = (string)Field(name).GetValue(null); return p.Length > 0 ? p : DefaultPath(name); }

        public static string[] RandomKinds()
        {
            var k = new List<string>(); if (UsePipes) k.Add("pipes"); if (UseMaze) k.Add("maze"); if (UseFlower) k.Add("flower");
            return k.Count > 0 ? k.ToArray() : new[] { "pipes", "maze", "flower" };
        }
        public static string KindFor(string device)
        {
            foreach (string p in Screens.Split('|'))
            {
                int e = p.LastIndexOf('='); if (e < 0 || p.Substring(0, e) != device) continue;
                string k = p.Substring(e + 1); if (k == "pipes" || k == "maze" || k == "flower" || k == "black") return k;
            }
            return null;
        }

        public static void Reset() { foreach (var f in All) f.SetValue(null, defaults[f.Name]); }

        // Settings saved under the old name move to the new one, once. Paths into the old program folder follow it.
        static void Rename()
        {
            try
            {
                using (var old = Registry.CurrentUser.OpenSubKey(KeyBefore))
                {
                    if (old == null) return;
                    string was = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(MazeFolder), "windows98AdvancedScreensavers");
                    using (var k = Registry.CurrentUser.CreateSubKey(Key))
                        foreach (string n in old.GetValueNames())
                        {
                            if (k.GetValue(n) != null) continue;
                            object v = old.GetValue(n); string s = v as string;
                            if (s != null && (s + "\\").StartsWith(was + "\\", StringComparison.OrdinalIgnoreCase)) v = MazeFolder + s.Substring(was.Length);
                            k.SetValue(n, v);
                        }
                }
                Registry.CurrentUser.DeleteSubKeyTree(KeyBefore, false);
            }
            catch { } // tried again next time
        }

        // The Preview button tries settings out under their own name, without saving them.
        public static void Load()
        {
            foreach (var f in All) defaults[f.Name] = f.GetValue(null);
            Rename();
            string preview = Environment.GetEnvironmentVariable("EVERYSCREEN_PREVIEW");
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key + (preview == "1" ? @"\Preview" : "")))
                    if (k != null) foreach (var f in All)
                    {
                        object v = k.GetValue(f.Name); if (v == null) continue;
                        if (f.FieldType == typeof(string)) f.SetValue(null, v.ToString());
                        else if (v is int) f.SetValue(null, f.FieldType == typeof(bool) ? (object)((int)v != 0) : v);
                    }
            }
            catch { }
        }
        public static void Save(string key)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(key))
                foreach (var f in All)
                {
                    object v = f.GetValue(null);
                    if (v.Equals(defaults[f.Name])) k.DeleteValue(f.Name, false);
                    else k.SetValue(f.Name, v is bool ? ((bool)v ? 1 : 0) : v);
                }
        }
    }

    class OptionsWindow : Form
    {
        // Each control says how to show a setting and how to take it back.
        readonly List<Action> show = new List<Action>(), take = new List<Action>();
        readonly TabControl tabs = new TabControl();
        readonly ToolTip tips = new ToolTip();

        class Behind : IWin32Window { public IntPtr Handle { get; set; } }

        // args: "/c:<window>" from Windows, or "/panel <folder>" to save pictures of every tab (test)
        public static int Open(string[] args, string kind)
        {
            SetProcessDpiAwarenessContext(new IntPtr(-2)); // sharp text; no visual styles, so it looks like Windows 98
            Application.SetCompatibleTextRenderingDefault(false);
            long h = 0; string a = args.Length > 0 ? args[0] : ""; int colon = a.IndexOf(':');
            if (colon > 0) long.TryParse(a.Substring(colon + 1), out h); else if (args.Length > 1) long.TryParse(args[1], out h);
            using (var w = new OptionsWindow())
            {
                w.tabs.SelectedIndex = kind == "pipes" ? 1 : kind == "maze" ? 2 : kind == "flower" ? 3 : 0;
                if (a == "/panel") { w.Pictures(args[1]); return 0; }
                if (h != 0) w.ShowDialog(new Behind { Handle = new IntPtr(h) }); else { w.StartPosition = FormStartPosition.CenterScreen; w.ShowInTaskbar = true; w.ShowDialog(); }
            }
            try { Registry.CurrentUser.DeleteSubKeyTree(Options.Key + @"\Preview", false); } catch { }
            return 0;
        }

        OptionsWindow()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None; // see FitDisplay
            Text = "Screensaver Settings"; Font = new Font("Microsoft Sans Serif", 8.25f);
            BackColor = Color.FromArgb(192, 192, 192); ForeColor = Color.Black;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(456, 622);
            tabs.Bounds = new Rectangle(8, 8, 440, 572); Controls.Add(tabs);

            ScreensTab(Page("Screens")); PipesTab(Page("Pipes")); MazeTab(Page("Maze")); FlowerTab(Page("FlowerBox"));

            AddButton("&Preview", 8, delegate { Preview(); });
            AddButton("&Defaults", 92, delegate
            {
                if (MessageBox.Show(this, "Set everything on all tabs back to how it came?\n\nNothing is saved until you click OK.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Options.Reset(); foreach (var s in show) s();
            });
            AcceptButton = AddButton("OK", 286, delegate { if (TakeAll()) { Options.Save(Options.Key); Close(); } });
            CancelButton = AddButton("Cancel", 370, delegate { Close(); });
            ResumeLayout(false); FitDisplay();
            foreach (var s in show) s();
        }

        // Everything is laid out for a 100% display. Windows Forms' own scaling did some widths twice, so labels
        // covered the boxes next to them; this does each control exactly once. Fonts follow the display by themselves.
        static void FitDisplay(Control c, float k)
        {
            foreach (Control x in c.Controls)
            {
                if (!(x is TabPage)) x.Bounds = Rectangle.FromLTRB((int)Math.Round(x.Left * k), (int)Math.Round(x.Top * k), (int)Math.Round(x.Right * k), (int)Math.Round(x.Bottom * k));
                if (!(x is UpDownBase)) FitDisplay(x, k);
            }
        }
        void FitDisplay()
        {
            float k; using (var g = CreateGraphics()) k = g.DpiX / 96;
            SuspendLayout(); FitDisplay(this, k); ClientSize = new Size((int)Math.Round(ClientSize.Width * k), (int)Math.Round(ClientSize.Height * k)); ResumeLayout(false);
        }

        Button AddButton(string text, int x, EventHandler click)
        {
            var b = new Button { Text = text, Bounds = new Rectangle(x, 590, 78, 24), BackColor = SystemColorGray }; b.Click += click; Controls.Add(b); return b;
        }
        static Color SystemColorGray { get { return Color.FromArgb(192, 192, 192); } }
        TabPage Page(string name) { var p = new TabPage(name) { BackColor = SystemColorGray }; tabs.TabPages.Add(p); return p; }
        static GroupBox Group(Control on, string text, int y, int h) { var g = new GroupBox { Text = text, Bounds = new Rectangle(8, y, 416, h) }; on.Controls.Add(g); return g; }
        static Label Say(Control on, string text, int x, int y, int w, int h = 16) { var l = new Label { Text = text, Bounds = new Rectangle(x, y, w, h) }; on.Controls.Add(l); return l; }

        CheckBox Check(Control on, string text, string name, int x, int y, int w)
        {
            var c = new CheckBox { Text = text, Bounds = new Rectangle(x, y, w, 20) }; on.Controls.Add(c); var f = Options.Field(name);
            show.Add(() => c.Checked = (bool)f.GetValue(null)); take.Add(() => f.SetValue(null, c.Checked)); return c;
        }
        // Two choices for one yes/no setting
        void Either(Control on, string no, string yes, string name, int y)
        {
            var box = new Panel { Bounds = new Rectangle(10, y, 396, 40) }; on.Controls.Add(box); var f = Options.Field(name);
            var a = new RadioButton { Text = no, Bounds = new Rectangle(0, 0, 396, 20) }; var b = new RadioButton { Text = yes, Bounds = new Rectangle(0, 20, 396, 20) };
            box.Controls.Add(a); box.Controls.Add(b);
            show.Add(() => { b.Checked = (bool)f.GetValue(null); a.Checked = !b.Checked; }); take.Add(() => f.SetValue(null, b.Checked));
        }
        void Ticks(Control on, string[] names, string name, int x, int y, params int[] widths)
        {
            var f = Options.Field(name);
            for (int i = 0; i < names.Length; i++)
            {
                int bit = 1 << i, w = widths[Math.Min(i, widths.Length - 1)]; var c = new CheckBox { Text = names[i], Bounds = new Rectangle(x, y, w, 20) }; on.Controls.Add(c); x += w;
                show.Add(() => c.Checked = ((int)f.GetValue(null) & bit) != 0);
                take.Add(() => f.SetValue(null, (int)f.GetValue(null) & ~bit | (c.Checked ? bit : 0)));
            }
        }
        ComboBox Choice(Control on, string label, string[] names, string name, int x, int y, int labelWidth, int w)
        {
            Say(on, label, x, y + 4, labelWidth); var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(x + labelWidth, y, w, 21) }; c.Items.AddRange(names); on.Controls.Add(c); var f = Options.Field(name);
            show.Add(() => c.SelectedIndex = Math.Max(0, Math.Min(names.Length - 1, (int)f.GetValue(null)))); take.Add(() => f.SetValue(null, c.SelectedIndex)); return c;
        }
        static readonly string[] Qualities = { "Original, full quality", "High", "Medium", "Pixelated, like the original rat", "Very pixelated" };
        static readonly string[] Often = { "Never", "Sometimes", "Always" };
        NumericUpDown Number(Control on, string name, int low, int high, int x, int y)
        {
            var n = new NumericUpDown { Minimum = low, Maximum = high, Bounds = new Rectangle(x, y, 48, 20) }; on.Controls.Add(n); var f = Options.Field(name);
            show.Add(() => n.Value = Math.Max(low, Math.Min(high, (int)f.GetValue(null)))); take.Add(() => f.SetValue(null, (int)n.Value)); return n;
        }
        void Range(Control on, string label, string from, string to, int low, int high, int y, string note)
        {
            Say(on, label, 12, y + 3, 100); Number(on, from, low, high, 114, y); Say(on, "to", 168, y + 3, 18); Number(on, to, low, high, 188, y); Say(on, note, 246, y + 3, 164);
        }
        void Slide(Control on, string label, string name, int low, int high, int y, string unit = "%", int x = 142)
        {
            Say(on, label, 12, y + 5, x - 12); var v = Say(on, "", x + 224, y + 5, 42); var f = Options.Field(name);
            var t = new TrackBar { Minimum = low, Maximum = high, TickStyle = TickStyle.None, SmallChange = 1, LargeChange = Math.Max(1, (high - low) / 8), AutoSize = false, Bounds = new Rectangle(x, y, 222, 26), BackColor = SystemColorGray }; on.Controls.Add(t);
            t.ValueChanged += delegate { v.Text = t.Value + unit; };
            show.Add(() => { t.Value = Math.Max(low, Math.Min(high, (int)f.GetValue(null))); v.Text = t.Value + unit; }); take.Add(() => f.SetValue(null, t.Value));
        }

        // Lowest and highest on one slider
        void FromTo(Control on, string label, string from, string to, int low, int high, int y, string least, string most)
        {
            Say(on, label, 12, y + 5, 100); var v = Say(on, "", 342, y + 5, 64); var a = Options.Field(from); var b = Options.Field(to);
            var s = new TwoHandles(low, high) { Bounds = new Rectangle(114, y, 222, 26), BackColor = SystemColorGray }; on.Controls.Add(s);
            tips.SetToolTip(s, "Drag the left handle for the " + least + " and the right one for the " + most + ". A new number in between is picked for every scene.\nKeys: arrows move the left handle, Shift + arrows the right one.");
            s.Changed += delegate { v.Text = s.From == s.To ? "always " + s.From : s.From + " to " + s.To; };
            show.Add(() => s.Set((int)a.GetValue(null), (int)b.GetValue(null))); take.Add(() => { a.SetValue(null, s.From); b.SetValue(null, s.To); });
        }

        // A slider like Windows 98's, with two handles. They stand side by side when both have the same number.
        class TwoHandles : Control
        {
            readonly int low, high; int held, grip; // held: 0 none, 1 left, 2 right
            public int From, To; public event EventHandler Changed;
            public TwoHandles(int low, int high) { this.low = low; this.high = high; From = low; To = high; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true); TabStop = true; }
            public void Set(int a, int b) { a = Math.Max(low, Math.Min(high, a)); b = Math.Max(low, Math.Min(high, b)); From = Math.Min(a, b); To = Math.Max(a, b); Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
            int Thick { get { return Math.Max(9, Height * 11 / 26) | 1; } }
            int Track { get { return Width - 2 * Thick - 4; } }
            Rectangle Handle1(bool right) { int x = 2 + (int)Math.Round((double)((right ? To : From) - low) * Track / (high - low)) + (right ? Thick : 0); return new Rectangle(x, Height / 10, Thick, Height * 8 / 10); }
            int At(int x, bool right) { return low + (int)Math.Round((double)(x - 2 - (right ? Thick : 0)) * (high - low) / Track); }
            void Move1(bool right, int v) { if (right) Set(From, Math.Max(From, v)); else Set(Math.Min(To, v), To); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; var a = Handle1(false); var b = Handle1(true); int h = Math.Max(4, Height / 6), y = a.Top + a.Height * 4 / 10 - h / 2;
                var line = new Rectangle(1, y, Width - 2, h); ControlPaint.DrawBorder3D(g, line, Border3DStyle.Sunken);
                using (var fill = new SolidBrush(Color.FromArgb(0, 0, 128))) g.FillRectangle(fill, a.Left + Thick / 2, y + h / 2 - 1, b.Left - a.Left, Math.Max(2, h / 2 - 1)); // what can be picked
                Draw(g, a); Draw(g, b);
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
            }
            static void Draw(Graphics g, Rectangle r)
            {
                int l = r.Left, t = r.Top, e = r.Right - 1, b = r.Bottom - 1, m = (l + e) / 2, s = b - (e - l) / 2;
                using (var face = new SolidBrush(SystemColorGray)) g.FillPolygon(face, new[] { new Point(l, t), new Point(e, t), new Point(e, s), new Point(m, b), new Point(l, s) });
                g.DrawLines(Pens.White, new[] { new Point(e - 1, t), new Point(l, t), new Point(l, s), new Point(m, b) });
                using (var dark = new Pen(Color.FromArgb(128, 128, 128))) g.DrawLines(dark, new[] { new Point(e - 1, t + 1), new Point(e - 1, s), new Point(m, b - 1) });
                g.DrawLines(Pens.Black, new[] { new Point(e, t), new Point(e, s), new Point(m, b) });
            }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e); Focus(); if (e.Button != MouseButtons.Left) return;
                var a = Handle1(false); var b = Handle1(true); int x = e.X;
                held = x < a.Right ? 1 : x >= b.Left ? 2 : x - a.Right < b.Left - x ? 1 : 2; // between them: the nearer one comes along
                var r = held == 1 ? a : b; grip = x >= r.Left && x < r.Right ? x - r.Left : Thick / 2; OnMouseMove(e);
            }
            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (held != 0) Move1(held == 2, At(e.X - grip, held == 2)); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); held = 0; }
            protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) held = 0; }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
            protected override bool IsInputKey(Keys k) { k &= Keys.KeyCode; return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e); int d = e.KeyCode == Keys.Left || e.KeyCode == Keys.Down ? -1 : e.KeyCode == Keys.Right || e.KeyCode == Keys.Up ? 1 : 0;
                if (d != 0) Move1(e.Shift, (e.Shift ? To : From) + d);
            }
        }

        // ---- tabs ----
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out int paths, out int modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref int paths, [Out] byte[] path, ref int modes, [Out] byte[] mode, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] info);

        // What Windows' own display settings call each monitor: "\\.\DISPLAY1" -> "DELL U2720Q"
        static Dictionary<string, string> MonitorNames()
        {
            var names = new Dictionary<string, string>();
            try
            {
                const int PathSize = 72, ModeSize = 64; int paths, modes;
                if (GetDisplayConfigBufferSizes(2, out paths, out modes) != 0) return names; // 2 = the ones in use
                var path = new byte[paths * PathSize]; var mode = new byte[modes * ModeSize];
                if (QueryDisplayConfig(2, ref paths, path, ref modes, mode, IntPtr.Zero) != 0) return names;
                for (int i = 0; i < paths; i++)
                {
                    string device = DisplayText(1, 84, 20, 32, path, i * PathSize), name = DisplayText(2, 420, 36, 64, path, i * PathSize + 20);
                    if (device == "" || name == "") continue;
                    names[device] = names.ContainsKey(device) ? names[device] + " + " + name : name; // two monitors showing the same picture
                }
            }
            catch { } // then they are just numbered
            return names;
        }
        // One text from DisplayConfigGetDeviceInfo. The adapter and id (12 bytes) come from the path.
        static string DisplayText(int what, int size, int textAt, int chars, byte[] path, int idAt)
        {
            var b = new byte[size]; BitConverter.GetBytes(what).CopyTo(b, 0); BitConverter.GetBytes(size).CopyTo(b, 4); Array.Copy(path, idAt, b, 8, 12);
            return DisplayConfigGetDeviceInfo(b) != 0 ? "" : System.Text.Encoding.Unicode.GetString(b, textAt, chars * 2).Split('\0')[0].Trim();
        }

        readonly List<KeyValuePair<string, ComboBox>> perScreen = new List<KeyValuePair<string, ComboBox>>();
        static readonly string[] screenKinds = { null, "pipes", "maze", "flower", "black" };
        void ScreensTab(Control p)
        {
            var g = Group(p, "Screensavers to pick from", 8, 46);
            Check(g, "Pipes", "UsePipes", 12, 18, 90); Check(g, "Maze", "UseMaze", 112, 18, 90); Check(g, "FlowerBox", "UseFlower", 212, 18, 100);
            g = Group(p, "Which screensaver goes where", 60, 148);
            Either(g, "Completely random: each screen picks its own", "One random pick, shown on all screens", "SameSaver", 18);
            var list = new Panel { Bounds = new Rectangle(10, 62, 400, 80), AutoScroll = true }; g.Controls.Add(list);
            IntPtr before = SetThreadDpiAwarenessContext(new IntPtr(-4)); var screens = Screen.AllScreens; var sizes = new List<Rectangle>(); foreach (var s in screens) sizes.Add(RealBounds(s)); SetThreadDpiAwarenessContext(before);
            var names = MonitorNames();
            for (int i = 0; i < screens.Length; i++)
            {
                string called; if (!names.TryGetValue(screens[i].DeviceName, out called)) called = "Screen " + (i + 1);
                var l = Say(list, called + " (" + sizes[i].Width + " x " + sizes[i].Height + (screens[i].Primary ? ", main)" : ")"), 0, i * 26 + 4, 240); l.AutoEllipsis = true; l.UseMnemonic = false;
                var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(244, i * 26, 130, 21) }; c.Items.AddRange(new[] { "Random", "Always Pipes", "Always Maze", "Always FlowerBox", "Stay black" }); list.Controls.Add(c);
                string device = screens[i].DeviceName; perScreen.Add(new KeyValuePair<string, ComboBox>(device, c));
                show.Add(() => c.SelectedIndex = Math.Max(0, Array.IndexOf(screenKinds, Options.KindFor(device))));
            }
            take.Add(() =>
            {
                var keep = new List<string>(); // screens that are unplugged right now keep their choice
                foreach (string s in Options.Screens.Split('|')) { int e = s.LastIndexOf('='); if (e > 0 && !perScreen.Exists(x => x.Key == s.Substring(0, e))) keep.Add(s); }
                foreach (var x in perScreen) if (x.Value.SelectedIndex > 0) keep.Add(x.Key + "=" + screenKinds[x.Value.SelectedIndex]);
                Options.Screens = string.Join("|", keep.ToArray());
            });
            g = Group(p, "Looks", 214, 94);
            Either(g, "Each screen gets its own look", "Screens running the same screensaver share one look", "SameLook", 18);
            Say(g, "New look every", 12, 67, 86); Number(g, "SceneMinutes", 1, 600, 100, 64); Say(g, "minutes (a maze runs until it is solved)", 154, 67, 250);
            g = Group(p, "Waking up", 314, 46);
            Check(g, "Moving the mouse also closes the screensaver", "WakeOnMove", 12, 18, 390);
        }
        void PipesTab(Control p)
        {
            var g = Group(p, "Joints to pick from", 8, 46); Ticks(g, Joints, "PipeJoints", 12, 18, 96);
            g = Group(p, "Textures", 60, 168);
            Slide(g, "Scenes with textures", "PipeTextured", 0, 100, 18);
            Either(g, "One texture for all pipes in a scene", "Every pipe gets its own texture", "PipeOwnTexture", 48);
            Check(g, "Animate moving GIFs and the psychedelic textures", "PipeAnimate", 12, 92, 390);
            Place(g, "Folder", "PipeFolder", 116); Say(g, "While this folder is empty, the maze textures are used.", 106, 144, 300);
            g = Group(p, "Drawing", 234, 78);
            FromTo(g, "Pipes at once", "PipesMin", "PipesMax", 1, 10, 16, "fewest", "most");
            FromTo(g, "Speed", "PipeSpeedMin", "PipeSpeedMax", 1, 20, 45, "slowest", "fastest");
        }
        void MazeTab(Control p)
        {
            var g = Group(p, "Speed, compared with the original", 8, 76);
            Slide(g, "Walking", "MazeWalk", 15, 150, 16); Slide(g, "Spinning and effects", "MazePace", 20, 100, 44);
            g = Group(p, "Walls, floor and ceiling", 90, 96);
            Place(g, "Wall folder", "WallFolder", 16); Place(g, "Floor folder", "FloorFolder", 42); Place(g, "Ceiling folder", "CeilingFolder", 68);
            g = Group(p, "Creatures", 192, 124);
            Choice(g, "Show", new[] { "Pictures from the creature folder", "The original rat" }, "CreatureKind", 12, 16, 94, 220);
            Place(g, "Folder", "CreatureFolder", 42);
            Choice(g, "Quality", Qualities, "CreatureQuality", 12, 70, 94, 220);
            Slide(g, "How many", "Creatures", 0, 10, 94, "", 106);
            g = Group(p, "Wall pictures", 322, 120);
            Choice(g, "Show", new[] { "My photos", "Maze's own picture" }, "PhotoKind", 12, 16, 94, 220);
            Place(g, "Folder", "PhotoFolder", 42);
            Choice(g, "Quality", Qualities, "PhotoQuality", 12, 70, 94, 220);
            Check(g, "Put them in gold frames", "PhotoFrames", 12, 95, 190); Check(g, "Search all subfolders for images", "PhotoSubfolders", 206, 95, 204);
            g = Group(p, "Other", 448, 92);
            Choice(g, "Floating text", new[] { "Lines from the text file", "The original OpenGL sign", "None" }, "TextKind", 12, 16, 94, 220);
            Place(g, "Text file", "TextFile", 42);
            Check(g, "Show the map", "MazeMap", 12, 68, 390);
        }
        void FlowerTab(Control p)
        {
            var g = Group(p, "Shapes to pick from", 8, 46); Ticks(g, Shapes, "FlowerShapes", 12, 18, 66, 94, 80);
            g = Group(p, "Coloring to pick from", 60, 46); Ticks(g, new[] { "Checkerboard", "Color per side", "One color" }, "FlowerColors", 12, 18, 120);
            g = Group(p, "Effects", 112, 104);
            Choice(g, "Spin", Often, "FlowerSpin", 12, 18, 90, 96); Choice(g, "Bloom", Often, "FlowerBloom", 212, 18, 90, 96);
            Choice(g, "Color cycling", Often, "FlowerCycle", 12, 46, 90, 96); Choice(g, "Smooth shading", Often, "FlowerSmooth", 212, 46, 90, 96);
            Choice(g, "Slanted", Often, "FlowerSlanted", 12, 74, 90, 96); Choice(g, "Two-sided", Often, "FlowerTwoSided", 212, 74, 90, 96);
            g = Group(p, "Shape", 222, 106);
            FromTo(g, "Shapes at once", "FlowersMin", "FlowersMax", 1, 10, 16, "fewest", "most");
            Range(g, "Detail between", "FlowerDetailMin", "FlowerDetailMax", 1, 10, 48, "(10 most detailed)"); Range(g, "Size between", "FlowerSizeMin", "FlowerSizeMax", 10, 100, 76, "(100 biggest)");
        }
        // A folder or file on one line. Any .bmp, .png, .jpg or .gif in the folders can show up.
        void Place(Control p, string label, string name, int y)
        {
            bool file = name == "TextFile"; var f = Options.Field(name); Say(p, label, 12, y + 4, 92);
            var t = new TextBox { Bounds = new Rectangle(106, y, 166, 20) }; p.Controls.Add(t); t.TextChanged += delegate { tips.SetToolTip(t, t.Text); };
            Action end = () => { t.SelectionStart = t.TextLength; t.ScrollToCaret(); }; // the last folder is the part that differs
            t.HandleCreated += delegate { t.BeginInvoke(end); }; t.Leave += delegate { end(); };
            var b = new Button { Text = "Browse...", Bounds = new Rectangle(278, y - 1, 66, 22) }; var o = new Button { Text = "Open", Bounds = new Rectangle(348, y - 1, 58, 22) }; p.Controls.Add(b); p.Controls.Add(o);
            show.Add(() => t.Text = Options.Path(name));
            take.Add(() => { string v = Environment.ExpandEnvironmentVariables(t.Text.Trim().Trim('"')); f.SetValue(null, string.Equals(v.TrimEnd('\\'), Options.DefaultPath(name), StringComparison.OrdinalIgnoreCase) ? "" : v); });
            places.Add(new KeyValuePair<string, TextBox>(label, t));
            b.Click += delegate
            {
                if (file) using (var d = new OpenFileDialog { Filter = "Text files (*.txt)|*.txt|All files|*.*", FileName = t.Text }) { if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.FileName; }
                else using (var d = new FolderBrowserDialog { Description = label, SelectedPath = t.Text }) { if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.SelectedPath; }
            };
            o.Click += delegate
            {
                if (file ? !File.Exists(t.Text) : !Directory.Exists(t.Text)) { MessageBox.Show(this, "This doesn't exist:\n\n" + t.Text, Text); return; }
                try { Process.Start(file ? "notepad.exe" : "explorer.exe", "\"" + t.Text + "\""); } catch (Exception x) { MessageBox.Show(this, x.Message, Text); }
            };
        }
        readonly List<KeyValuePair<string, TextBox>> places = new List<KeyValuePair<string, TextBox>>();

        // Reads every control. False = something needs fixing first; that tab is then in front.
        bool TakeAll()
        {
            foreach (var t in take) t();
            foreach (var x in places)
            {
                string v = Environment.ExpandEnvironmentVariables(x.Value.Text.Trim().Trim('"'));
                if (v == "" || Directory.Exists(v) || File.Exists(v)) continue;
                Control page = x.Value; while (!(page is TabPage)) page = page.Parent;
                return Wrong(tabs.TabPages.IndexOf((TabPage)page), x.Key + ": this doesn't exist:\n\n" + v, x.Value);
            }
            if (!Options.UsePipes && !Options.UseMaze && !Options.UseFlower) return Wrong(0, "Tick at least one screensaver to pick from.", null);
            if (Options.PipeJoints == 0) return Wrong(1, "Tick at least one kind of joint.", null);
            if (Options.FlowerShapes == 0) return Wrong(3, "Tick at least one shape.", null);
            if (Options.FlowerColors == 0) return Wrong(3, "Tick at least one kind of coloring.", null);
            return true;
        }
        bool Wrong(int tab, string text, Control at) { tabs.SelectedIndex = tab; if (at != null) at.Focus(); MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation); return false; }

        void Preview()
        {
            if (!TakeAll()) return;
            Options.Save(Options.Key + @"\Preview");
            var si = new ProcessStartInfo(Application.ExecutablePath, "/s") { UseShellExecute = false }; si.EnvironmentVariables["EVERYSCREEN_PREVIEW"] = "1";
            try { Process.Start(si); } catch (Exception x) { MessageBox.Show(this, x.Message, Text); }
        }

        // Controls that overlap, stick out, or are too small for their text
        static string Covered(Control on)
        {
            string bad = "";
            foreach (Control a in on.Controls)
            {
                string name = "\r\n  " + on.Text + " > " + a.GetType().Name + " '" + a.Text + "'";
                if (!on.ClientRectangle.Contains(a.Bounds) && !(on is Panel && ((Panel)on).AutoScroll)) bad += name + " sticks out";
                foreach (Control b in on.Controls) if (a != b && a.Bounds.IntersectsWith(b.Bounds)) bad += name + " overlaps '" + b.Text + "'";
                if (a is Label || a is CheckBox || a is RadioButton || a is Button) { int extra = a is Label ? 0 : a.Font.Height + 4; if (TextRenderer.MeasureText(a.Text, a.Font).Width + (a is Button ? 4 : extra) > a.Width + 6) bad += name + " text too long"; }
                if (!(a is UpDownBase)) bad += Covered(a);
            }
            return bad;
        }
        void Pictures(string folder)
        {
            StartPosition = FormStartPosition.Manual; Location = new Point(100, 100); TopMost = true; Show(); string cut = ""; // really on screen: DrawToBitmap hides controls covering each other
            for (int i = 0; i < tabs.TabCount; i++) { tabs.SelectedIndex = i; Application.DoEvents(); System.Threading.Thread.Sleep(400); Application.DoEvents(); cut += Covered(tabs.TabPages[i]); using (var b = new Bitmap(Width, Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(Location, Point.Empty, Size); b.Save(Path.Combine(folder, "tab" + i + ".png")); } }
            // and check that reading the controls back changes nothing
            var before = new Dictionary<string, object>(); foreach (var f in typeof(Options).GetFields()) if (!f.IsLiteral) before[f.Name] = f.GetValue(null);
            foreach (var t in take) t(); string diff = ""; foreach (var b in before) if (!b.Value.Equals(Options.Field(b.Key).GetValue(null))) diff += b.Key + " ";
            File.WriteAllText(Path.Combine(folder, "roundtrip.txt"), before.Count + " settings, changed by the window: " + (diff == "" ? "none" : diff) + "\r\ncovered or cut off: " + (cut == "" ? "nothing" : cut));
        }
    }
}
