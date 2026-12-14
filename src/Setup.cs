// Setup and uninstall program for the "Win98 Advanced" screensaver. Built by build.ps1.
// The window runs as the normal user. Only the file work runs with administrator rights, in a second copy
// started with /install or /uninstall. "/root <folder>" after that does it inside a test folder instead.
//   System32                                         Win98 Advanced.scr, where Windows looks for screensavers
//   Program Files\Win98AdvancedScreensavers              pictures and floating text (anyone on the PC can change these)
//   Program Files\Win98AdvancedScreensavers\Program      the old programs, their helpers, Uninstall.exe
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Windows 98 Advanced Screensavers Setup")]
[assembly: AssemblyProduct("Windows 98 Advanced Screensavers")]
[assembly: AssemblyVersion("1.12.0.0")]

static class Setup
{
    const string Product = "Windows 98 Advanced Screensavers", FolderName = "Win98AdvancedScreensavers", FolderBefore = "windows98AdvancedScreensavers", Version = "1.12";
#if UNINSTALL
    const bool Removing = true;
#else
    const bool Removing = false;
#endif
    const string Saver = "Win98 Advanced.scr";
    static readonly string[] OldSavers = { "Random on every screen.scr", "Pipes on every screen.scr", "Maze on every screen.scr", "FlowerBox on every screen.scr", "Windows 98 Advanced.scr" }; // separate entries up to version 1.3, then one with this name up to 1.11
    static readonly string[] PictureFolders = { "Walls", "Floors", "Cielings", "Creatures", "Pipes" };
    static string sys = Environment.SystemDirectory, pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static RegistryKey hive = Registry.LocalMachine;
    static string uninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + FolderName, uninstallKeyBefore = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + FolderBefore;
    static string root { get { return Path.Combine(pf, FolderName); } }
    static string program { get { return Path.Combine(root, "Program"); } }
    static string list { get { return Path.Combine(program, "installed.txt"); } } // "hash|file" for each picture we put there

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool MoveFileEx(string from, string to, int flags);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static int Main(string[] a)
    {
        string mode = a.Length > 0 ? a[0].ToLowerInvariant() : "";
        bool test = a.Length > 2 && a[1] == "/root";
        if (test)
        {
            sys = Path.Combine(a[2], "System32"); pf = Path.Combine(a[2], "Program Files"); Directory.CreateDirectory(sys);
            hive = Registry.CurrentUser; uninstallKey = @"Software\Win98SetupTest"; uninstallKeyBefore = @"Software\Win98SetupTestBefore";
        }
        if (mode == "/install" || mode == "/uninstall")
        {
            try { if (mode == "/install") { Install(); if (!test) FollowRename(); } else Uninstall(); return 0; }
            catch (Exception e)
            {
                if (test) File.WriteAllText(Path.Combine(a[2], "error.txt"), e.ToString());
                else MessageBox.Show("Something went wrong:\n\n" + e.Message, Product, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
        SetProcessDPIAware(); // no visual styles on purpose: plain gray buttons
        Application.SetCompatibleTextRenderingDefault(false);
        var w = new Wizard();
        if (mode == "/shot") { w.Picture(a[1]); return 0; }
        Application.Run(w);
        return 0;
    }

    static string Hash(string f) { using (var h = SHA256.Create()) using (var s = File.OpenRead(f)) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", ""); }

    // A screensaver that is open (for example in the settings window's preview) can't be overwritten, but can be renamed.
    static void MakeRoom(string f)
    {
        if (!File.Exists(f)) return;
        try { File.Delete(f); return; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        string aside = f + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".old";
        File.Move(f, aside);
        MoveFileEx(aside, null, 4); // removed at the next restart
    }

    static void MakeRoomQuietly(string f) { try { File.Delete(f); } catch { MoveFileEx(f, null, 4); } }

    static void Install()
    {
        // Up to version 1.9 the folder had another name. It moves as a whole, with everything people added to it.
        string before = Path.Combine(pf, FolderBefore);
        if (Directory.Exists(before) && !Directory.Exists(root)) try { Directory.Move(before, root); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        Directory.CreateDirectory(program);
        foreach (string f in PictureFolders) LetUsersChange(Directory.CreateDirectory(Path.Combine(root, f)));
        if (Directory.Exists(before)) MoveOver(before); // something in it is open
        var mine = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(list)) foreach (string l in File.ReadAllLines(list)) { int b = l.IndexOf('|'); if (b > 0) mine[l.Substring(b + 1)] = l.Substring(0, b); }
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
        using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
            foreach (var e in zip.Entries)
            {
                string name = e.FullName.Replace('/', '\\'); int cut = name.IndexOf('\\');
                string part = name.Substring(0, cut), rest = name.Substring(cut + 1);
                string to = Path.Combine(part == "System32" ? sys : part == "Program" ? program : root, rest);
                string was;
                if (part == "Pictures" && File.Exists(to) && !(mine.TryGetValue(rest, out was) && was == Hash(to))) continue; // only replace what this setup put there and nobody changed since
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                MakeRoom(to);
                e.ExtractToFile(to);
                if (part == "Pictures") mine[rest] = Hash(to);
            }
        var lines = new List<string>(); foreach (var m in mine) lines.Add(m.Value + "|" + m.Key);
        File.WriteAllLines(list, lines.ToArray());
        string text = Path.Combine(root, "floating_text.txt");
        if (File.Exists(text))
        {
            var acl = File.GetAccessControl(text);
            acl.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.Modify, AccessControlType.Allow));
            File.SetAccessControl(text, acl);
        }
        foreach (string n in OldSavers) MakeRoom(Path.Combine(sys, n));
        // Where the programs were before there was a setup
        before = Path.Combine(pf, "Win98Screensaver");
        if (Directory.Exists(before))
        {
            foreach (string f in new[] { "EveryScreenMaze.exe", "MAZEPICS.dll", "EveryScreenPipes.exe", "PIPX.dll" }) try { File.Delete(Path.Combine(before, f)); } catch { }
            RemoveIfEmpty(before);
        }
        hive.DeleteSubKey(uninstallKeyBefore, false);
        long size = 0; foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) size += new FileInfo(f).Length;
        using (var k = hive.CreateSubKey(uninstallKey))
        {
            k.SetValue("DisplayName", Product); k.SetValue("DisplayVersion", Version);
            k.SetValue("InstallLocation", root);
            k.SetValue("UninstallString", "\"" + Path.Combine(program, "Uninstall.exe") + "\"");
            k.SetValue("DisplayIcon", Path.Combine(program, "Uninstall.exe"));
            k.SetValue("EstimatedSize", (int)(size / 1024)); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
        }
    }

    // File by file. A picture that is already in the new folder with other content stays in the old one.
    static void MoveOver(string before)
    {
        string old = Path.Combine(before, "Program");
        if (File.Exists(Path.Combine(old, "installed.txt")) && !File.Exists(list)) File.Copy(Path.Combine(old, "installed.txt"), list);
        foreach (string f in Directory.GetFiles(before, "*", SearchOption.AllDirectories))
        {
            if (!f.StartsWith(old + "\\", StringComparison.OrdinalIgnoreCase))
            {
                string to = Path.Combine(root, f.Substring(before.Length + 1));
                if (!File.Exists(to)) { Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to); } else if (Hash(to) != Hash(f)) continue;
            }
            MakeRoomQuietly(f);
        }
        var folders = new List<string>(Directory.GetDirectories(before, "*", SearchOption.AllDirectories)); folders.Sort((x, y) => y.Length - x.Length); folders.Add(before);
        foreach (string d in folders) try { Directory.Delete(d); } catch { MoveFileEx(d, null, 4); } // only goes if it is empty
    }

    static SecurityIdentifier Users { get { return new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null); } }

    // Pictures can be added without an administrator prompt. The programs' own folder stays protected.
    static void LetUsersChange(DirectoryInfo d)
    {
        var acl = d.GetAccessControl();
        acl.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        d.SetAccessControl(acl);
    }

    static void RemoveIfEmpty(string d)
    {
        try { if (Directory.Exists(d) && Directory.GetFileSystemEntries(d).Length == 0) Directory.Delete(d); } catch { }
    }

    static void Uninstall()
    {
        MakeRoom(Path.Combine(sys, Saver)); foreach (string n in OldSavers) MakeRoom(Path.Combine(sys, n));
        // Only pictures that came with the setup and are unchanged. Anything added or edited stays.
        if (File.Exists(list)) foreach (string l in File.ReadAllLines(list))
        {
            int b = l.IndexOf('|'); if (b < 0) continue;
            string f = Path.Combine(root, l.Substring(b + 1));
            try { if (File.Exists(f) && Hash(f) == l.Substring(0, b)) File.Delete(f); } catch { }
        }
        RemoveIfEmpty(Path.Combine(root, @"Creatures\Drawn"));
        foreach (string f in PictureFolders) RemoveIfEmpty(Path.Combine(root, f));
        foreach (string f in new[] { "EveryScreenMaze.exe", "MAZEPICS.dll", "EveryScreenPipes.exe", "PIPX.dll", "EveryScreenFlowerBox.exe", "installed.txt" }) MakeRoom(Path.Combine(program, f));
        foreach (string f in Directory.GetFiles(program, "*.old")) MakeRoomQuietly(f);
        hive.DeleteSubKey(uninstallKey, false);
        // This program can't delete itself while running, so leave that to a command that waits a moment. rmdir only removes empty folders.
        string me = Path.Combine(program, "Uninstall.exe");
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            "/d /c \"for /l %i in (1,1,30) do @if exist \"" + me + "\" (ping -n 2 127.0.0.1 >nul & del /q \"" + me + "\" 2>nul) & rmdir \"" + program + "\" 2>nul & rmdir \"" + root + "\" 2>nul\"")
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory });
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetShortPathName(string path, System.Text.StringBuilder to, int size);
    // If one of the old entries was the chosen screensaver, choose the new one, set to show the same thing.
    // Windows stores the short form of the path, such as PIPESO~1.SCR.
    static void FollowRename()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
            {
                string s = k.GetValue("SCRNSAVE.EXE") as string; if (string.IsNullOrEmpty(s) || File.Exists(s)) return;
                string n = Path.GetFileName(s), was = null;
                foreach (string o in OldSavers) if (n.Equals(o, StringComparison.OrdinalIgnoreCase) || n.StartsWith(o.Replace(" ", "").Substring(0, 6) + "~", StringComparison.OrdinalIgnoreCase)) was = o;
                if (was == null) return;
                string now = Path.Combine(Environment.SystemDirectory, Saver); var b = new System.Text.StringBuilder(300);
                if (File.Exists(now)) k.SetValue("SCRNSAVE.EXE", GetShortPathName(now, b, 300) > 0 ? b.ToString() : now);
                if (was == OldSavers[1] || was == OldSavers[2] || was == OldSavers[3]) using (var o = Registry.CurrentUser.CreateSubKey(@"Software\" + FolderName))
                    foreach (string x in new[] { "Pipes", "Maze", "Flower" }) if (!was.StartsWith(x)) o.SetValue("Use" + x, 0);
            }
        }
        catch { }
    }

    // What belongs to the person rather than the PC: their chosen screensaver, if it was one of these, and temporary pictures.
    static void TidyUser()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
            {
                string s = k.GetValue("SCRNSAVE.EXE") as string;
                if (!string.IsNullOrEmpty(s) && !File.Exists(s)) k.DeleteValue("SCRNSAVE.EXE", false);
            }
            foreach (string n in new[] { FolderName, FolderBefore }) Registry.CurrentUser.DeleteSubKeyTree(@"Software\" + n, false);
            foreach (string d in new[] { "EveryScreenMaze", "EveryScreenMazeArt" }) { string f = Path.Combine(Path.GetTempPath(), d); if (Directory.Exists(f)) Directory.Delete(f, true); }
        }
        catch { }
    }

    class Wizard : Form
    {
        readonly Label title = new Label(), text = new Label();
        readonly ProgressBar bar = new ProgressBar();
        readonly Button go = new Button(), cancel = new Button();
        readonly CheckBox settings = new CheckBox();
        bool done;

        public Wizard()
        {
            Text = Product + (Removing ? " Uninstall" : " Setup");
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None; // see FitDisplay
            Font = new Font("Microsoft Sans Serif", 8.25f); BackColor = Color.FromArgb(192, 192, 192);
            ClientSize = new Size(500, 330); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            var side = new PictureBox { Bounds = new Rectangle(12, 12, 150, 260), BorderStyle = BorderStyle.Fixed3D, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
            var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("side.png"); if (s != null) side.Image = Image.FromStream(s);
            title.Bounds = new Rectangle(178, 14, 310, 44); title.Font = new Font("Microsoft Sans Serif", 12f, FontStyle.Bold);
            text.Bounds = new Rectangle(178, 64, 310, 170);
            bar.Bounds = new Rectangle(178, 200, 306, 20); bar.Style = ProgressBarStyle.Marquee; bar.Visible = false;
            settings.Bounds = new Rectangle(178, 240, 310, 24); settings.Text = "Open the screensaver settings now"; settings.Checked = true; settings.Visible = false;
            var line = new Label { Bounds = new Rectangle(12, 284, 476, 2), BorderStyle = BorderStyle.Fixed3D };
            go.Bounds = new Rectangle(324, 296, 78, 24); cancel.Bounds = new Rectangle(410, 296, 78, 24);
            cancel.Text = "Cancel"; cancel.Click += delegate { Close(); };
            go.Text = Removing ? "&Uninstall" : "&Install"; go.Click += delegate { Go(); };
            Controls.AddRange(new Control[] { side, title, text, bar, settings, line, go, cancel });
            AcceptButton = go; CancelButton = cancel;
            title.Text = Removing ? "Uninstall the screensaver?" : "Welcome to " + Product;
            text.Text = Removing
                ? "This removes the Win98 Advanced screensaver, and the pictures that came with it.\n\nPictures you added or changed yourself are left where they are:\n" + root
                : "This installs a screensaver that runs Pipes, Maze and FlowerBox on every monitor.\n\nIts pictures go in this folder. Add your own to it at any time:\n\n" + root + "\n\nWindows will ask for permission when you click Install.";
            bar.BringToFront(); ResumeLayout(false); FitDisplay();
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

        void Go()
        {
            if (done) { if (settings.Visible && settings.Checked) try { Process.Start("control.exe", "desk.cpl,,@screensaver"); } catch { } Close(); return; }
            Process p;
            try { p = Process.Start(new ProcessStartInfo(Application.ExecutablePath, Removing ? "/uninstall" : "/install") { Verb = "runas", UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { return; } // permission not given: stay on this page
            go.Enabled = cancel.Enabled = ControlBox = false; bar.Visible = true;
            title.Text = Removing ? "Removing..." : "Installing..."; text.Text = "This only takes a moment.";
            var t = new Timer { Interval = 200 };
            t.Tick += delegate
            {
                if (!p.HasExited) return;
                t.Stop(); bar.Visible = false;
                bool ok = p.ExitCode == 0;
                if (ok && Removing) TidyUser(); else if (ok) FollowRename();
                Finished(ok);
            };
            t.Start();
        }

        void Finished(bool ok)
        {
            done = true; ControlBox = go.Enabled = true; cancel.Visible = false; go.Text = "&Finish"; go.Left = cancel.Left;
            settings.Visible = ok && !Removing;
            title.Text = ok ? "All done" : "It did not finish";
            text.Text = !ok ? "The message before this one says why. You can run this again."
                : Removing ? "The screensaver has been removed."
                : "Pick \"Win98 Advanced\" in the screensaver settings.\n\nIts Settings button lets you choose what each monitor shows, and much more.\n\nTo uninstall, use Installed apps in Windows Settings.";
        }

        // Test: saves what the first and last page look like.
        public void Picture(string folder)
        {
            StartPosition = FormStartPosition.Manual; Location = new Point(100, 100); TopMost = true; Show();
            for (int i = 1; i < 3; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(400); Application.DoEvents(); using (var b = new Bitmap(Width, Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(Location, Point.Empty, Size); b.Save(Path.Combine(folder, (Removing ? "uninstall" : "setup") + i + ".png")); } Finished(true); }
        }
    }
}
