// Prepares the pictures that MAZEPICS.dll swaps into 3D Maze: creatures, photos and floating text.
// They are written as plain pixels to a temporary folder, which is deleted when the screensaver closes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

static partial class Program
{
    const int PhotosPerMonitor = 12, LinesPerMonitor = 12, MaxCreatures = 40;
    const int Waiting = 4; // of each kind, ready for MAZEPICS.dll, which deletes the ones it has read
    static readonly string ArtBase = Path.Combine(Path.GetTempPath(), "EveryScreenMazeArt");
    static string artRoot;
    static volatile bool artStop;
    static readonly List<Thread> artThreads = new List<Thread>();
    static readonly object photoLock = new object();
    static List<string> photos; // shared, already shuffled, each used once before repeating
    static int nextPhoto;

    static int artCount;
    static string StartArt(string wall)
    {
        try
        {
            if (artRoot == null)
            {
                if (Directory.Exists(ArtBase)) foreach (string old in Directory.GetDirectories(ArtBase)) // left by a run that was cut short
                {
                    int id; bool alive = false;
                    if (int.TryParse(Path.GetFileName(old), out id)) try { alive = !Process.GetProcessById(id).HasExited && id != Process.GetCurrentProcess().Id; } catch { }
                    if (!alive) try { Directory.Delete(old, true); } catch { }
                }
                artRoot = Path.Combine(ArtBase, Process.GetCurrentProcess().Id.ToString());
            }
            string folder = Path.Combine(artRoot, "maze" + ++artCount);
            Directory.CreateDirectory(folder);
            int seed = rnd.Next();
            var t = new Thread(() => { try { MakeArt(folder, wall, new Random(seed)); } catch { }
                try { if (!artStop) File.WriteAllText(Path.Combine(folder, "done"), ""); } catch { } }) // tells MAZEPICS.dll nothing more is coming
                { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            artThreads.Add(t); t.Start();
            return folder;
        }
        catch { return null; } // Maze then shows its own rat, picture and sign
    }

    // For a maze that was replaced by a new one. Its thread stops when the folder is gone.
    static void DropArt(string folder) { if (folder != null) for (int i = 0; i < 3 && Directory.Exists(folder); i++) try { Directory.Delete(folder, true); } catch { Thread.Sleep(20); } }
    static bool Full(string folder, string prefix) { return Directory.GetFiles(folder, prefix + "_*.raw").Length >= Waiting; }

    static void CleanUpArt()
    {
        artStop = true;
        foreach (var t in artThreads) t.Join(1500);
        if (artRoot != null) for (int i = 0; i < 5 && Directory.Exists(artRoot); i++) try { Directory.Delete(artRoot, true); } catch { Thread.Sleep(100); }
    }

    static void Shuffle<T>(List<T> l, Random r) { for (int i = l.Count - 1; i > 0; i--) { int j = r.Next(i + 1); T x = l[i]; l[i] = l[j]; l[j] = x; } }

    static void MakeArt(string folder, string wall, Random r)
    {
        var creatures = new List<string>(); string cf = Options.Path("CreatureFolder");
        if (Options.CreatureKind == 0 && Directory.Exists(cf)) foreach (string f in Directory.GetFiles(cf)) if (IsPicture(f)) creatures.Add(f);
        Shuffle(creatures, r);
        var lines = new List<string>(); string tf = Options.Path("TextFile");
        if (Options.TextKind == 0 && File.Exists(tf)) foreach (string l in File.ReadAllLines(tf)) if (l.Trim().Length > 0) lines.Add(l.Trim().Length > 120 ? l.Trim().Substring(0, 120) : l.Trim());
        Shuffle(lines, r);

        int c = 0, t = 0, p = Options.PhotoKind == 0 ? 0 : PhotosPerMonitor, ci = 0;
        int quality = Math.Max(0, Math.Min(4, Options.PhotoQuality)), beast = Math.Max(0, Math.Min(4, Options.CreatureQuality));
        int photoSize = new[] { 2048, 1024, 512, 1024, 1024 }[quality], photoDots = new[] { 0, 0, 0, 160, 72 }[quality];
        Bitmap wallPic = null; try { if (wall != null) using (var w = new Bitmap(wall)) wallPic = Resized(w, photoSize, photoSize); } catch { }
        // Take turns so there is something of each kind early on
        while (!artStop && Directory.Exists(folder) && (c < MaxCreatures && ci < creatures.Count || t < Math.Min(lines.Count, LinesPerMonitor) || p < PhotosPerMonitor))
        {
            bool idle = true;
            if (c < MaxCreatures && ci < creatures.Count && !Full(folder, "rat"))
            {
                idle = false;
                try { using (var b = Load(creatures[ci++])) using (var s = Creature(b, beast)) using (var pad = Padded(s)) WriteRaw(pad, (double)s.Width / s.Height, s.Width, s.Height, beast >= 3, folder, "rat", c++); } catch { }
            }
            if (t < Math.Min(lines.Count, LinesPerMonitor) && !Full(folder, "txt"))
            {
                idle = false;
                try { using (var b = DrawText(lines[t], r)) WriteRaw(b, folder, "txt", t); t++; } catch { lines.RemoveAt(t); }
            }
            if (p < PhotosPerMonitor && !Full(folder, "pic"))
            {
                idle = false;
                string f = NextPhoto(r);
                if (f == null) { p = PhotosPerMonitor; continue; }
                try
                {
                    using (var b = Load(f))
                    {
                        if (b.Width < 80 || b.Height < 80) throw new Exception("too small");
                        using (var dots = photoDots > 0 ? LikeTheRat(b, photoDots) : null)
                        using (var s = Options.PhotoFrames ? Framed(dots ?? b, wallPic, photoSize, dots != null) : Resized(dots ?? b, photoSize, photoSize, dots != null))
                            WriteRaw(s, 1, photoSize, photoSize, dots != null, folder, "pic", p++);
                    }
                }
                catch { }
            }
            if (idle) Thread.Sleep(100);
        }
        if (wallPic != null) wallPic.Dispose();
    }

    static Bitmap Creature(Bitmap b, int quality)
    {
        if (quality >= 3) return LikeTheRat(b, quality == 3 ? RatDots : 80);
        double k = Math.Min(1, new[] { 2048.0, 512, 256 }[quality] / Math.Max(b.Width, b.Height));
        return Resized(b, Math.Max(1, (int)Math.Round(b.Width * k)), Math.Max(1, (int)Math.Round(b.Height * k)));
    }

    static bool IsPicture(string f) { return Array.IndexOf(new[] { ".bmp", ".png", ".jpg", ".jpeg", ".gif" }, Path.GetExtension(f).ToLowerInvariant()) >= 0; }

    // Everything in the Pictures folder and its subfolders, except files that only exist in the cloud
    static string NextPhoto(Random r)
    {
        lock (photoLock)
        {
            if (photos == null)
            {
                photos = new List<string>(); var todo = new Queue<string>(); todo.Enqueue(Options.Path("PhotoFolder"));
                while (todo.Count > 0 && photos.Count < 50000 && !artStop)
                {
                    string d = todo.Dequeue(); if (string.IsNullOrEmpty(d)) continue;
                    try
                    {
                        foreach (var f in new DirectoryInfo(d).GetFiles()) if (IsPicture(f.Name) && ((int)f.Attributes & 0x401006) == 0 && f.Length < 60000000) photos.Add(f.FullName);
                        if (Options.PhotoSubfolders) foreach (var s in new DirectoryInfo(d).GetDirectories()) if ((s.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0) todo.Enqueue(s.FullName);
                    }
                    catch { }
                }
                Shuffle(photos, r);
            }
            if (photos.Count == 0 || nextPhoto >= photos.Count * 2) return null; // twice round is plenty, and stops if none can be read
            return photos[nextPhoto++ % photos.Count];
        }
    }

    static Bitmap Load(string path)
    {
        var b = new Bitmap(new MemoryStream(File.ReadAllBytes(path)));
        try // phone photos store which way up they are
        {
            if (Array.IndexOf(b.PropertyIdList, 0x0112) >= 0)
                switch (BitConverter.ToUInt16(b.GetPropertyItem(0x0112).Value, 0))
                {
                    case 2: b.RotateFlip(RotateFlipType.RotateNoneFlipX); break; case 3: b.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                    case 4: b.RotateFlip(RotateFlipType.Rotate180FlipX); break; case 5: b.RotateFlip(RotateFlipType.Rotate90FlipX); break;
                    case 6: b.RotateFlip(RotateFlipType.Rotate90FlipNone); break; case 7: b.RotateFlip(RotateFlipType.Rotate270FlipX); break;
                    case 8: b.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                }
        }
        catch { }
        return b;
    }

    static void DrawInto(Graphics g, Image img, Rectangle to)
    {
        using (var edge = new ImageAttributes()) { edge.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(img, to, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, edge); }
    }
    static Bitmap Resized(Image img, int w, int h, bool blocky = false)
    {
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) { g.InterpolationMode = blocky ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; DrawInto(g, img, new Rectangle(0, 0, w, h)); }
        return b;
    }

    // The photo in a gold frame, hanging on this maze's own wall
    static Bitmap Framed(Image photo, Bitmap wall, int size, bool blocky)
    {
        const int N = 512, border = 20; var b = new Bitmap(size, size, PixelFormat.Format32bppArgb); // laid out as if 512 wide, then scaled
        using (var g = Graphics.FromImage(b))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(70, 62, 56)); if (wall != null) g.DrawImageUnscaled(wall, 0, 0);
            g.ScaleTransform(size / (float)N, size / (float)N);
            double k = Math.Min((N * 0.86 - border * 2) / photo.Width, (N * 0.86 - border * 2) / photo.Height); int w = Math.Max(60, (int)(photo.Width * k)), h = Math.Max(60, (int)(photo.Height * k));
            var r = new Rectangle((N - w) / 2, (N - h) / 2, w, h); var f = Rectangle.Inflate(r, border, border);
            for (int i = 14; i > 0; i--) using (var s = new SolidBrush(Color.FromArgb(14, 0, 0, 0))) g.FillRectangle(s, f.X - i + 8, f.Y - i + 12, f.Width + i * 2, f.Height + i * 2);
            using (var gold = new LinearGradientBrush(f, Color.FromArgb(246, 214, 126), Color.FromArgb(146, 96, 28), 50f)) g.FillRectangle(gold, f);
            using (var hi = new Pen(Color.FromArgb(255, 244, 196), 3)) g.DrawRectangle(hi, f.X + 2, f.Y + 2, f.Width - 4, f.Height - 4);
            using (var lo = new Pen(Color.FromArgb(96, 58, 14), 5)) g.DrawRectangle(lo, r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6);
            using (var mid = new Pen(Color.FromArgb(190, 138, 50), 3)) g.DrawRectangle(mid, f.X + border / 2, f.Y + border / 2, f.Width - border, f.Height - border);
            g.FillRectangle(Brushes.White, r); if (blocky) g.InterpolationMode = InterpolationMode.NearestNeighbor;
            DrawInto(g, photo, r);
        }
        return b;
    }

    // Chunky multicolored 3D letters, in the spirit of the original OpenGL sign
    static Bitmap DrawText(string text, Random r)
    {
        var rows = new List<string>(); int wrap = Math.Max(12, (int)Math.Ceiling(Math.Sqrt(text.Length * 3.2))); string row = "";
        foreach (string word in text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)) { if (row.Length > 0 && row.Length + 1 + word.Length > wrap) { rows.Add(row); row = word; } else row = row.Length == 0 ? word : row + " " + word; }
        if (row.Length > 0) rows.Add(row);
        int[] colors = { 0xFF2A2A, 0x22D62E, 0x2E5BFF, 0xFF8A1E, 0xFFE21E, 0xE63CF0, 0x1FD8E0 }; int next = r.Next(colors.Length); const float size = 150; const int deep = 16;
        using (var letters = new GraphicsPath())
        {
            FontFamily family = FontFamily.GenericSerif; foreach (string n in new[] { "Cooper Black", "Rockwell Extra Bold", "Arial Black", "Arial" }) try { family = new FontFamily(n); break; } catch { }
            var glyphs = new List<KeyValuePair<GraphicsPath, Color>>(); float y = 0, widest = 0; var widths = new List<float>(); var perRow = new List<int>();
            using (var probe = new Bitmap(1, 1)) using (var g = Graphics.FromImage(probe)) using (var font = new Font(family, size, FontStyle.Bold, GraphicsUnit.Pixel)) using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces })
            {
                foreach (string line in rows)
                {
                    float x = 0; int count = 0; var e = System.Globalization.StringInfo.GetTextElementEnumerator(line);
                    while (e.MoveNext())
                    {
                        string ch = e.GetTextElement(); float w = g.MeasureString(ch, font, new PointF(0, 0), sf).Width;
                        if (ch != " ") { var p = new GraphicsPath(); p.AddString(ch, family, (int)FontStyle.Bold, size, new PointF(x, y), sf); int c = colors[next++ % colors.Length]; glyphs.Add(new KeyValuePair<GraphicsPath, Color>(p, Color.FromArgb(255, (c >> 16) & 255, (c >> 8) & 255, c & 255))); count++; }
                        x += w + 3;
                    }
                    widths.Add(x); perRow.Add(count); widest = Math.Max(widest, x); y += size * 1.02f;
                }
            }
            int gi = 0; var all = RectangleF.Empty; bool first = true;
            for (int i = 0; i < rows.Count; i++) for (int k = 0; k < perRow[i]; k++)
            {
                using (var m = new Matrix()) { m.Translate((widest - widths[i]) / 2, 0); glyphs[gi].Key.Transform(m); }
                var bb = glyphs[gi++].Key.GetBounds(); if (bb.Width > 0) { all = first ? bb : RectangleF.Union(all, bb); first = false; }
            }
            if (first) throw new Exception("nothing to draw");
            float scale = Math.Min(1, 900f / (all.Width + deep + 12)); var b = new Bitmap(Math.Max(8, (int)((all.Width + deep + 12) * scale)), Math.Max(8, (int)((all.Height + deep + 12) * scale)), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.ScaleTransform(scale, scale); g.TranslateTransform(5 - all.X, 5 - all.Y);
                foreach (var gl in glyphs)
                {
                    for (int i = deep; i > 0; i--) { var st = g.Save(); g.TranslateTransform(i, i); double k = 0.30 + 0.22 * (deep - i) / deep; using (var side = new SolidBrush(Color.FromArgb(255, (int)(gl.Value.R * k), (int)(gl.Value.G * k), (int)(gl.Value.B * k)))) g.FillPath(side, gl.Key); g.Restore(st); }
                    var bb = gl.Key.GetBounds(); bb.Inflate(1, 1);
                    using (var face = new LinearGradientBrush(bb, Color.FromArgb(255, (gl.Value.R + 255) / 2, (gl.Value.G + 255) / 2, (gl.Value.B + 255) / 2), gl.Value, 90f)) g.FillPath(face, gl.Key);
                    using (var rim = new Pen(Color.FromArgb(120, 255, 255, 255), 2)) g.DrawPath(rim, gl.Key); gl.Key.Dispose();
                }
            }
            return b;
        }
    }

    // Maze's own rat is a photo 256 dots wide, with 130 speckled colors and hard edges. Give every creature that look.
    const int RatDots = 256, RatColors = 100;
    static Bitmap LikeTheRat(Bitmap b, int most)
    {
        double k = Math.Min(1, (double)most / Math.Max(b.Width, b.Height));
        int w = Math.Max(1, (int)Math.Round(b.Width * k)), h = Math.Max(1, (int)Math.Round(b.Height * k));
        // Halve big pictures step by step first, so fine fur does not turn to noise
        Bitmap s = Resized(b, b.Width, b.Height);
        while (s.Width >= w * 2 && s.Height >= h * 2) { var half = Resized(s, s.Width / 2, s.Height / 2); s.Dispose(); s = half; }
        if (s.Width != w || s.Height != h) { var last = Resized(s, w, h); s.Dispose(); s = last; }
        var d = s.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb); var p = new byte[w * h * 4]; Marshal.Copy(d.Scan0, p, 0, p.Length);
        bool soft = false; var dots = new List<int>();
        for (int i = 0; i < p.Length; i += 4) { if (p[i + 3] != 0 && p[i + 3] != 255) soft = true; p[i + 3] = (byte)(p[i + 3] >= 128 ? 255 : 0); if (p[i + 3] == 0) p[i] = p[i + 1] = p[i + 2] = 0; else dots.Add(i); }
        if ((soft || k < 1 || !FewColors(p)) && dots.Count > 0)
        {
            var sharp = (byte[])p.Clone(); // a little crisper, like an old scan
            foreach (int i in dots) { int x = i / 4 % w, y = i / 4 / w; if (x == 0 || y == 0 || x == w - 1 || y == h - 1 || p[i - 1] == 0 || p[i + 7] == 0 || p[i - w * 4 + 3] == 0 || p[i + w * 4 + 3] == 0) continue;
                for (int c = 0; c < 3; c++) sharp[i + c] = ToByte(p[i + c] + 0.35 * (p[i + c] - (p[i + c - 4] + p[i + c + 4] + p[i + c - w * 4] + p[i + c + w * 4]) / 4.0)); }
            Speckle(sharp, w, h, Palette(sharp, dots, RatColors)); p = sharp;
        }
        Marshal.Copy(p, 0, d.Scan0, p.Length); s.UnlockBits(d); return s;
    }
    static byte ToByte(double v) { return (byte)(v < 0 ? 0 : v > 255 ? 255 : v + 0.5); }
    static bool FewColors(byte[] p) { var seen = new HashSet<int>(); for (int i = 0; i < p.Length; i += 4) if (p[i + 3] != 0 && seen.Add(p[i] | p[i + 1] << 8 | p[i + 2] << 16) && seen.Count > 256) return false; return true; }

    // Picks the colors that suit the picture best, by repeatedly splitting the widest group in two
    static List<int[]> Palette(byte[] p, List<int> dots, int wanted)
    {
        var groups = new List<List<int>> { new List<int>(dots) };
        while (groups.Count < wanted)
        {
            int pick = -1, channel = 0; double most = 0;
            for (int g = 0; g < groups.Count; g++) for (int c = 0; c < 3; c++) { int lo = 255, hi = 0; foreach (int i in groups[g]) { if (p[i + c] < lo) lo = p[i + c]; if (p[i + c] > hi) hi = p[i + c]; } double score = (hi - lo) * Math.Sqrt(Math.Sqrt(groups[g].Count)); if (hi > lo && score > most) { most = score; pick = g; channel = c; } }
            if (pick < 0) break;
            var all = groups[pick]; int ch = channel; all.Sort((a, b) => p[a + ch].CompareTo(p[b + ch])); int mid = all.Count / 2;
            groups[pick] = all.GetRange(0, mid); groups.Add(all.GetRange(mid, all.Count - mid));
        }
        var colors = new List<int[]>();
        foreach (var g in groups) { if (g.Count == 0) continue; long r0 = 0, r1 = 0, r2 = 0; foreach (int i in g) { r0 += p[i]; r1 += p[i + 1]; r2 += p[i + 2]; } colors.Add(new[] { Coarse(r0 / g.Count), Coarse(r1 / g.Count), Coarse(r2 / g.Count) }); }
        return colors;
    }
    static int Coarse(long v) { return (int)Math.Min(255, (v + 8) / 17 * 17); } // 16 steps per color, as on old displays

    // Uses only those colors, passing each dot's error on to its neighbors: the grainy look of old pictures
    static void Speckle(byte[] p, int w, int h, List<int[]> colors)
    {
        var err = new double[(w + 2) * (h + 1) * 3];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = (y * w + x) * 4, e = (y * (w + 2) + x + 1) * 3; if (p[i + 3] == 0) continue;
            var want = new double[3]; for (int c = 0; c < 3; c++) want[c] = p[i + c] + err[e + c];
            int[] best = null; double least = double.MaxValue;
            foreach (var q in colors) { double a = want[0] - q[0], b = want[1] - q[1], r = want[2] - q[2], dist = a * a * 0.6 + b * b * 1.6 + r * r; if (dist < least) { least = dist; best = q; } }
            for (int c = 0; c < 3; c++)
            {
                double off = Math.Max(-48, Math.Min(48, want[c] - best[c])); p[i + c] = (byte)best[c]; int below = e + (w + 2) * 3 + c;
                err[e + 3 + c] += off * 7 / 16; err[below - 3] += off * 3 / 16; err[below] += off * 5 / 16; err[below + 3] += off / 16;
            }
        }
    }
    // Old OpenGL needs power-of-two sides; leave empty space rather than stretch, to keep every dot
    static Bitmap Padded(Bitmap s)
    {
        int w = 8, h = 8; while (w < s.Width) w *= 2; while (h < s.Height) h *= 2;
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) { g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(s, new Rectangle(0, h - s.Height, s.Width, s.Height), 0, 0, s.Width, s.Height, GraphicsUnit.Pixel); }
        return b;
    }

    static int PowerUp(int n) { int p = 32; while (p < 512 && p < n * 0.8) p *= 2; return p; }

    // Old OpenGL needs power-of-two sides, so pictures are stretched to fit and their true shape is noted
    static void WriteRaw(Bitmap original, string folder, string prefix, int n)
    {
        using (var b = Resized(original, PowerUp(original.Width), PowerUp(original.Height))) WriteRaw(b, (double)original.Width / original.Height, b.Width, b.Height, false, folder, prefix, n);
    }
    static void WriteRaw(Bitmap b, double shape, int usedW, int usedH, bool blocky, string folder, string prefix, int n)
    {
        int w = b.Width, h = b.Height; var src = new byte[w * h * 4]; var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); Marshal.Copy(d.Scan0, src, 0, src.Length); b.UnlockBits(d);
        // Give see-through pixels next to the picture its color, so edges do not get a dark outline
        for (int pass = 0; pass < 6; pass++)
        {
            var fill = new List<int>(); Func<int, bool> solid = i => src[i + 3] != 0 || src[i] + src[i + 1] + src[i + 2] != 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; if (solid(i)) continue; int from = x > 0 && solid(i - 4) ? i - 4 : x < w - 1 && solid(i + 4) ? i + 4 : y > 0 && solid(i - w * 4) ? i - w * 4 : y < h - 1 && solid(i + w * 4) ? i + w * 4 : -1; if (from >= 0) { fill.Add(i); fill.Add(from); } }
            if (fill.Count == 0) break;
            for (int i = 0; i < fill.Count; i += 2) { src[fill[i]] = src[fill[i + 1]]; src[fill[i] + 1] = src[fill[i + 1] + 1]; src[fill[i] + 2] = src[fill[i + 1] + 2]; }
        }
        var o = new byte[src.Length + 24]; BitConverter.GetBytes(w).CopyTo(o, 0); BitConverter.GetBytes(h).CopyTo(o, 4); BitConverter.GetBytes((int)(shape * 1000)).CopyTo(o, 8); BitConverter.GetBytes(usedW).CopyTo(o, 12); BitConverter.GetBytes(usedH).CopyTo(o, 16); BitConverter.GetBytes(blocky ? 1 : 0).CopyTo(o, 20);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = (y * w + x) * 4, q = 24 + ((h - 1 - y) * w + x) * 4; o[q] = src[i + 2]; o[q + 1] = src[i + 1]; o[q + 2] = src[i]; o[q + 3] = src[i + 3]; }
        string path = Path.Combine(folder, prefix + "_" + n.ToString("00") + ".raw"), tmp = path + ".tmp";
        using (File.Create(tmp)) { } File.SetAttributes(tmp, FileAttributes.Temporary); // hint: keep in memory rather than on the disk
        using (var f = new FileStream(tmp, FileMode.Open, FileAccess.Write)) f.Write(o, 0, o.Length);
        File.Move(tmp, path);
    }
}
