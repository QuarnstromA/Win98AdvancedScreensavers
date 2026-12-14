// Runs a separate copy of an old screensaver on every monitor.
// Which one is decided by this program's own file name: "maze" in the name = 3D Maze, "flower" = 3D FlowerBox, otherwise 3D Pipes.
// "random" in the name = picks one of the three for each monitor, separately, each time it starts.
// Only a mouse click or a key press closes it; moving the mouse does only if that is turned on in the settings.
// Maze picks a random wall, floor and ceiling for each monitor from the pictures in MazeFolder.
// FlowerBox and Pipes get random settings, different on each monitor, and a new random scene every SceneSeconds.
// Textured pipes each get a different picture from the Pipes folder in MazeFolder, or from the maze's folders while that is empty.
//   /s           run full screen on all monitors (what Windows uses)
//   /p <hwnd>    little preview in the settings box
//   /c           settings window (see Settings.cs; everything in it is stored by the Options class there)
//   /t <sec> <folder> [scene seconds] [photo folder] [maze,pipes,flower]   test: ignore input, save pictures of each monitor, then exit
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Every Screen screensaver")]
[assembly: AssemblyVersion("1.0.0.0")]

static partial class Program
{
    [StructLayout(LayoutKind.Sequential)] struct BASIC_LIMITS
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)] struct IO_COUNTERS { public ulong a, b, c, d, e, f; }
    [StructLayout(LayoutKind.Sequential)] struct EXTENDED_LIMITS
    {
        public BASIC_LIMITS Basic; public IO_COUNTERS Io;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string n);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr j, int cls, ref EXTENDED_LIMITS l, int len);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);

    // Drop any .bmp, .png, .jpg or .gif into these folders and it joins the random pick.
    static readonly string MazeFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "windows98AdvancedScreensavers");
    static bool maze;
    static readonly Dictionary<string, string> lastPick = new Dictionary<string, string>();

    // Picks one picture. Returns null when there is nothing usable, so Maze uses its built-in one.
    static string PickPicture(string surface, out string name)
    {
        name = "built-in";
        var files = ListPictures(surface);
        string previous;
        if (files.Count > 1 && lastPick.TryGetValue(surface, out previous)) files.Remove(previous); // neighbours differ
        while (files.Count > 0)
        {
            string pick = files[rnd.Next(files.Count)];
            try
            {
                string ready = MakeUsable(pick);
                lastPick[surface] = pick; name = Path.GetFileNameWithoutExtension(pick);
                return ready;
            }
            catch { files.Remove(pick); } // damaged or not really a picture: try another
        }
        return null;
    }

    static List<string> ListPictures(string surface)
    {
        var files = new List<string>();
        var folders = new List<string> { Options.Path(surface + "Folder") };
        if (surface == "Ceiling" && Options.CeilingFolder == "") folders.Add(Path.Combine(MazeFolder, "Ceilings")); // spelled either way
        foreach (var f in folders)
        {
            if (!Directory.Exists(f)) continue;
            try { foreach (var x in Directory.GetFiles(f)) if (IsPicture(x)) files.Add(x); } catch { }
        }
        return files;
    }

    static int PowerOfTwo(int n) { int p = 32; while (p < 512 && p * 1.5 < n) p *= 2; return p; }

    // Maze wants plain 24-bit BMPs with power-of-two sides. Anything else gets a converted temporary copy.
    static readonly Dictionary<string, string> usable = new Dictionary<string, string>(); // what it answered before, so the next screen starts sooner
    static string MakeUsable(string path)
    {
        string ready;
        if (!usable.TryGetValue(path, out ready) || !File.Exists(ready)) usable[path] = ready = MakeUsableNow(path);
        return ready;
    }
    static string MakeUsableNow(string path)
    {
        using (var img = new Bitmap(path))
        {
            int w = PowerOfTwo(img.Width), h = PowerOfTwo(img.Height);
            if (path.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase) && img.PixelFormat == PixelFormat.Format24bppRgb && w == img.Width && h == img.Height && path.Length < 200) return path;
            string folder = Path.Combine(Path.GetTempPath(), "EveryScreenMaze");
            Directory.CreateDirectory(folder);
            string copy = Path.Combine(folder, ((uint)path.ToLowerInvariant().GetHashCode()).ToString("x8") + "_" + File.GetLastWriteTimeUtc(path).Ticks.ToString("x") + ".bmp");
            if (File.Exists(copy)) return copy;
            using (var b = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(b))
                using (var edge = new ImageAttributes())
                {
                    edge.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY); // no dark seam at the edges
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    g.DrawImage(img, new Rectangle(0, 0, w, h), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, edge);
                }
                b.Save(copy, ImageFormat.Bmp);
            }
            return copy;
        }
    }

    // One random choice of everything a screensaver copy should look like. Screens can share one.
    class Look
    {
        public int Shape = -1; public string Summary = "", Wall, Textures;
        public readonly Dictionary<string, object> Values = new Dictionary<string, object>();
    }

    // Maze has these four built in, as numbers 3 to 6, and keeps shifting their colors while you walk. The picture
    // files with these names are still copies (for pipes and for looking at), so the maze uses the real ones.
    static readonly string[] Psychedelic = { "Psychedelic Swirls", "Psychedelic Blob", "Psychedelic Lightning", "Psychedelic Spirals" };

    static Look ChooseMaze()
    {
        var l = new Look(); int builtIn = 0;
        string[] surfaces = { "Wall", "Floor", "Ceiling" };
        for (int i = 0; i < 3; i++)
        {
            string name, file = PickPicture(surfaces[i], out name);
            int moving = file == null ? -1 : Array.IndexOf(Psychedelic, name);
            if (file == null || moving >= 0) builtIn |= 1 << i; // each bit means "use the built-in picture here"
            if (moving >= 0) l.Values["Def" + surfaces[i] + "Texture"] = 3 + moving;
            if (file != null && i == 0) l.Wall = lastPick["Wall"];
            l.Values[surfaces[i] + "TextureFile"] = file ?? ""; l.Values[surfaces[i] + "TextureOffset"] = 0;
            l.Summary += surfaces[i] + "=" + name + "  ";
        }
        l.Values["DefaultTextureEnable"] = builtIn;
        l.Values["Size"] = 100; // fill the window
        l.Values["RatCount"] = Math.Max(0, Math.Min(10, Options.Creatures)); // Maze has room for 10
        l.Values["Overlay"] = Options.MazeMap ? 1 : 0;
        return l;
    }

    static int SceneSeconds;
    static bool flower, pipes;
    static readonly string[] Joints = { "Elbow", "Ball", "Mixed", "Cycle" };
    static readonly Random rnd = new Random();
    static readonly string[] Shapes = { "Cube", "Tetrahedron", "Pyramids", "Cylinder", "Spring" };

    static bool Chance(int percent) { return rnd.Next(100) < percent; }

    // 0 = never, 1 = sometimes, 2 = always
    static bool Maybe(int setting, int percent) { return setting == 2 || setting == 1 && Chance(percent); }
    static int Between(int a, int b, int low, int high)
    {
        a = Math.Max(low, Math.Min(high, a)); b = Math.Max(low, Math.Min(high, b));
        return rnd.Next(Math.Min(a, b), Math.Max(a, b) + 1);
    }
    // One of the choices ticked in the settings. Bit 0 = the first one. None ticked counts as all.
    static int OneOf(int ticked, int count)
    {
        if ((ticked & ((1 << count) - 1)) == 0) ticked = -1;
        int pick; do pick = rnd.Next(count); while ((ticked >> pick & 1) == 0);
        return pick;
    }

    static Look ChooseFlower(List<int> avoid)
    {
        // Several at once: the first has the usual names, the others Geom1, Geom2 ... (see PipePics.c)
        var l = ChooseBox(avoid); int boxes = Between(Options.FlowersMin, Options.FlowersMax, 1, 10);
        var here = new List<int> { l.Shape };
        for (int i = 1; i < boxes; i++)
        {
            var one = ChooseBox(here); here.Add(one.Shape); if (here.Count == 5) here.Clear(); // all five used: start again
            foreach (var x in one.Values) l.Values[x.Key + i] = x.Value;
        }
        l.Values["Boxes"] = boxes; if (boxes > 1) l.Summary = boxes + " shapes, " + l.Summary + " first";
        return l;
    }
    static Look ChooseBox(List<int> avoid)
    {
        var l = new Look(); var v = l.Values;
        for (int i = 0; i < 40; i++) { l.Shape = OneOf(Options.FlowerShapes, 5); if (!avoid.Contains(l.Shape)) break; }
        bool spin = Maybe(Options.FlowerSpin, 75), bloom = Maybe(Options.FlowerBloom, 80);
        if (!spin && !bloom) { spin = Options.FlowerSpin > 0; bloom = Options.FlowerBloom > 0; } // frozen only if that is what was asked for
        v["Geom"] = l.Shape;
        v["ColorPick"] = 500 + OneOf(Options.FlowerColors, 3);       // checkerboard, per side, one color
        v["Smooth"] = Maybe(Options.FlowerSmooth, 50) ? 1 : 0;
        v["Slanted"] = Maybe(Options.FlowerSlanted, 50) ? 1 : 0;
        v["Cycle"] = Maybe(Options.FlowerCycle, 60) ? 1 : 0;
        v["Subdiv"] = Between(Options.FlowerDetailMin, Options.FlowerDetailMax, 1, 10);
        v["ImageSize"] = Between(Options.FlowerSizeMin, Options.FlowerSizeMax, 10, 100);
        v["Spin"] = spin ? 1 : 0;
        v["Bloom"] = bloom ? 1 : 0;
        v["TwoSided"] = Maybe(Options.FlowerTwoSided, 50) ? 0x408 : 0x404;
        l.Summary = Shapes[l.Shape];
        return l;
    }

    // Shape = joints, plus 4 when textured
    static Look ChoosePipes(List<int> avoid)
    {
        var l = new Look(); var v = l.Values;
        for (int i = 0; i < 40; i++) { l.Shape = OneOf(Options.PipeJoints, 4) + (Chance(Options.PipeTextured) ? 4 : 0); if (!avoid.Contains(l.Shape)) break; }
        bool textured = l.Shape >= 4;
        var files = textured ? ShufflePictures(Options.PipeOwnTexture ? PicturesPerScene : 1) : new List<string>();
        string file = files.Count > 0 ? files[0].Split('*')[0] : null; // none usable: Pipes' own picture
        l.Textures = string.Join("|", files.ToArray());
        v["Joint Type"] = l.Shape % 4;
        int few = Math.Max(1, Math.Min(10, Math.Min(Options.PipesMin, Options.PipesMax))), many = Math.Max(1, Math.Min(10, Math.Max(Options.PipesMin, Options.PipesMax)));
        v["PipesMin"] = few; v["PipesMax"] = many; // read by PIPX.dll, which picks a number between them for every scene
        v["MultiPipes"] = many > 1 ? 1 : 0;
        v["Textured"] = textured ? 1 : 0;
        v["Default Texture"] = file == null ? 1 : 0;
        v["Texture Name"] = file ?? "";
        v["Speed"] = Between(Options.PipeSpeedMin, Options.PipeSpeedMax, 1, 20);
        l.Summary = Joints[l.Shape % 4] + (textured ? " " + files.Count + " pictures" : " solid");
        return l;
    }

    // What a new copy should look like.
    static readonly Dictionary<string, Look> shared = new Dictionary<string, Look>();
    static Look Prepare(List<int> avoid, int round)
    {
        string key = (maze ? "maze" : flower ? "flower" : "pipes") + round; Look l = null;
        if (!Options.SameLook || !shared.TryGetValue(key, out l))
        {
            if (Options.SameLook) avoid.Clear();
            l = maze ? ChooseMaze() : flower ? ChooseFlower(avoid) : ChoosePipes(avoid);
            shared[key] = l;
        }
        return l;
    }

    const int PicturesPerScene = 24; // more than that and the first ones come round again

    static List<string> ShufflePictures(int most)
    {
        var all = ListPictures("Pipe"); var ready = new List<string>();
        if (all.Count == 0) foreach (var s in new[] { "Wall", "Floor", "Ceiling" }) all.AddRange(ListPictures(s));
        while (all.Count > 0 && ready.Count < most)
        {
            int i = rnd.Next(all.Count);
            try { string still = MakeUsable(all[i]), moves = Options.PipeAnimate ? Moving(all[i]) : null; ready.Add(moves == null ? still : still + "*" + moves); } catch { } // damaged or not really a picture: skip it
            all.RemoveAt(i);
        }
        return ready;
    }

    // One monitor's current scene. The next one loads in a window of its own behind it, then the two change places.
    // (In one window they would paint over each other: the screen flashed black for a moment.)
    class Scene
    {
        public string Kind; public int Screen; public Cover Cover, NextCover; public bool TruePixels; public Process Current, Next; public string Art, NextArt;
        public int Shape = -1, Round; public double Due; public double LaunchedAt, SeenAt, GoAt;
        public Turn Turn, NextTurn; // Maze only
    }
    // Lets one copy of Maze take over from another at the right moment; see takeTurns in MazePics.c.
    class Turn : IDisposable
    {
        static int count;
        public readonly string Name = "EveryScreenMaze_" + Process.GetCurrentProcess().Id + "_" + ++count;
        public readonly System.Threading.EventWaitHandle Go, Shown, Down;
        public Turn(bool go) { Go = Make("_go", go); Shown = Make("_shown", false); Down = Make("_down", false); }
        System.Threading.EventWaitHandle Make(string end, bool set) { return new System.Threading.EventWaitHandle(set, System.Threading.EventResetMode.ManualReset, Name + end); }
        public void Dispose() { Go.Close(); Shown.Close(); Down.Close(); }
    }
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    static Cover CoverBehind(Scene s)
    {
        IntPtr before = s.TruePixels ? SetThreadDpiAwarenessContext(new IntPtr(-4)) : IntPtr.Zero;
        var r = s.Cover.Area; var c = new Cover(r) { TopMost = false }; c.FormClosed += delegate { Application.ExitThread(); };
        for (int i = 0; i < 2; i++) SetWindowPos(c.Handle, s.Cover.Handle, r.X, r.Y, r.Width, r.Height, 0x50); // show it right behind, without taking the focus. Twice, as the first can change its scaling
        if (s.TruePixels) SetThreadDpiAwarenessContext(before);
        return c;
    }
    static void BringForward(Scene s)
    {
        if (s.NextCover == null) return;
        SetWindowPos(s.NextCover.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); // in front of everything
        if (GetForegroundWindow() == s.Cover.Handle) SetForegroundWindow(s.NextCover.Handle);
        ShowWindow(s.Cover.Handle, 0);
    }

    const double PrepareAfter = 10; // seconds into a maze, so it does not slow down the start

    // A maze runs until it is solved. The next one, with other pictures, waits behind it until the walls have sunk
    // into the floor, and then raises its own. Returns whether it is time to close the old one.
    static bool MazeTakesOver(Scene s, double now)
    {
        if (s.Next.HasExited) // could not start: try again later
        {
            children.Remove(s.Next); DropArt(s.NextArt); s.NextTurn.Dispose(); s.NextCover.Dispose(); s.NextCover = null; s.Next = null; s.NextTurn = null; s.NextArt = null; s.GoAt = 0; s.Due = now + 5;
            return false;
        }
        if (s.GoAt == 0 && (s.Current.HasExited || s.Turn.Down.WaitOne(0))) { s.GoAt = now; s.NextTurn.Go.Set(); }
        return s.GoAt > 0 && (s.NextTurn.Shown.WaitOne(0) || now - s.GoAt > 8);
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);

    // Switches everything below to "maze", "pipes" or "flower".
    // EveryScreenMaze.exe is ssmaze.scr with one byte changed (file offset 0x6504, 74 -> EB) so it
    // re-sends each picture when switching. Without that, current graphics drivers often draw the
    // ceiling picture on the walls. It lives next to this program or in MazeFolder\Program; the original is the fallback.
    // It also loads its graphics through MAZEPICS.dll (name changed at offset 0x153AC), which swaps
    // in the creatures, photos and floating text.
    // EveryScreenPipes.exe is sspipes.scr loading its graphics through PIPX.dll (see build-pipepics.sh),
    // which gives every pipe its own picture. With the original they all share one.
    // EveryScreenFlowerBox.exe is ssflwbox.scr with the same change. All three get their settings from Launch
    // through those helpers (see OwnSettings.h), so they need no saved settings and can start together.
    static void Use(string kind)
    {
        maze = kind == "maze"; flower = kind == "flower"; pipes = !maze && !flower;
        original = Path.Combine(Environment.SystemDirectory, maze ? "ssmaze.scr" : flower ? "ssflwbox.scr" : "sspipes.scr");
        foreach (string f in new[] { Application.StartupPath, Path.Combine(MazeFolder, "Program") })
        {
            string exe = Path.Combine(f, maze ? "EveryScreenMaze.exe" : flower ? "EveryScreenFlowerBox.exe" : "EveryScreenPipes.exe");
            if (File.Exists(exe) && File.Exists(Path.Combine(f, maze ? "MAZEPICS.dll" : "PIPX.dll"))) { original = exe; return; }
        }
    }

    // Called on every timer tick.
    static void StepScenes(List<Scene> scenes, double now, string log)
    {
        foreach (var s in scenes)
        {
            if (s.Next == null) continue;
            Use(s.Kind);
            if (maze && s.Current != null) { if (!MazeTakesOver(s, now)) continue; s.SeenAt = now - 3; }
            if (s.SeenAt == 0 && FindWindowEx((s.NextCover ?? s.Cover).Handle, IntPtr.Zero, null, null) != IntPtr.Zero) s.SeenAt = now;
            bool ready = s.SeenAt > 0 && now - s.SeenAt > 2.2; // it needs a moment to start drawing; until then the old one stays in front
            if (!ready && now - s.LaunchedAt < 6 && !s.Next.HasExited) continue;
            BringForward(s);
            if (s.Current != null) { try { if (!s.Current.HasExited) s.Current.Kill(); } catch { } children.Remove(s.Current); DropArt(s.Art); }
            if (s.NextCover != null) { s.Cover.Dispose(); s.Cover = s.NextCover; s.NextCover = null; }
            s.Art = s.NextArt; if (s.Turn != null) s.Turn.Dispose(); s.Turn = s.NextTurn; s.NextTurn = null; s.GoAt = 0;
            s.Current = s.Next; s.Next = null;
            s.Due = maze ? now + PrepareAfter : now + SceneSeconds * (Options.SameLook ? 1 : 0.95 + rnd.NextDouble() * 0.1);
        }
        foreach (var s in scenes)
        {
            if (now < s.Due || s.Next != null) continue;
            Use(s.Kind);
            var avoid = new List<int>();
            foreach (var o in scenes) if (o.Kind == s.Kind && o.Shape >= 0 && avoid.Count < 4 && !avoid.Contains(o.Shape)) avoid.Add(o.Shape);
            var look = Prepare(avoid, s.Round++); s.Shape = look.Shape;
            s.SeenAt = 0; s.LaunchedAt = now; if (maze) s.NextTurn = new Turn(s.Current == null);
            if (s.Current != null) s.NextCover = CoverBehind(s);
            s.Next = Launch("/p " + (s.NextCover ?? s.Cover).Handle.ToInt64(), look, true, s.NextTurn); s.NextArt = lastArt;
            if (log != null)
            {
                string all = ""; foreach (var v in look.Values) all += " " + v.Key + "=" + v.Value;
                File.AppendAllText(log, now.ToString("0.0") + "s screen" + s.Screen + " " + s.Kind + ": " + look.Summary + " |" + all + "\r\n");
            }
        }
    }

    static IntPtr job;
    static readonly List<Process> children = new List<Process>();
    static string original, lastArt;

    static Process Launch(string args, Look look, bool art, Turn turn = null)
    {
        lastArt = null;
        var si = new ProcessStartInfo(original, args) { UseShellExecute = false };
        var own = new System.Text.StringBuilder();
        foreach (var v in look.Values) own.Append(v.Key).Append('=').Append(v.Value is string ? "\"" + v.Value + "\"" : v.Value.ToString()).Append('\n');
        si.EnvironmentVariables["SAVER_SETTINGS"] = own.ToString(); // read by MAZEPICS.dll and PIPX.dll
        if (pipes) si.EnvironmentVariables["PIPES_TEXTURES"] = look.Textures ?? ""; // read by PIPX.dll, which gives each new pipe the next one
        if (maze) // both read by MAZEPICS.dll
        {
            string folder = lastArt = art ? StartArt(look.Wall) : null;
            if (folder != null) si.EnvironmentVariables["MAZE_ART"] = folder;
            if (turn != null) si.EnvironmentVariables["MAZE_TURN"] = turn.Name;
            int pace = Math.Max(10, Math.Min(100, Options.MazePace)), steps = (int)Math.Round(18.0 * pace / Math.Max(1, Options.MazeWalk));
            si.EnvironmentVariables["MAZE_TUNE"] = Math.Max(4, Math.Min(200, steps)) + "," + pace + "," + (Options.TextKind == 2 ? 1 : 0);
        }
        var p = Process.Start(si);
        AssignProcessToJobObject(job, p.Handle);
        children.Add(p);
        return p;
    }

    delegate IntPtr HookProc(int code, IntPtr msg, IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr msg, IntPtr data);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
    static readonly HookProc onMouse = MouseHook, onKey = KeyHook; // kept alive while hooked
    static bool wake, clickStarted;
    static int moved, lastMove;

    // While the screensaver is up, mouse and key input is held back so the waking click or key
    // press does not also land in whatever program is underneath. Nothing is recorded.
    static IntPtr MouseHook(int code, IntPtr msg, IntPtr data)
    {
        if (code < 0) return CallNextHookEx(IntPtr.Zero, code, msg, data);
        int m = msg.ToInt32();
        if (m == 0x200 && Options.WakeOnMove)
        {
            // The pointer is held still, so every event says how far it wanted to go. A nudge is not enough.
            Point at = Cursor.Position; int x = Marshal.ReadInt32(data), y = Marshal.ReadInt32(data, 4);
            if (Environment.TickCount - lastMove > 1000) moved = 0;
            lastMove = Environment.TickCount; moved += Math.Min(40, Math.Abs(x - at.X) + Math.Abs(y - at.Y));
            if (moved > 60) wake = true;
        }
        if (m == 0x201 || m == 0x204 || m == 0x207 || m == 0x20B) clickStarted = true;                 // button down
        if (clickStarted && (m == 0x202 || m == 0x205 || m == 0x208 || m == 0x20C)) wake = true;       // button up
        return new IntPtr(1);
    }
    static IntPtr KeyHook(int code, IntPtr msg, IntPtr data)
    {
        if (code < 0) return CallNextHookEx(IntPtr.Zero, code, msg, data);
        int m = msg.ToInt32();
        if (m != 0x100 && m != 0x104) return CallNextHookEx(IntPtr.Zero, code, msg, data); // key up: let it through
        wake = true;
        return new IntPtr(1);
    }
    static bool AnyKeyOrButtonDown()
    {
        for (int k = 1; k < 255; k++) if ((GetAsyncKeyState(k) & 0x8000) != 0) return true;
        return false;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct MONITORINFOEX
    {
        public int Size; public RECT Monitor, Work; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc p, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);

    // Where a monitor is in real pixels. Only right while the thread is set to real pixels.
    static Rectangle RealBounds(Screen s)
    {
        Rectangle found = s.Bounds;
        MonitorProc look = delegate(IntPtr m, IntPtr dc, IntPtr rect, IntPtr data)
        {
            var i = new MONITORINFOEX(); i.Size = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (GetMonitorInfo(m, ref i) && i.Device == s.DeviceName) found = Rectangle.FromLTRB(i.Monitor.L, i.Monitor.T, i.Monitor.R, i.Monitor.B);
            return true;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, look, IntPtr.Zero);
        GC.KeepAlive(look);
        return found;
    }

    class Cover : Form
    {
        public readonly Rectangle Area; public bool Quiet;
        protected override bool ShowWithoutActivation { get { return Quiet; } }
        public Cover(Rectangle r)
        {
            Area = r;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            ShowInTaskbar = false;
            TopMost = true;
            Bounds = r;
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Bounds = Area; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0) return; // ignore DPI-change resizing
            base.WndProc(ref m);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        // Pipes and Maze: deliberately not DPI-aware, so Windows stretches our window and
        // theirs together and each monitor is filled. FlowerBox is the opposite (see below).
        string me = Path.GetFileNameWithoutExtension(Application.ExecutablePath).ToLowerInvariant();
        bool random = !me.Contains("maze") && !me.Contains("flower") && !me.Contains("pipes"); // the usual case. A copy with one of those in its file name shows only that one
        Options.Load();
        SceneSeconds = Math.Max(1, Options.SceneMinutes) * 60;
        string[] kinds = { random ? "" : me.Contains("maze") ? "maze" : me.Contains("flower") ? "flower" : "pipes" };
        if (random) kinds = Options.RandomKinds();
        string kind = kinds[rnd.Next(kinds.Length)];
        Use(kind);
        if (args.Length == 0 || args[0].ToLowerInvariant().Replace('-', '/').StartsWith("/c") || args[0].ToLowerInvariant() == "/panel")
            return OptionsWindow.Open(args, random ? "" : kind);
        // FlowerBox drifts off the edge of monitors that use display scaling unless it runs at
        // true pixel size. It copies the scaling mode of the window it draws in, so set ours.
        // Random can have FlowerBox on only some monitors, so there it is set per window (see Cover).
        if (flower && !random) SetProcessDpiAwarenessContext(new IntPtr(-4));

        string mode = args[0].ToLowerInvariant();
        string arg = args.Length > 1 ? args[1] : "";
        int colon = mode.IndexOf(':');
        if (colon > 0) { arg = mode.Substring(colon + 1); mode = mode.Substring(0, colon); }
        mode = mode.Replace('-', '/');

        if (!File.Exists(original)) return 1;

        job = CreateJobObject(IntPtr.Zero, null);
        var lim = new EXTENDED_LIMITS();
        lim.Basic.LimitFlags = 0x2000; // children close when this program does
        SetInformationJobObject(job, 9, ref lim, Marshal.SizeOf(typeof(EXTENDED_LIMITS)));

        if (mode == "/p")
        {
            long h;
            if (!long.TryParse(arg, out h)) return 1;
            var pv = Launch("/p " + h, Prepare(new List<int>(), 0), false);
            pv.WaitForExit();
            return 0;
        }
        if (mode == "/s")
        {
            bool first;
            using (new System.Threading.Mutex(true, "EveryScreenSaverRunning", out first))
                if (first) Run(0, null, random, kinds); // never two at once
            return 0;
        }
        if (mode == "/t") { if (args.Length > 3) SceneSeconds = int.Parse(args[3]); if (args.Length > 4) Options.PhotoFolder = args[4]; if (args.Length > 5) testKinds = args[5].Split(','); Run(int.Parse(arg), args[2], random, kinds); return 0; }
        return 0;
    }

    static string[] testKinds;

    static void Run(int testSeconds, string folder, bool random, string[] kinds)
    {
        bool test = testSeconds > 0;
        // One picture or scene going wrong should not put an error box over the screensaver. Carry on with the rest.
        Application.ThreadException += (o, e) => { if (test) File.AppendAllText(Path.Combine(folder, "error.txt"), e.Exception + "\r\n"); };
        Application.EnableVisualStyles();
        var covers = new List<Cover>();
        var scenes = new List<Scene>();
        string one = Options.SameSaver ? kinds[rnd.Next(kinds.Length)] : null;
        foreach (var s in Screen.AllScreens)
        {
            string kind = testKinds != null ? testKinds[covers.Count % testKinds.Length] : one ?? kinds[rnd.Next(kinds.Length)];
            if (random && testKinds == null) kind = Options.KindFor(s.DeviceName) ?? kind;
            bool truePixels = random && kind == "flower"; // this window alone works in real pixels
            IntPtr before = truePixels ? SetThreadDpiAwarenessContext(new IntPtr(-4)) : IntPtr.Zero;
            var area = truePixels ? RealBounds(s) : s.Bounds;
            if (test) { var w = Screen.PrimaryScreen.WorkingArea; area = new Rectangle(w.Right - 330 * (covers.Count + 1), w.Bottom - 190, 320, 180); } // tests never take over the screen: small windows in the corner
            var c = new Cover(area) { Quiet = test };
            c.FormClosed += delegate { Application.ExitThread(); };
            covers.Add(c);
            c.Show();
            if (truePixels) SetThreadDpiAwarenessContext(before);
            if (kind != "black") scenes.Add(new Scene { Cover = c, TruePixels = truePixels, Kind = kind, Screen = covers.Count });
        }
        if (!test) Cursor.Hide();
        int shot = 0;

        var start = Stopwatch.StartNew();
        Point origin = Cursor.Position;
        IntPtr mouseHook = IntPtr.Zero, keyHook = IntPtr.Zero;
        bool hooked = false;
        if (!test)
        {
            // Park the pointer on the bottom edge, where it is out of sight
            var b = Screen.PrimaryScreen.Bounds;
            Cursor.Position = new Point(b.Left + b.Width / 2, b.Bottom - 1);
        }
        var timer = new Timer { Interval = 50 };
        timer.Tick += delegate
        {
            StepScenes(scenes, start.Elapsed.TotalSeconds, test ? Path.Combine(folder, "log.txt") : null);
            if (test)
            {
                bool done = start.Elapsed.TotalSeconds >= testSeconds;
                if (!done && start.Elapsed.TotalSeconds < (shot + 1) * SceneSeconds) return;
                shot++;
                if (done) { timer.Stop(); Application.ExitThread(); } // even if the picture fails, as it does while the PC is locked
                IntPtr oldContext = SetThreadDpiAwarenessContext(new IntPtr(-4)); // measure in real pixels
                foreach (var sc in scenes) covers[sc.Screen - 1] = sc.Cover;
                for (int i = 0; i < covers.Count; i++)
                {
                    RECT r; GetWindowRect(covers[i].Handle, out r);
                    var b = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
                    using (var bmp = new Bitmap(b.Width, b.Height))
                    {
                        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                        using (var small = new Bitmap(bmp))
                            small.Save(Path.Combine(folder, "shot" + shot + "_screen" + (i + 1) + "_" + b.Width + "x" + b.Height + ".png"), ImageFormat.Png);
                    }
                }
                SetThreadDpiAwarenessContext(oldContext);
                return;
            }
            if (start.ElapsedMilliseconds < 700) return; // ignore the click on Preview that started us
            if (!hooked)
            {
                hooked = true;
                mouseHook = SetWindowsHookEx(14, onMouse, GetModuleHandle(null), 0);
                keyHook = SetWindowsHookEx(13, onKey, GetModuleHandle(null), 0);
            }
            if ((mouseHook == IntPtr.Zero || keyHook == IntPtr.Zero) && AnyKeyOrButtonDown()) wake = true;
            if (wake) { timer.Stop(); Application.ExitThread(); }
        };
        timer.Start();
        Application.Run();
        if (mouseHook != IntPtr.Zero) UnhookWindowsHookEx(mouseHook);
        if (keyHook != IntPtr.Zero) UnhookWindowsHookEx(keyHook);
        if (!test) Cursor.Position = origin;
        foreach (var p in children) { try { if (!p.HasExited) { p.Kill(); p.WaitForExit(1000); } } catch { } }
        CleanUpArt();
    }
}
