// Builds the mythical maze creatures out of real animal photos. Usage: MakeMythical.exe <parts folder> <output folder>
// Compile together with MakeCreatures.cs (its Art class shades the horns and antlers): csc /main:Mythical ...
using System; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.IO; using System.Runtime.InteropServices;
static class Mythical
{
    static string parts;
    static Bitmap Get(string n, bool flip) { Bitmap b; using (var s = new Bitmap(Path.Combine(parts, n + ".png"))) b = new Bitmap(s); if (flip) b.RotateFlip(RotateFlipType.RotateNoneFlipX); return b; }
    static Graphics On(Bitmap b) { var g = Graphics.FromImage(b); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; return g; }
    // Keeps only what is inside the outline, with a soft edge
    static Bitmap Inside(Bitmap s, int soft, params float[] p)
    {
        var q = new PointF[p.Length / 2]; for (int i = 0; i < q.Length; i++) q[i] = new PointF(p[i * 2], p[i * 2 + 1]);
        int w = s.Width, h = s.Height; var m = new Bitmap(w, h, PixelFormat.Format32bppArgb); using (var g = On(m)) { g.Clear(Color.Black); g.FillClosedCurve(Brushes.White, q, FillMode.Winding, 0.3f); }
        var a = Px(m); var v = new float[w * h]; for (int i = 0; i < v.Length; i++) v[i] = a[i * 4];
        for (int pass = 0; pass < 2; pass++) { v = Blur(v, w, h, soft, true); v = Blur(v, w, h, soft, false); }
        var b = Px(s); for (int i = 0; i < v.Length; i++) b[i * 4 + 3] = (byte)(b[i * 4 + 3] * v[i] / 255); return From(b, w, h);
    }
    static float[] Blur(float[] v, int w, int h, int r, bool x)
    {
        var o = new float[v.Length]; int n = x ? h : w, len = x ? w : h, st = x ? 1 : w;
        for (int k = 0; k < n; k++) { int s = x ? k * w : k; float sum = 0; for (int i = -r; i <= r; i++) sum += v[s + Math.Max(0, Math.Min(len - 1, i)) * st]; for (int i = 0; i < len; i++) { o[s + i * st] = sum / (2 * r + 1); sum += v[s + Math.Min(len - 1, i + r + 1) * st] - v[s + Math.Max(0, i - r) * st]; } }
        return o;
    }
    static byte[] Px(Bitmap b) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var p = new byte[b.Width * b.Height * 4]; Marshal.Copy(d.Scan0, p, 0, p.Length); b.UnlockBits(d); return p; }
    static Bitmap From(byte[] p, int w, int h) { var b = new Bitmap(w, h, PixelFormat.Format32bppArgb); var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb); Marshal.Copy(p, 0, d.Scan0, p.Length); b.UnlockBits(d); return b; }
    // Puts a part down so its joint (jx, jy) lands on (x, y), turned and scaled, with light 1 = as photographed
    static void Put(Bitmap to, Bitmap s, double jx, double jy, double x, double y, double angle, double scale, double light = 1, bool shadow = false)
    {
        for (int pass = shadow ? 0 : 1; pass < 2; pass++) using (var g = On(to)) using (var ia = new ImageAttributes())
        {
            float l = pass == 0 ? 0 : (float)light; ia.SetColorMatrix(new ColorMatrix(new[] { new[] { l, 0, 0, 0, 0f }, new[] { 0, l, 0, 0, 0f }, new[] { 0, 0, l, 0, 0f }, new[] { 0, 0, 0, pass == 0 ? 0.35f : 1f, 0 }, new[] { 0, 0, 0, 0, 1f } }));
            if (pass == 0) { g.TranslateTransform((float)(5 * scale), (float)(9 * scale)); }
            g.TranslateTransform((float)x, (float)y); g.RotateTransform((float)angle); g.ScaleTransform((float)scale, (float)scale); g.TranslateTransform((float)-jx, (float)-jy);
            if (pass == 0) { // a shadow only shows on the animal, never on thin air
                using (var t = new Bitmap(to.Width, to.Height, PixelFormat.Format32bppArgb)) { using (var tg = On(t)) { tg.Transform = g.Transform; tg.DrawImage(s, new Rectangle(0, 0, s.Width, s.Height), 0, 0, s.Width, s.Height, GraphicsUnit.Pixel, ia); } var a = Px(t); var b = Px(to); for (int i = 0; i < b.Length; i += 4) { double k = 1 - a[i + 3] / 255.0; for (int c = 0; c < 3; c++) b[i + c] = (byte)(b[i + c] * k); } var d = to.LockBits(new Rectangle(0, 0, to.Width, to.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb); Marshal.Copy(b, 0, d.Scan0, b.Length); to.UnlockBits(d); } }
            else g.DrawImage(s, new Rectangle(0, 0, s.Width, s.Height), 0, 0, s.Width, s.Height, GraphicsUnit.Pixel, ia);
        }
    }
    // Horns are drawn pointing straight up from the bottom middle of their picture
    static Bitmap Drawn(Action<Art> draw) { string f = Path.Combine(Path.GetTempPath(), "mythpart.png"); var a = new Art(); draw(a); a.Save(f); Bitmap b; using (var s = new Bitmap(f)) b = new Bitmap(s); File.Delete(f); return b; }
    static void Keep(Bitmap b, string folder, string name)
    {
        var p = Px(b); int w = b.Width, x0 = w, x1 = 0, y0 = b.Height, y1 = 0; for (int i = 3; i < p.Length; i += 4) if (p[i] > 60) { int x = i / 4 % w, y = i / 4 / w; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        using (var c = b.Clone(new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1), PixelFormat.Format32bppArgb)) { double k = Math.Min(1, 900.0 / Math.Max(c.Width, c.Height)); using (var s = new Bitmap((int)(c.Width * k), (int)(c.Height * k), PixelFormat.Format32bppArgb)) { using (var g = On(s)) g.DrawImage(c, 0, 0, s.Width, s.Height); s.Save(Path.Combine(folder, "Mythical - " + name + ".png"), ImageFormat.Png); } }
        Console.WriteLine(name);
    }
    static void Main(string[] a)
    {
        parts = a[0]; string o = a[1];
        { // Zebra unicorn
            var z = Get("set02", true); var b = new Bitmap(1100, 900, PixelFormat.Format32bppArgb); Put(b, z, 0, 0, 40, 280, 0, 2);
            var horn = Drawn(t => { t.Fur = 0.15; t.Shine = 0.5; t.Pattern = (x, y, c) => Art.Mix(c, Art.Hex(0x8A6A38), Math.Sin((x * 0.7 - y) * 0.62) > 0.45 ? 0.75 : 0); t.Tube(0xF1E4C4, 100, 110, 8, 100, 60, 5, 100, 5, 0.7); });
            Put(b, horn, horn.Width / 2.0, horn.Height - 14, 40 + 381 * 2, 280 + 32 * 2, 32, 0.36, 1, true); Keep(b, o, "Unicorn");
        }
        { // Three-headed goose
            var s = Get("goose", false); var neck = Inside(s, 9, 640, 470, 690, 300, 735, 90, 880, -30, 1160, -30, 1160, 150, 960, 175, 900, 400, 845, 540, 740, 600);
            var b = new Bitmap(1800, 1700, PixelFormat.Format32bppArgb); double ox = 250, oy = 450;
            Put(b, neck, 750, 530, ox + 690, oy + 560, -42, 0.95, 0.80); Put(b, neck, 750, 530, ox + 775, oy + 590, 30, 0.95, 0.88); Put(b, s, 0, 0, ox, oy, 0, 1); Keep(b, o, "Three-Headed Goose");
        }
        { // Owl-winged cat
            var s = Get("tabby", true); var wing = Inside(Get("owl", true), 4, -20, -20, 300, -20, 362, 110, 372, 175, 340, 215, 180, 190, -20, 120);
            var b = new Bitmap(1000, 900, PixelFormat.Format32bppArgb); double ox = 250, oy = 450;
            Put(b, wing, 355, 165, ox + 405, oy + 92, 48, 1.12, 0.78); Put(b, s, 0, 0, ox, oy, 0, 1); Put(b, wing, 355, 165, ox + 372, oy + 112, 24, 1.2, 1, true); Keep(b, o, "Owl-Winged Cat");
        }
        { // Jackalope
            var s = Get("rabbit", true); var b = new Bitmap(1500, 1700, PixelFormat.Format32bppArgb); double ox = 150, oy = 600;
            Paint bark = (x, y, c) => Art.Mix(c, Art.Hex(0x4A2F18), Art.Noise(x * 0.9, y * 0.16) * 0.9 - 0.1);
            var ant = Drawn(t => { t.Fur = 0.5; t.Shine = 0.12; t.Pattern = bark; t.Tube(0xA98558, 100, 115, 6, 93, 82, 5, 78, 50, 4.4, 74, 18, 3.4, 84, -14, 1); t.Tube(0xA98558, 95, 88, 4.2, 108, 70, 3.2, 112, 52, 1); t.Tube(0xA98558, 77, 48, 3.8, 58, 34, 3, 52, 16, 1); t.Tube(0xA98558, 75, 22, 3, 92, 8, 2.4, 100, -8, 0.9); });
            double jx = ant.Width * 0.80, jy = ant.Height - 20;
            Put(b, ant, jx, jy, ox + 838, oy + 222, 26, 0.72, 0.78); Put(b, s, 0, 0, ox, oy, 0, 1); Put(b, ant, jx, jy, ox + 815, oy + 235, 4, 0.78, 1, true); Keep(b, o, "Jackalope");
        }
        { // Winged fire salamander
            var s = Get("salamander", true); var wing = Inside(Get("vulture", false), 10, -40, -40, 200, -40, 700, 520, 765, 640, 720, 700, 560, 640, 250, 420, -40, 260);
            var b = new Bitmap(2600, 2100, PixelFormat.Format32bppArgb); double ox = 350, oy = 1100;
            Put(b, wing, 735, 640, ox + 1230, oy + 420, 34, 1.35, 1.25); Put(b, s, 0, 0, ox, oy, 0, 1); Put(b, wing, 735, 640, ox + 1090, oy + 470, 8, 1.45, 1.7, true);
            var h = Drawn(t => { t.Fur = 0.15; t.Shine = 0.4; t.Pattern = (x, y, c) => Art.Mix(c, Art.Hex(0x3A2A18), Math.Sin(y * 0.5) > 0.6 ? 0.5 : 0); t.Tube(0xD9C69A, 100, 110, 9, 94, 70, 6.5, 74, 34, 3.6, 50, 14, 0.8); });
            Put(b, h, h.Width * 0.82, h.Height - 24, ox + 1665, oy + 570, -24, 0.62, 0.8); Put(b, h, h.Width * 0.82, h.Height - 24, ox + 1630, oy + 605, -34, 0.70, 1, true); using (var level = new Bitmap(2800, 2400, PixelFormat.Format32bppArgb)) { Put(level, b, 1300, 1500, 1400, 1650, -13, 1); Keep(level, o, "Winged Salamander Dragon"); }
        }
    }
}
