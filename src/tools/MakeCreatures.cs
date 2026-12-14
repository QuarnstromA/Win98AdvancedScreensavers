// Draws the maze creatures as transparent PNGs. Usage: MakeCreatures.exe <folder>
// Each creature is built from soft blobs that are "inflated" and lit, a bit like clay models.
// Existing files are never overwritten. Units: about 200 wide, y grows downward, feet near y = 120.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

delegate Color Paint(double x, double y, Color c);

class Art
{
    const double K = 5;            // pixels per unit
    const int W = 1200, H = 900;   // working canvas
    const double OX = 20, OY = 35; // where unit (0,0) sits
    readonly float[] R = new float[W * H], G = new float[W * H], B = new float[W * H], A = new float[W * H];
    public double Fur = 0, Shine = 0.25; public Paint Pattern = null; public double Shadow = 0.45;

    static double Hash(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16; return h / 4294967295.0; } }
    public static double Noise(double x, double y)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y); double fx = x - xi, fy = y - yi; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        return (Hash(xi, yi) * (1 - fx) + Hash(xi + 1, yi) * fx) * (1 - fy) + (Hash(xi, yi + 1) * (1 - fx) + Hash(xi + 1, yi + 1) * fx) * fy;
    }
    static PointF P(double x, double y) { return new PointF((float)((x + OX) * K), (float)((y + OY) * K)); }
    public static Color Hex(int h) { return Color.FromArgb(255, (h >> 16) & 255, (h >> 8) & 255, h & 255); }
    public static Color Mix(Color a, Color b, double t) { t = Math.Max(0, Math.Min(1, t)); return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }

    // A limb, tail or body: circles of changing size along a smooth line (x, y, radius triples)
    public void Tube(int color, params double[] p)
    {
        using (var path = new GraphicsPath(FillMode.Winding))
        {
            int n = p.Length / 3; double maxR = 0;
            for (int i = 0; i < n - 1; i++)
            {
                int a = Math.Max(0, i - 1), d = Math.Min(n - 1, i + 2);
                double len = Math.Sqrt(Math.Pow(p[i * 3 + 3] - p[i * 3], 2) + Math.Pow(p[i * 3 + 4] - p[i * 3 + 1], 2)); int steps = Math.Max(4, (int)(len * 2.5));
                for (int s = 0; s <= steps; s++)
                {
                    double t = (double)s / steps, x = Cr(p[a * 3], p[i * 3], p[i * 3 + 3], p[d * 3], t), y = Cr(p[a * 3 + 1], p[i * 3 + 1], p[i * 3 + 4], p[d * 3 + 1], t);
                    double r = p[i * 3 + 2] + (p[i * 3 + 5] - p[i * 3 + 2]) * t * t * (3 - 2 * t); maxR = Math.Max(maxR, r); Circle(path, x, y, r, r);
                }
            }
            Blob(path, Hex(color), maxR);
        }
    }
    static double Cr(double a, double b, double c, double d, double t) { return 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t); }
    static void Circle(GraphicsPath g, double x, double y, double rx, double ry) { var c = P(x, y); g.AddEllipse((float)(c.X - rx * K), (float)(c.Y - ry * K), (float)(rx * 2 * K), (float)(ry * 2 * K)); }

    public void Oval(int color, double x, double y, double rx, double ry, double angle = 0)
    {
        using (var path = new GraphicsPath(FillMode.Winding))
        {
            Circle(path, x, y, rx, ry);
            using (var m = new Matrix()) { m.RotateAt((float)angle, P(x, y)); path.Transform(m); }
            Blob(path, Hex(color), Math.Min(rx, ry));
        }
    }
    // A free shape through the given points. round: 0 = straight sides, 0.5 = curvy. puff: how thick it looks.
    public void Shape(int color, double round, double puff, params double[] p)
    {
        using (var path = new GraphicsPath(FillMode.Winding))
        {
            var q = new PointF[p.Length / 2]; for (int i = 0; i < q.Length; i++) q[i] = P(p[i * 2], p[i * 2 + 1]);
            if (round > 0) path.AddClosedCurve(q, (float)round); else path.AddPolygon(q);
            Blob(path, Hex(color), puff);
        }
    }
    // Thin marks: whiskers, smiles, wing bones
    public void Line(int color, double width, params double[] p)
    {
        double oldFur = Fur, oldShadow = Shadow; Paint oldP = Pattern; Fur = 0; Shadow = 0; Pattern = null;
        var t = new double[p.Length / 2 * 3]; for (int i = 0; i < p.Length / 2; i++) { t[i * 3] = p[i * 2]; t[i * 3 + 1] = p[i * 2 + 1]; t[i * 3 + 2] = width / 2; }
        Tube(color, t); Fur = oldFur; Shadow = oldShadow; Pattern = oldP;
    }
    public void Eye(double x, double y, double r, int iris, bool slit = false)
    {
        double f = Fur, s = Shine, sh = Shadow; Paint pt = Pattern; Fur = 0; Shine = 0.5; Pattern = null; Shadow = 0.3;
        Oval(0xF8F6EC, x, y, r, r); Oval(iris, x + r * 0.22, y, r * 0.68, r * 0.72);
        if (slit) Oval(0x080808, x + r * 0.25, y, r * 0.17, r * 0.62); else Oval(0x080808, x + r * 0.28, y, r * 0.42, r * 0.46);
        Shadow = 0; Oval(0xFFFFFF, x + r * 0.05, y - r * 0.32, r * 0.2, r * 0.2);
        Fur = f; Shine = s; Shadow = sh; Pattern = pt;
    }

    void Blob(GraphicsPath path, Color color, double puff)
    {
        var mask = new byte[W * H];
        using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillPath(Brushes.White, path); }
            var d = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var raw = new byte[W * H * 4]; Marshal.Copy(d.Scan0, raw, 0, raw.Length); bmp.UnlockBits(d);
            for (int i = 0; i < mask.Length; i++) mask[i] = raw[i * 4 + 3];
        }
        var b = path.GetBounds(); int m = 30, x0 = Math.Max(2, (int)b.Left - m), x1 = Math.Min(W - 3, (int)b.Right + m), y0 = Math.Max(2, (int)b.Top - m), y1 = Math.Min(H - 3, (int)b.Bottom + m);
        if (x1 <= x0 || y1 <= y0) return;
        // Distance to the edge, then a rounded height from it
        var dist = new float[W * H];
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { int i = y * W + x; if (mask[i] < 128) { dist[i] = 0; continue; } dist[i] = Math.Min(Math.Min(dist[i - 1] + 1, dist[i - W] + 1), Math.Min(dist[i - W - 1], dist[i - W + 1]) + 1.414f); }
        for (int y = y1; y >= y0; y--) for (int x = x1; x >= x0; x--) { int i = y * W + x; if (mask[i] < 128) continue; dist[i] = Math.Min(dist[i], Math.Min(Math.Min(dist[i + 1] + 1, dist[i + W] + 1), Math.Min(dist[i + W + 1], dist[i + W - 1]) + 1.414f)); }
        double rad = Math.Max(2, puff * K);
        var h = new float[W * H]; for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { int i = y * W + x; double t = 1 - Math.Min(1, dist[i] / rad); h[i] = (float)(rad * Math.Sqrt(Math.Max(0, 1 - t * t))); }
        int blur = Math.Max(1, Math.Min(9, (int)(rad / 6))); for (int pass = 0; pass < 3; pass++) { Box(h, x0, x1, y0, y1, blur, true); Box(h, x0, x1, y0, y1, blur, false); }
        // Soft shadow on whatever is underneath
        if (Shadow > 0)
        {
            var s = new float[W * H]; for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) s[y * W + x] = mask[y * W + x] / 255f;
            for (int pass = 0; pass < 2; pass++) { Box(s, x0, x1, y0, y1, 6, true); Box(s, x0, x1, y0, y1, 6, false); }
            for (int y = y0 + 4; y <= y1; y++) for (int x = x0 + 2; x <= x1; x++) { int i = y * W + x; float k = 1 - (float)Shadow * s[(y - 4) * W + x - 2]; R[i] *= k; G[i] *= k; B[i] *= k; }
        }
        double fur = Fur * 0.55, shine = Shine; Paint pat = Pattern;
        Parallel.For(y0, y1 + 1, y =>
        {
            for (int x = x0; x <= x1; x++)
            {
                int i = y * W + x; if (mask[i] == 0) continue;
                double ux = x / K - OX, uy = y / K - OY, dx = (h[i + 1] - h[i - 1]) / 2, dy = (h[i + W] - h[i - W]) / 2, strand = 0;
                if (fur > 0) { strand = Noise(x * 0.16 + y * 0.05 + 50, y * 0.45 - x * 0.12 + 50) - 0.5 + 0.6 * (Noise(x * 0.5 + 9, y * 0.22 + x * 0.1) - 0.5); dx += strand * fur; dy += strand * fur * 0.8; }
                double l = Math.Sqrt(dx * dx + dy * dy + 1), nx = -dx / l, ny = -dy / l, nz = 1 / l;
                double diff = Math.Max(0, nx * -0.42 + ny * -0.62 + nz * 0.66), light = 0.34 + 0.86 * diff + 0.10 * Math.Max(0, ny);
                double spec = Math.Pow(Math.Max(0, nx * -0.23 + ny * -0.34 + nz * 0.91), 38) * shine * 0.8, rim = Math.Pow(1 - nz, 3) * 0.28;
                Color c = pat == null ? color : pat(ux, uy, color);
                light = light * (1 + strand * Math.Min(0.35, fur * 0.28)) - rim;
                float a = mask[i] / 255f;
                R[i] = R[i] * (1 - a) + a * (float)Clamp(c.R / 255.0 * light + spec); G[i] = G[i] * (1 - a) + a * (float)Clamp(c.G / 255.0 * light + spec); B[i] = B[i] * (1 - a) + a * (float)Clamp(c.B / 255.0 * light + spec);
                A[i] = A[i] + a * (1 - A[i]);
            }
        });
    }
    static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    static void Box(float[] a, int x0, int x1, int y0, int y1, int r, bool across)
    {
        int n = across ? y1 - y0 + 1 : x1 - x0 + 1, len = across ? x1 - x0 + 1 : y1 - y0 + 1, step = across ? 1 : W;
        Parallel.For(0, n, k =>
        {
            int start = across ? (y0 + k) * W + x0 : y0 * W + x0 + k; var t = new float[len]; double sum = 0; for (int i = -r; i <= r; i++) if (i >= 0 && i < len) sum += a[start + i * step];
            for (int i = 0; i < len; i++) { t[i] = (float)(sum / (2 * r + 1)); int o = i - r, q = i + r + 1; if (o >= 0) sum -= a[start + o * step]; if (q < len) sum += a[start + q * step]; }
            for (int i = 0; i < len; i++) a[start + i * step] = t[i];
        });
    }
    public void Save(string path)
    {
        int x0 = W, x1 = 0, y0 = H, y1 = 0; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (A[y * W + x] > 0.02) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        x0 = Math.Max(0, x0 - 6); y0 = Math.Max(0, y0 - 6); x1 = Math.Min(W - 1, x1 + 6); int w = x1 - x0 + 1, h = y1 - y0 + 1;
        using (var b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var raw = new byte[w * h * 4];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = (y + y0) * W + x + x0, o = (y * w + x) * 4; double a = A[i], k = a > 0 ? 255 / a : 0;
                raw[o] = (byte)Math.Min(255, B[i] * k); raw[o + 1] = (byte)Math.Min(255, G[i] * k); raw[o + 2] = (byte)Math.Min(255, R[i] * k); raw[o + 3] = (byte)(a * 255);
            }
            var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb); Marshal.Copy(raw, 0, d.Scan0, raw.Length); b.UnlockBits(d);
            double f = Math.Min(1, 640.0 / Math.Max(w, h)); using (var s = new Bitmap((int)(w * f), (int)(h * f), PixelFormat.Format32bppArgb))
            { using (var g = Graphics.FromImage(s)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(b, 0, 0, s.Width, s.Height); } s.Save(path, ImageFormat.Png); }
        }
    }
}

static class Creatures
{
    static Color Hex(int h) { return Art.Hex(h); }
    static int Dark(int c, double k) { return ((int)(((c >> 16) & 255) * k) << 16) | ((int)(((c >> 8) & 255) * k) << 8) | (int)((c & 255) * k); }

    static void Cat(Art a)
    {
        a.Fur = 0.9; a.Shine = 0.1; int c = 0xE8872E;
        a.Pattern = (x, y, b) => Art.Mix(b, Hex(0xA34E12), Math.Sin(x * 0.55 + Math.Sin(y * 0.12) * 1.6) > 0.45 ? 0.75 : 0);
        a.Tube(c, 40, 72, 6, 22, 58, 5, 14, 36, 5, 24, 16, 4.5, 34, 12, 4);
        a.Tube(Dark(c, 0.75), 60, 84, 8, 56, 104, 6, 62, 117, 5, 67, 119, 4.5); a.Tube(Dark(c, 0.75), 116, 84, 7.5, 120, 104, 5.5, 118, 117, 5, 124, 119, 4.5);
        a.Tube(c, 50, 74, 18, 75, 70, 18, 100, 70, 17, 124, 64, 16);
        a.Tube(c, 50, 82, 12, 42, 100, 7, 48, 116, 5.5, 54, 119, 5); a.Tube(c, 126, 76, 9, 130, 98, 6, 128, 116, 5.5, 135, 119, 5);
        a.Shape(c, 0.1, 5, 128, 36, 127, 12, 144, 27); a.Shape(c, 0.1, 5, 148, 26, 163, 10, 164, 34);
        a.Oval(c, 146, 46, 21, 19); a.Pattern = null;
        a.Shape(0xF2A9A0, 0.1, 2, 132, 30, 131, 19, 140, 27); a.Shape(0xF2A9A0, 0.1, 2, 152, 26, 160, 17, 161, 30);
        a.Oval(0xFFF1DE, 151, 56, 7, 6); a.Oval(0xFFF1DE, 161, 55.5, 6.5, 6); a.Eye(146, 43, 5, 0x58B947, true); a.Eye(160, 42.5, 4.6, 0x58B947, true); a.Oval(0xE0717A, 157, 51, 2.6, 2);
        a.Line(0x4A2A14, 1, 157, 53, 156, 57, 152, 59); a.Line(0x4A2A14, 1, 157, 53, 159, 57, 163, 58);
        foreach (int i in new[] { -1, 0, 1 }) { a.Line(0xFFFFFF, 0.6, 148, 56 + i * 2, 130, 55 + i * 5); a.Line(0xFFFFFF, 0.6, 164, 55 + i * 2, 180, 53 + i * 5); }
    }
    static void Corgi(Art a)
    {
        a.Fur = 0.9; a.Shine = 0.08; int c = 0xD98B3F, w = 0xFFF6E8;
        a.Tube(c, 34, 66, 6, 26, 58, 6, 22, 52, 4);
        a.Tube(Dark(w, 0.78), 56, 92, 8, 56, 110, 6, 62, 118, 5); a.Tube(Dark(w, 0.78), 116, 92, 8, 117, 110, 6, 123, 118, 5);
        a.Tube(c, 48, 76, 20, 80, 75, 20, 118, 74, 20); a.Tube(w, 118, 86, 13, 126, 72, 14); a.Tube(w, 60, 92, 6, 85, 93, 6, 108, 93, 7);
        a.Tube(c, 46, 86, 13, 44, 100, 8); a.Tube(w, 44, 102, 7, 46, 114, 6, 52, 118, 5.5); a.Tube(w, 126, 92, 8, 128, 112, 6, 134, 118, 5.5);
        a.Shape(c, 0.2, 6, 126, 34, 122, 2, 130, 0, 145, 26); a.Shape(c, 0.2, 6, 148, 25, 160, -1, 168, 3, 165, 34); a.Shape(0xF0B3A0, 0.2, 3, 130, 29, 127, 8, 140, 26); a.Shape(0xF0B3A0, 0.2, 3, 153, 25, 162, 7, 162, 29);
        a.Oval(c, 146, 46, 22, 20); a.Tube(w, 150, 30, 4, 153, 42, 5, 156, 54, 9); a.Tube(w, 156, 55, 11, 172, 57, 8);
        a.Eye(145, 42, 4.6, 0x4A2A10); a.Eye(162, 41, 4.2, 0x4A2A10); a.Fur = 0; a.Shine = 0.7; a.Oval(0x1C1614, 178, 52, 4.5, 3.6);
        a.Tube(0xE86A7A, 166, 64, 3.6, 167, 72, 4.2, 168, 77, 3.6); a.Line(0x2E1B10, 1.2, 178, 56, 174, 62, 166, 64, 158, 62);
        a.Tube(0xC62F3A, 124, 62, 3.2, 134, 70, 3.4, 146, 70, 3); a.Oval(0xF3C53A, 138, 75, 4, 4);
    }
    static void Rabbit(Art a)
    {
        a.Fur = 1.0; a.Shine = 0.06; int c = 0xB9A18A, w = 0xFFF8EE;
        a.Oval(w, 36, 86, 10, 9); a.Tube(Dark(c, 0.75), 118, 92, 7, 124, 112, 5, 132, 118, 4.5);
        a.Tube(c, 62, 84, 26, 88, 78, 23, 112, 72, 16); a.Oval(c, 66, 92, 22, 20); a.Tube(w, 56, 115, 5.5, 74, 116, 6, 90, 117, 5);
        a.Tube(c, 116, 84, 9, 122, 104, 6, 128, 116, 5); a.Tube(w, 126, 116, 5, 133, 118, 4.5); a.Tube(w, 112, 84, 9, 120, 74, 9);
        a.Tube(Dark(c, 0.82), 130, 40, 6, 120, 10, 8, 108, -16, 5); a.Tube(c, 138, 38, 6.5, 136, 8, 8.5, 130, -22, 5); a.Tube(0xEBB0A6, 138, 30, 3, 136, 8, 4.5, 131, -14, 2.5);
        a.Oval(c, 138, 52, 20, 17); a.Oval(w, 148, 60, 11, 9); a.Eye(142, 48, 5.6, 0x53301A); a.Oval(0xE88A93, 157, 54, 3, 2.3);
        a.Line(0x5B4030, 1, 156, 57, 154, 62, 149, 63); a.Shape(0xFFFFFF, 0, 1.5, 152, 62, 157, 62, 156.5, 67, 152.5, 67);
        foreach (int i in new[] { -1, 0, 1 }) a.Line(0xFFFFFF, 0.6, 150, 60 + i * 2, 134, 63 + i * 5);
    }
    static void Duck(Art a)
    {
        a.Fur = 0.5; a.Shine = 0.15; int c = 0xF5D23C;
        a.Tube(0xE07A1E, 80, 100, 3.5, 78, 114, 3); a.Shape(0xF08A24, 0.2, 3, 72, 114, 80, 110, 98, 118, 92, 121, 74, 121); a.Tube(0xF08A24, 98, 100, 3.5, 100, 114, 3); a.Shape(0xF59A34, 0.2, 3, 94, 114, 102, 110, 120, 118, 114, 121, 96, 121);
        a.Shape(c, 0.35, 8, 46, 80, 22, 54, 40, 58, 64, 66); a.Tube(c, 60, 80, 23, 88, 82, 26, 112, 76, 20); a.Tube(c, 118, 70, 15, 124, 50, 12, 126, 36, 12); a.Oval(c, 130, 30, 20, 18);
        a.Tube(c, 118, 12, 2.5, 110, 4, 2, 112, -2, 1.5); a.Shape(0xE3B827, 0.4, 9, 56, 70, 86, 62, 108, 76, 92, 94, 70, 92, 46, 82); a.Line(0xC99A1C, 1.2, 62, 82, 78, 86, 92, 84); a.Line(0xC99A1C, 1.2, 68, 76, 84, 79, 98, 77);
        a.Fur = 0; a.Shine = 0.5; a.Shape(0xE07A1E, 0.3, 4, 144, 38, 168, 40, 170, 44, 146, 46); a.Shape(0xF59A34, 0.35, 5, 144, 26, 156, 26, 176, 34, 172, 40, 144, 40); a.Eye(134, 26, 5, 0x3A2210);
    }
    static void Turtle(Art a)
    {
        int s = 0x7DB04A; a.Shine = 0.25; a.Fur = 0.15;
        a.Tube(s, 34, 100, 4, 18, 106, 2); a.Tube(Dark(s, 0.75), 62, 100, 9, 58, 114, 8); a.Tube(Dark(s, 0.75), 120, 100, 9, 124, 114, 8);
        a.Tube(s, 132, 92, 10, 150, 80, 9, 160, 68, 9); a.Oval(s, 168, 60, 17, 13); a.Oval(0xE9D9A0, 92, 99, 56, 11); a.Tube(s, 50, 100, 10, 44, 114, 9); a.Tube(s, 134, 100, 10, 140, 114, 9);
        a.Fur = 0; a.Shine = 0.55;
        a.Pattern = (x, y, b) =>
        {
            double best = 99, second = 99; for (int j = -1; j < 7; j++) for (int i = -1; i < 9; i++) { double cx = 26 + i * 20 + (j & 1) * 10, cy = 34 + j * 16, d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy) * 1.25); if (d < best) { second = best; best = d; } else if (d < second) second = d; }
            return Art.Mix(Hex(0x3B2A12), Art.Mix(b, Hex(0xC08A3A), Math.Max(0, 1 - best / 8)), (second - best) / 2.2);
        };
        a.Shape(0x6B4A1E, 0.5, 42, 34, 96, 44, 62, 72, 40, 104, 40, 136, 60, 148, 96, 92, 100); a.Pattern = null; a.Tube(0x8A6428, 34, 96, 4, 70, 101, 4, 112, 101, 4, 149, 95, 4);
        a.Eye(172, 55, 5, 0x3A2210); a.Line(0x33501C, 1.3, 184, 62, 176, 67, 164, 66); foreach (double x in new[] { 38.0, 44, 50, 134, 140, 146 }) a.Oval(0xF2EBD0, x, 121, 2.3, 2);
    }
    static void Frog(Art a)
    {
        int c = 0x4FB53A; a.Shine = 0.6; a.Pattern = (x, y, b) => Art.Mix(b, Hex(0x1F6A22), Art.Noise(x * 0.11 + 7, y * 0.11) > 0.66 ? 0.75 : 0);
        a.Tube(Dark(c, 0.75), 118, 90, 8, 128, 104, 5, 124, 116, 4); a.Tube(c, 60, 88, 26, 90, 78, 26, 118, 66, 22);
        a.Tube(c, 60, 92, 16, 36, 82, 11, 40, 102, 8, 62, 112, 6); a.Tube(c, 50, 114, 5, 70, 117, 4, 88, 118, 3); a.Tube(c, 110, 90, 9, 104, 106, 6, 112, 117, 4);
        a.Pattern = null; foreach (int i in new[] { 0, 1, 2 }) { a.Tube(c, 78, 117, 3, 92 + i * 4, 112 + i * 4, 2); a.Oval(0x8FE070, 93 + i * 4, 112 + i * 4, 3, 2.6); a.Tube(c, 110, 116, 3, 122 + i * 3, 111 + i * 4.5, 2); a.Oval(0x8FE070, 124 + i * 3, 111 + i * 4.5, 3, 2.6); }
        a.Shape(0xE5F0B0, 0.5, 14, 104, 86, 126, 92, 146, 76, 140, 66, 112, 72); a.Oval(c, 128, 60, 26, 19); a.Oval(0xE5F0B0, 136, 70, 18, 8); a.Oval(c, 116, 40, 11, 11); a.Oval(c, 142, 40, 11, 11); a.Eye(117, 38, 8, 0xE8B020); a.Eye(143, 38, 8, 0xE8B020);
        a.Line(0x1E4A18, 1.6, 106, 60, 120, 68, 138, 69, 153, 60); a.Oval(0x1E4A18, 136, 54, 1, 0.8); a.Oval(0x1E4A18, 143, 54, 1, 0.8);
    }
    static void Penguin(Art a)
    {
        int c = 0x232A38, w = 0xFBFBF6; a.Fur = 0.35; a.Shine = 0.25;
        a.Shape(0xF09A2A, 0.25, 4, 76, 114, 92, 108, 112, 116, 106, 121, 78, 121); a.Shape(0xF7AC3C, 0.25, 4, 100, 114, 114, 108, 136, 116, 130, 121, 102, 121); a.Shape(c, 0.2, 4, 72, 100, 54, 116, 80, 112);
        a.Tube(Dark(c, 0.8), 124, 52, 7, 140, 70, 6, 148, 88, 3); a.Tube(c, 96, 84, 31, 98, 58, 27, 102, 28, 21); a.Tube(w, 106, 88, 24, 112, 64, 19); a.Oval(w, 114, 30, 13, 13); a.Tube(0xF6C445, 100, 46, 5, 112, 50, 5, 122, 47, 4);
        a.Tube(c, 78, 52, 8, 64, 74, 8, 60, 94, 4); a.Eye(116, 22, 5, 0x3A2210); a.Fur = 0; a.Shine = 0.5; a.Shape(0xF09A2A, 0.2, 4, 122, 25, 146, 33, 122, 38); a.Line(0x9A5A10, 1, 123, 32, 143, 33);
        a.Tube(0xD8303A, 82, 46, 5, 100, 51, 5.5, 122, 46, 5); a.Tube(0xD8303A, 86, 48, 4.5, 80, 64, 5, 78, 78, 4.5); a.Line(0xFFFFFF, 1.6, 75, 70, 83, 71); a.Line(0xFFFFFF, 1.6, 77, 62, 85, 63);
    }
    static void Pig(Art a)
    {
        int c = 0xF2A3AE; a.Fur = 0.25; a.Shine = 0.3;
        a.Line(0xE28A98, 4, 34, 66, 24, 60, 20, 68, 28, 70, 26, 58, 16, 54); foreach (double x in new[] { 60.0, 116 }) { a.Tube(Dark(c, 0.8), x, 94, 9, x, 110, 7); a.Tube(0x8A5560, x, 115, 6.5, x + 1, 118, 6.5); }
        a.Tube(c, 56, 72, 25, 84, 72, 28, 116, 68, 25); foreach (double x in new[] { 46.0, 128 }) { a.Tube(c, x, 88, 11, x, 108, 8); a.Tube(0x9A6270, x, 114, 7, x + 1, 118, 7); }
        a.Pattern = (x, y, b) => Art.Mix(b, Hex(0xC46E80), Art.Noise(x * 0.08 + 3, y * 0.08 + 3) > 0.72 ? 0.7 : 0); a.Pattern = null;
        a.Shape(c, 0.25, 5, 128, 40, 124, 16, 146, 30); a.Oval(c, 144, 54, 25, 23); a.Shape(0xE58A9A, 0.25, 4, 146, 32, 158, 12, 168, 38); a.Tube(c, 160, 60, 12, 170, 61, 11); a.Oval(0xE58A9A, 177, 61, 7, 11); a.Oval(0x7A3D4A, 176, 57, 2, 2.8); a.Oval(0x7A3D4A, 178, 65, 2, 2.8);
        a.Eye(148, 47, 4.6, 0x3A2A4A); a.Eye(164, 45, 4, 0x3A2A4A); a.Line(0x9A4A5A, 1.4, 168, 74, 160, 77, 150, 74);
    }
    static void Fox(Art a)
    {
        int c = 0xDB5A1E, w = 0xFFF4E4; a.Fur = 1.0; a.Shine = 0.08;
        a.Pattern = (x, y, b) => Art.Mix(b, Hex(w), (26 - x + Math.Sin(y) * 2) / 4); a.Tube(c, 50, 76, 8, 32, 82, 13, 18, 70, 13, 8, 50, 5); a.Pattern = null;
        Paint sock = (x, y, b) => Art.Mix(b, Hex(0x2A1A14), (y - 98) / 5); a.Pattern = sock; a.Tube(Dark(c, 0.75), 62, 84, 7.5, 58, 102, 5, 62, 118, 4.5); a.Tube(Dark(c, 0.75), 118, 84, 7, 124, 102, 4.8, 124, 118, 4.5); a.Pattern = null;
        a.Tube(c, 56, 74, 16, 85, 72, 15, 118, 66, 16); a.Pattern = sock; a.Tube(c, 54, 82, 11, 46, 100, 6, 50, 118, 4.8); a.Tube(c, 126, 78, 9, 132, 100, 5.5, 132, 118, 4.8); a.Pattern = null; a.Tube(w, 122, 78, 10, 132, 66, 10);
        a.Shape(c, 0.12, 5, 124, 38, 118, 8, 142, 28); a.Shape(c, 0.12, 5, 146, 28, 160, 4, 162, 36); a.Shape(0x2A1A14, 0.1, 3, 120, 18, 118, 8, 127, 15); a.Shape(0x2A1A14, 0.1, 3, 154, 13, 160, 4, 161, 15);
        a.Shape(c, 0.35, 15, 122, 40, 140, 26, 158, 32, 168, 48, 152, 64, 130, 62); a.Shape(w, 0.3, 8, 126, 54, 146, 50, 180, 56, 182, 60, 152, 70, 132, 66); a.Shape(c, 0.3, 7, 146, 36, 160, 42, 182, 55, 164, 56, 148, 52);
        a.Eye(148, 43, 4.6, 0xE0A020, true); a.Fur = 0; a.Shine = 0.7; a.Oval(0x1A1412, 182, 56, 3.8, 3.2); a.Line(0x4A2014, 1, 180, 61, 168, 64, 158, 62);
    }
    static void Elephant(Art a)
    {
        int c = 0x8E96A3; a.Fur = 0.35; a.Shine = 0.12; a.Line(0x6E7683, 3, 26, 60, 18, 76, 20, 92); a.Oval(0x3A3A40, 20, 95, 3, 5);
        foreach (double x in new[] { 62.0, 108 }) a.Tube(Dark(c, 0.72), x, 84, 12, x, 112, 10); a.Tube(c, 52, 58, 30, 80, 54, 33, 110, 54, 28); foreach (double x in new[] { 44.0, 124 }) { a.Tube(c, x, 80, 14, x, 110, 11.5); foreach (int i in new[] { -1, 0, 1 }) a.Oval(0xE8E2D2, x + i * 7, 118.5, 3.2, 2.6); }
        a.Tube(c, 152, 50, 13, 170, 70, 9, 174, 92, 7, 182, 104, 5.5, 192, 100, 4.5); a.Oval(c, 140, 40, 27, 26); a.Tube(0xF4EEDC, 156, 62, 4, 168, 72, 3.2, 182, 68, 1.4);
        a.Shape(0x7C8492, 0.45, 8, 112, 18, 134, 20, 140, 44, 128, 74, 108, 70, 96, 44); a.Shape(0xC9A0A4, 0.45, 8, 112, 28, 126, 30, 131, 46, 122, 64, 110, 60, 103, 44); a.Eye(152, 36, 4.6, 0x4A3018); foreach (int i in new[] { 0, 1, 2, 3 }) a.Line(0x6C7482, 1, 163 + i * 2.4, 66 + i * 7, 173 + i * 2.2, 62 + i * 7.5);
    }
    static void Unicorn(Art a)
    {
        int c = 0xF7F3FA; int[] hair = { 0xFF5FA2, 0xFFA53A, 0xFFE14A, 0x63D67A, 0x4AB4F0, 0xA66BEA }; a.Fur = 0.25; a.Shine = 0.35;
        for (int i = 0; i < 6; i++) a.Tube(hair[i], 40, 56 + i, 4, 20 - i, 58 + i * 5, 5, 12 + i * 3, 84 + i * 4, 4.5, 4 + i * 6, 108, 1.5);
        foreach (double x in new[] { 62.0, 114 }) { a.Tube(Dark(c, 0.78), x, 78, 8, x + 4, 98, 5, x, 112, 4.5); a.Tube(0xB98AE0, x, 116, 5, x + 1, 119, 5.5); }
        a.Tube(c, 52, 66, 18, 82, 66, 17, 116, 62, 17); a.Tube(c, 118, 58, 15, 132, 36, 11, 142, 18, 10); foreach (double x in new[] { 48.0, 126 }) { a.Tube(c, x, 76, 10, x + 3, 98, 5.8, x, 112, 5); a.Tube(0xC79AF0, x, 116, 5.5, x + 1, 119, 6); }
        a.Shape(c, 0.15, 3, 138, 6, 138, -10, 147, 4); a.Tube(c, 146, 14, 12, 160, 24, 9, 170, 32, 7); a.Oval(0xF3C9D8, 173, 33, 6, 6); a.Oval(0x9A5A78, 176, 31, 1.2, 1.6); a.Eye(152, 12, 4.8, 0x7A4AD0); a.Line(0x9A5A78, 1, 176, 37, 168, 39);
        for (int i = 0; i < 6; i++) a.Tube(hair[i], 142 - i * 1.5, -2 + i * 2, 3.8, 128 - i * 2, 12 + i * 6, 5.2, 118 - i, 34 + i * 6, 4.6, 106 - i, 44 + i * 5, 1.5);
        a.Tube(hair[0], 146, 0, 3.5, 154, 2, 3, 157, 6, 1.2); a.Shine = 0.8; a.Fur = 0; a.Pattern = (x, y, b) => Art.Mix(b, Hex(0xC8881A), Math.Sin((x * 0.5 - y) * 1.5) > 0.3 ? 0.8 : 0); a.Tube(0xFFE07A, 152, 0, 4, 160, -14, 2.6, 168, -30, 0.5); a.Pattern = null;
    }
    static void Dragon(Art a)
    {
        int c = 0x2F9E4F, belly = 0xF0D27A; a.Shine = 0.5;
        Paint scales = (x, y, b) => { double r = Math.Floor(y / 3.2), fx = (x / 4 + (((int)r & 1) * 0.5)); fx -= Math.Floor(fx); double fy = y / 3.2 - r, d = Math.Sqrt((fx - 0.5) * (fx - 0.5) + fy * fy * 0.5); return Art.Mix(b, Hex(0x145A2A), d > 0.55 ? 0.55 : 0); };
        a.Shape(0x8E3022, 0.12, 5, 122, 56, 124, 12, 102, -26, 98, -4, 84, 0, 94, 16, 88, 30, 104, 40); a.Pattern = scales;
        a.Tube(c, 60, 82, 16, 34, 96, 10, 14, 88, 6, 6, 70, 2.5); a.Pattern = null; a.Shape(0xE0562E, 0, 3, 8, 74, -8, 62, 4, 54, 12, 58); a.Pattern = scales; a.Tube(Dark(c, 0.7), 70, 88, 10, 72, 106, 7, 80, 116, 5.5); a.Tube(Dark(c, 0.7), 120, 78, 8, 130, 96, 5.5, 138, 106, 4.5);
        a.Pattern = null; foreach (int i in new[] { 0, 1, 2, 3, 4 }) a.Shape(0xE0562E, 0, 3, 46 + i * 14, 66 - i * 3, 50 + i * 14, 48 - i * 3, 60 + i * 14, 64 - i * 4); a.Pattern = scales;
        a.Tube(c, 60, 80, 20, 90, 76, 22, 116, 64, 17, 130, 40, 11, 140, 22, 11); a.Pattern = (x, y, b) => Art.Mix(b, Hex(0xC49A3C), Math.Sin(y * 1.1 - x * 0.25) > 0.55 ? 0.7 : 0); a.Tube(belly, 78, 94, 8, 106, 90, 11, 126, 70, 9, 139, 46, 6); a.Pattern = scales;
        a.Tube(c, 58, 88, 15, 46, 104, 8, 56, 116, 6.5); a.Tube(c, 116, 80, 8.5, 122, 98, 6, 134, 104, 5); a.Pattern = null; foreach (int i in new[] { 0, 1, 2 }) { a.Tube(0xF7F0D8, 60 + i * 5, 118, 2.2, 66 + i * 5, 121, 0.8); a.Tube(0xF7F0D8, 136, 101 + i * 3, 1.8, 143, 102 + i * 4, 0.6); }
        a.Shape(0xD2502F, 0.12, 6, 106, 66, 104, 12, 72, -30, 68, -4, 46, 0, 58, 20, 42, 32, 66, 42, 64, 58, 86, 56); a.Line(0x7A2416, 2.6, 105, 62, 103, 13, 73, -28); a.Line(0x7A2416, 1.7, 103, 14, 80, 4, 48, 1); a.Line(0x7A2416, 1.7, 103, 18, 78, 22, 44, 32); a.Line(0x7A2416, 1.7, 104, 24, 84, 40, 65, 57);
        a.Tube(0xF0E6C4, 138, 10, 4, 128, -2, 3, 116, -6, 0.8); a.Pattern = scales; a.Oval(c, 146, 16, 16, 13); a.Tube(Dark(c, 0.85), 150, 28, 6, 168, 33, 5); a.Tube(c, 152, 17, 11, 172, 21, 8.5); a.Pattern = null; a.Tube(0xF0E6C4, 146, 6, 4, 138, -8, 3, 128, -16, 0.8);
        for (int i = 0; i < 4; i++) a.Shape(0xFFFFFF, 0, 1.4, 160 + i * 5, 27, 164 + i * 5, 27, 162 + i * 5, 32); a.Oval(0x0E3A1A, 177, 17, 1.6, 1.4); a.Eye(152, 11, 5, 0xFFC21A, true);
        a.Shadow = 0; a.Shine = 0; a.Tube(0xFF7A14, 178, 28, 3, 190, 27, 6, 206, 22, 1.5); a.Tube(0xFF7A14, 182, 29, 3, 198, 34, 5, 210, 36, 1); a.Tube(0xFFE14A, 179, 28, 2, 190, 29, 3.4, 200, 28, 0.8);
    }
    static void Hydra(Art a)
    {
        int c = 0x7A4AB8; a.Shine = 0.45; Paint spots = (x, y, b) => Art.Mix(b, Hex(0x3FC6C0), Art.Noise(x * 0.16 + 30, y * 0.16 + 60) > 0.68 ? 0.8 : 0);
        a.Pattern = spots; a.Tube(c, 60, 92, 15, 34, 102, 9, 16, 94, 5, 10, 78, 2); a.Tube(Dark(c, 0.72), 74, 96, 10, 74, 113, 8); a.Tube(Dark(c, 0.72), 114, 96, 10, 116, 113, 8);
        Action<double, double, double, double, double, int> head = (bx, by, mx, my, hx, col) => { double hy = my - 16; a.Pattern = spots; a.Tube(col, bx, by, 13, mx, my + 18, 9, mx + (hx - mx) * 0.3, my - 6, 8, hx, hy, 8.5); a.Pattern = null; a.Tube(Dark(col, 0.8), hx + 2, hy + 8, 4.5, hx + 18, hy + 11, 3.5); a.Tube(0xE84A5A, hx + 14, hy + 8, 1.4, hx + 26, hy + 10, 1, hx + 32, hy + 6, 0.6); a.Pattern = spots; a.Tube(col, hx, hy, 10, hx + 18, hy + 3, 6.5); a.Pattern = null; a.Shape(0xFFFFFF, 0, 1.2, hx + 14, hy + 8, hx + 18, hy + 8, hx + 16, hy + 13); a.Shape(0xFFFFFF, 0, 1.2, hx + 20, hy + 7, hx + 23, hy + 7, hx + 21.5, hy + 11); a.Eye(hx + 5, hy - 4, 4.4, 0xF7E03A, true); for (int i = 0; i < 3; i++) a.Shape(0x3FC6C0, 0, 2, hx - 9 + i * 4, hy - 5 - i * 2, hx - 14 + i * 4, hy - 17 - i, hx - 2 + i * 4, hy - 8 - i); };
        head(84, 70, 62, 34, 70, Dark(c, 0.75)); head(112, 70, 134, 48, 150, Dark(c, 0.86)); a.Pattern = spots; a.Tube(c, 62, 88, 21, 92, 84, 25, 116, 84, 20); a.Pattern = (x, y, b) => Art.Mix(b, Hex(0xC9B27A), Math.Sin(x * 0.9) > 0.5 ? 0.7 : 0); a.Tube(0xEFE0B0, 76, 103, 7, 100, 105, 7, 122, 98, 7);
        a.Pattern = spots; a.Tube(c, 56, 98, 12, 54, 113, 9.5); a.Tube(c, 128, 96, 11, 132, 113, 9); a.Pattern = null; foreach (double x in new[] { 54.0, 132 }) foreach (int i in new[] { 0, 1, 2 }) a.Tube(0xF7F0D8, x + 2 + i * 4, 118, 2.2, x + 7 + i * 4, 121, 0.8); head(98, 70, 100, 12, 112, c);
    }
    static void Phoenix(Art a)
    {
        a.Fur = 0.7; a.Shine = 0.15; int[] f = { 0xB81E12, 0xE23A14, 0xF7701A, 0xFFB02A, 0xFFE25A };
        for (int i = 0; i < 5; i++) a.Tube(f[i], 60, 70, 8 - i, 36, 74 + i * 6, 8 - i, 14, 92 + i * 3, 6 - i * 0.8, -8 + i * 5, 96 + i * 6, 1); for (int i = 0; i < 3; i++) { a.Oval(0xFFE25A, -4 + i * 8, 96 + i * 9, 6, 4); a.Oval(0x2A6ADA, -4 + i * 8, 96 + i * 9, 3, 2.2); }
        for (int i = 0; i < 6; i++) a.Tube(f[Math.Min(4, i)], 84, 50, 8, 70 - i * 6, 14 + i * 3, 8, 78 - i * 13, -24 + i * 8, 2); a.Tube(0xD8A020, 88, 92, 3, 86, 116, 2.4); a.Tube(0xE8B430, 102, 92, 3, 104, 116, 2.4); foreach (double x in new[] { 86.0, 104 }) foreach (int i in new[] { -1, 0, 1 }) a.Tube(0xE8B430, x, 116, 2, x + 8 + i * 2, 118 + i * 2, 1);
        a.Pattern = (x, y, b) => Art.Mix(b, Hex(0xFFC03A), (x - 92 + (y - 60) * 0.6) / 50); a.Tube(0xD82A12, 64, 70, 16, 92, 70, 22, 114, 56, 15, 124, 34, 10, 130, 18, 10); a.Pattern = null;
        for (int i = 0; i < 6; i++) a.Tube(f[Math.Min(4, i)], 96, 56, 9, 112 - i * 7, 14 + i * 5, 9, 134 - i * 16, -32 + i * 9, 2); a.Oval(0xF7701A, 134, 14, 14, 12); for (int i = 0; i < 4; i++) a.Tube(f[i + 1], 130, 6, 3, 122 - i * 4, -8 + i * 3, 3, 120 - i * 9, -18 + i * 6, 0.8);
        a.Fur = 0; a.Shine = 0.5; a.Shape(0xF3C53A, 0.2, 4, 145, 9, 164, 16, 160, 24, 156, 19, 145, 20); a.Eye(138, 11, 4.4, 0x2A6ADA);
    }
    static void EyeHorror(Art a)
    {
        int c = 0xA8486E; a.Shine = 0.55; a.Fur = 0.3; Paint warts = (x, y, b) => Art.Mix(b, Hex(0x5E1F45), Art.Noise(x * 0.2 + 80, y * 0.2 + 11) > 0.66 ? 0.7 : 0); int[] iris = { 0x4AD05A, 0x3AA0F0, 0xF0B020, 0xC050F0, 0xF05030, 0x30D0C0, 0xF0E040 };
        for (int i = 0; i < 7; i++) { double t = (i - 3) / 3.0, bx = 100 + t * 34, tx = 100 + t * 78, ty = -18 + Math.Abs(t) * 34 + (i % 2) * 8; a.Pattern = warts; a.Tube(Dark(c, 0.85), bx, 34, 6, (bx + tx) / 2 + (i % 2 == 0 ? 6 : -6), 10 + Math.Abs(t) * 12, 4, tx, ty, 3.5); a.Pattern = null; a.Oval(c, tx, ty, 9, 9); a.Eye(tx + 1, ty, 6.8, iris[i], i % 2 == 0); }
        a.Pattern = warts; for (int i = 0; i < 5; i++) a.Tube(Dark(c, 0.75), 68 + i * 16, 92, 7, 62 + i * 18, 108, 5, 70 + i * 17, 116, 3.5, 60 + i * 20, 121, 1.2); a.Oval(c, 100, 62, 46, 43); a.Pattern = null;
        a.Shape(0x2A0814, 0.45, 8, 66, 76, 100, 80, 134, 76, 122, 96, 100, 101, 78, 96); a.Tube(0xE0607A, 88, 94, 5, 104, 95, 6, 114, 92, 4); for (int i = 0; i < 8; i++) { double x = 70 + i * 8; a.Shape(0xF7F0D8, 0, 2, x, 77 + Math.Sin((i + 0.5) / 8 * 3.14) * 2, x + 6, 77 + Math.Sin((i + 0.5) / 8 * 3.14) * 2, x + 3, 87); if (i > 0 && i < 7) a.Shape(0xE8DEC0, 0, 2, x + 1, 97 - Math.Abs(i - 3.5), x + 6, 97 - Math.Abs(i - 3.5), x + 3.5, 89); }
        a.Eye(101, 50, 21, 0xE8B818, true); a.Tube(Dark(c, 0.8), 78, 36, 4.5, 100, 27, 5.5, 122, 36, 4.5);
    }

    static void Main(string[] args)
    {
        var all = new Dictionary<string, Action<Art>> { { "Cat", Cat }, { "Corgi", Corgi }, { "Rabbit", Rabbit }, { "Duck", Duck }, { "Turtle", Turtle }, { "Frog", Frog }, { "Penguin", Penguin }, { "Pig", Pig }, { "Fox", Fox }, { "Elephant", Elephant },
            { "Mythical - Unicorn", Unicorn }, { "Mythical - Dragon", Dragon }, { "Mythical - Hydra", Hydra }, { "Mythical - Phoenix", Phoenix }, { "Mythical - Many-Eyed Horror", EyeHorror } };
        foreach (var k in all)
        {
            string path = Path.Combine(args[0], k.Key + ".png"); if (File.Exists(path)) { Console.WriteLine("kept existing " + path); continue; }
            var a = new Art(); k.Value(a); a.Save(path); Console.WriteLine("made " + k.Key);
        }
    }
}
