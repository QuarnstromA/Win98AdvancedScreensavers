// Turns moving GIFs and the color-shifting "Psychedelic ..." pictures into files PIPX.dll can play on pipes.
// They are kept in the temporary folder, so each one is prepared only once.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

static partial class Program
{
    static readonly Queue<string[]> gifs = new Queue<string[]>();
    static readonly HashSet<string> seenGifs = new HashSet<string>();
    static Thread gifThread;

    // Where the moving version is, or will be shortly. Null = this picture does not move.
    static string Moving(string path)
    {
        bool gif = path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
        bool colors = path.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(path).StartsWith("Psychedelic", StringComparison.OrdinalIgnoreCase);
        if (!gif && !colors) return null;
        string folder = Path.Combine(Path.GetTempPath(), "EveryScreenMaze"); Directory.CreateDirectory(folder);
        string to = Path.Combine(folder, ((uint)path.ToLowerInvariant().GetHashCode()).ToString("x8") + "_" + File.GetLastWriteTimeUtc(path).Ticks.ToString("x") + ".move");
        if (File.Exists(to)) return to;
        if (colors) return ShiftingColors(path, to) ? to : null;
        lock (gifs) // these take a moment, and the screensaver should not wait for them
        {
            if (!seenGifs.Add(to)) return to;
            gifs.Enqueue(new[] { path, to });
            if (gifThread == null) { gifThread = new Thread(PrepareGifs) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; gifThread.Start(); }
        }
        return to;
    }

    static void PrepareGifs()
    {
        while (true)
        {
            string[] job;
            lock (gifs) { if (gifs.Count == 0) { gifThread = null; return; } job = gifs.Dequeue(); }
            try { Frames(job[0], job[1]); } catch { }
        }
    }

    static void WriteMoving(string to, Action<BinaryWriter> fill)
    {
        string tmp = to + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp";
        try { using (var w = new BinaryWriter(File.Create(tmp))) fill(w); if (!File.Exists(to)) File.Move(tmp, to); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    // Only 256-color pictures can shift their colors
    static bool ShiftingColors(string path, string to)
    {
        using (var b = new Bitmap(path))
        {
            if (b.PixelFormat != PixelFormat.Format8bppIndexed || b.Width > 1024 || b.Height > 1024 || PowerOfTwo(b.Width) != b.Width || PowerOfTwo(b.Height) != b.Height) return false;
            var colors = b.Palette.Entries; if (colors.Length != 256) return false;
            WriteMoving(to, w =>
            {
                w.Write(1); w.Write(b.Width); w.Write(b.Height); w.Write(256);
                foreach (var c in colors) w.Write(c.ToArgb());
                var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format8bppIndexed); var row = new byte[b.Width];
                for (int y = 0; y < b.Height; y++) { Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + y * d.Stride), row, 0, row.Length); w.Write(row); }
                b.UnlockBits(d);
            });
            return true;
        }
    }

    static void Frames(string path, string to)
    {
        using (var g = new Bitmap(new MemoryStream(File.ReadAllBytes(path))))
        {
            int n = g.GetFrameCount(FrameDimension.Time); if (n < 2) return;
            int width = Math.Min(256, PowerOfTwo(g.Width)), height = Math.Min(256, PowerOfTwo(g.Height));
            int keep = Math.Min(n, Math.Min(256, 12000000 / (width * height * 4))); // long ones skip frames, so they don't take too much memory
            byte[] delays = null; try { delays = g.GetPropertyItem(0x5100).Value; } catch { }
            var ends = new int[keep]; int time = 0; var pictures = new List<byte[]>();
            for (int i = 0; i < n; i++)
            {
                int ms = delays != null && delays.Length >= (i + 1) * 4 ? BitConverter.ToInt32(delays, i * 4) * 10 : 100;
                time += ms < 20 ? 100 : Math.Min(ms, 60000); // as browsers do for GIFs without a sensible speed
                int slot = (int)((long)i * keep / n); ends[slot] = time;
                g.SelectActiveFrame(FrameDimension.Time, i); // in order: each one builds on the one before
                if (pictures.Count > slot) continue;
                using (var flat = new Bitmap(g.Width, g.Height, PixelFormat.Format32bppArgb))
                {
                    using (var on = Graphics.FromImage(flat)) { on.Clear(Color.Black); on.DrawImage(g, new Rectangle(0, 0, g.Width, g.Height)); }
                    using (var s = Resized(flat, width, height))
                    {
                        var d = s.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var p = new byte[width * height * 4];
                        Marshal.Copy(d.Scan0, p, 0, p.Length); s.UnlockBits(d); pictures.Add(p);
                    }
                }
            }
            WriteMoving(to, w => { w.Write(2); w.Write(width); w.Write(height); w.Write(keep); foreach (int e in ends) w.Write(e); foreach (var p in pictures) w.Write(p); });
        }
    }
}
