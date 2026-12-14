// Generates seamless 512x512 textures for the 3D Maze screensaver.
// Usage: MakeTextures.exe <folder containing Walls, Floors and Cielings>
// Existing files are never overwritten.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

struct C
{
    public double R, G, B;
    public C(double r, double g, double b) { R = r; G = g; B = b; }
    public static C Hex(int h) { return new C(((h >> 16) & 255) / 255.0, ((h >> 8) & 255) / 255.0, (h & 255) / 255.0); }
    public static C operator *(C a, double k) { return new C(a.R * k, a.G * k, a.B * k); }
    public static C operator +(C a, C b) { return new C(a.R + b.R, a.G + b.G, a.B + b.B); }
    public static C Mix(C a, C b, double t) { t = T.Sat(t); return a * (1 - t) + b * t; }
}

// One surface point: color, height (for lighting), shine, and glow (ignores lighting)
struct P { public C Col; public double H, Shine, Glow; }
delegate P Surface(double u, double v);

static class T
{
    const int Out = 512, SS = 2, N = Out * SS;

    public static double Sat(double x) { return x < 0 ? 0 : x > 1 ? 1 : x; }
    static double Step(double a, double b, double x) { double t = Sat((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    static double Frac(double x) { return x - Math.Floor(x); }
    static int Mod(int a, int n) { int r = a % n; return r < 0 ? r + n : r; }
    static double Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16; h *= 2246822519u; h ^= h >> 13;
            return h / 4294967295.0;
        }
    }
    // Smooth noise that repeats every px by py cells, so edges always line up
    static double Noise(double x, double y, int px, int py, int s)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        int x0 = Mod(xi, px), x1 = Mod(xi + 1, px), y0 = Mod(yi, py), y1 = Mod(yi + 1, py);
        double a = Hash(x0, y0, s), b = Hash(x1, y0, s), c = Hash(x0, y1, s), d = Hash(x1, y1, s);
        return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
    }
    static double Fbm(double u, double v, int px, int py, int oct, int s)
    {
        double sum = 0, amp = 0.5, tot = 0;
        for (int i = 0; i < oct; i++) { sum += amp * Noise(u * px, v * py, px, py, s + i * 17); tot += amp; amp *= 0.5; px *= 2; py *= 2; }
        return sum / tot;
    }
    // Cell pattern: distance to the nearest edge, distance to the centre, and which cell
    static void Cells(double u, double v, int nx, int ny, double jitter, int s, out double edge, out double centre, out int id)
    {
        double x = u * nx, y = v * ny; int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double f1 = 99, f2 = 99; id = 0;
        for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++)
        {
            int cx = xi + i, cy = yi + j, hx = Mod(cx, nx), hy = Mod(cy, ny);
            double dx = cx + 0.5 + (Hash(hx, hy, s) - 0.5) * jitter - x, dy = cy + 0.5 + (Hash(hx, hy, s + 1) - 0.5) * jitter - y;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d < f1) { f2 = f1; f1 = d; id = hy * nx + hx; } else if (d < f2) f2 = d;
        }
        edge = f2 - f1; centre = f1;
    }
    // Rows of blocks, each row shifted. Returns distance to the block edge in texture units.
    static double Blocks(double u, double v, int cols, int rows, double shift, out int id, out double bu, out double bv)
    {
        int row = Mod((int)Math.Floor(v * rows), rows);
        double x = u * cols + (row % 2) * shift; int col = Mod((int)Math.Floor(x), cols);
        bu = Frac(x); bv = Frac(v * rows); id = row * cols + col;
        return Math.Min(Math.Min(bu, 1 - bu) / cols, Math.Min(bv, 1 - bv) / rows);
    }
    static P Pt(C c, double h, double shine = 0, double glow = 0) { return new P { Col = c, H = h, Shine = shine, Glow = glow }; }

    // ---------- Walls ----------
    static P MossyStone(double u, double v)
    {
        double wu = u + (Fbm(u, v, 6, 6, 3, 1) - 0.5) * 0.02, wv = v + (Fbm(u, v, 6, 6, 3, 5) - 0.5) * 0.02;
        int id; double bu, bv, e = Blocks(wu, wv, 3, 5, 0.5, out id, out bu, out bv);
        double n = Fbm(u, v, 12, 12, 5, 9), body = Step(0.004, 0.026, e);
        C stone = C.Mix(C.Hex(0x5E625F), C.Hex(0x9A9A8E), Hash(id, 3, 2) * 0.6 + n * 0.5);
        double moss = Step(0.5, 0.68, Fbm(u, v, 5, 5, 5, 40) + (1 - Step(0.0, 0.05, e)) * 0.16);
        C col = C.Mix(C.Hex(0x2B2C28), stone, body);
        col = C.Mix(col, C.Mix(C.Hex(0x2F4A1C), C.Hex(0x6E8F35), Fbm(u, v, 40, 40, 3, 60)), moss * 0.85);
        return Pt(col, body * 0.030 + n * 0.018 + moss * 0.006 * Fbm(u, v, 60, 60, 2, 61));
    }
    static P Sandstone(double u, double v)
    {
        int id; double bu, bv, e = Blocks(u, v, 2, 4, 0.5, out id, out bu, out bv);
        double n = Fbm(u, v, 8, 8, 5, 3), strata = Fbm(u + n * 0.02, v, 3, 40, 3, 70), body = Step(0.002, 0.012, e);
        C col = C.Mix(C.Hex(0xB98A4E), C.Hex(0xEBCB8E), strata * 0.65 + Hash(id, 1, 8) * 0.35);
        col = C.Mix(col, C.Hex(0x9C6B38), Step(0.6, 0.8, n) * 0.5);
        double pits = Step(0.70, 0.80, Fbm(u, v, 36, 36, 2, 33));
        col = C.Mix(C.Hex(0x5E4325), col * (1 - pits * 0.3), body);
        return Pt(col, body * 0.016 + strata * 0.005 + n * 0.006 - pits * 0.006);
    }
    static P Hedge(double u, double v)
    {
        P best = Pt(C.Hex(0x0B1E0A), 0);
        for (int layer = 0; layer < 5; layer++) // leaves stacked from back to front
        {
            int n = 15; double ox = u + layer * 0.137, oy = v + layer * 0.291, x = ox * n, y = oy * n; int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
            {
                int hx = Mod(xi + i, n), hy = Mod(yi + j, n), s = 100 + layer * 10;
                double dx = x - (xi + i + Hash(hx, hy, s)), dy = y - (yi + j + Hash(hx, hy, s + 1)), a = Hash(hx, hy, s + 2) * 6.283;
                double lx = dx * Math.Cos(a) + dy * Math.Sin(a), ly = -dx * Math.Sin(a) + dy * Math.Cos(a);
                double w = 0.36 * (1 - (lx / 0.85) * (lx / 0.85)); // pointed leaf outline
                if (Math.Abs(lx) > 0.85 || Math.Abs(ly) > w) continue;
                double r = Math.Abs(ly) / Math.Max(w, 0.001), h = 0.008 + layer * 0.006 + (1 - r * r) * 0.009 - (Math.Abs(ly) < 0.03 ? 0.003 : 0);
                if (h <= best.H) continue;
                C c = C.Mix(C.Hex(0x1C5218), C.Hex(0x6DB33A), Hash(hx, hy, s + 3) * 0.55 + layer * 0.11) * (0.55 + layer * 0.11);
                if (Math.Abs(ly) < 0.03) c = c * 1.25;
                best = Pt(c, h, 0.12);
            }
        }
        return best;
    }
    static P SpacePanels(double u, double v)
    {
        int id; double bu, bv, e = Blocks(u, v, 2, 2, 0, out id, out bu, out bv);
        double brushed = Fbm(u, v, 4, 160, 2, 12), dirt = Fbm(u, v, 6, 6, 5, 14), body = Step(0.004, 0.010, e);
        C col = C.Mix(C.Hex(0x66727E), C.Hex(0x9BA8B3), brushed * 0.6 + Hash(id, 4, 4) * 0.4) * (0.78 + dirt * 0.4);
        double h = body * 0.014, glow = 0;
        double rx = Math.Min(bu, 1 - bu), ry = Math.Min(bv, 1 - bv), rd = Math.Sqrt((rx - 0.09) * (rx - 0.09) + (ry - 0.09) * (ry - 0.09));
        if (rd < 0.028) { h += Math.Sqrt(0.028 * 0.028 - rd * rd) * 0.35; col = col * 1.1; }
        double inset = Math.Max(Math.Abs(bu - 0.5) - 0.30, Math.Abs(bv - 0.5) - 0.30);
        h -= (1 - Step(-0.02, 0.0, inset)) * 0.008;
        if (id == 0 || id == 3)
        {
            double slot = Math.Abs(Frac(bv * 12) - 0.5);
            if (Math.Abs(bu - 0.5) < 0.22 && Math.Abs(bv - 0.5) < 0.21) { double k = Step(0.12, 0.24, slot); h -= (1 - k) * 0.012; col = col * (0.35 + 0.65 * k); }
        }
        else
        {
            double bar = Math.Max(Math.Abs(bu - 0.5) - 0.2, Math.Abs(bv - 0.5) - 0.035);
            if (bar < 0) { col = C.Mix(C.Hex(0x19C8E8), C.Hex(0xD5FBFF), Step(0, -0.03, bar)); glow = 1; }
            else col = col + C.Hex(0x19C8E8) * (0.45 * Math.Exp(-bar * 14));
        }
        col = C.Mix(C.Hex(0x14181C), col, body);
        return Pt(col, h, 0.45, glow);
    }
    static P OakPanels(double u, double v)
    {
        int id; double bu, bv; Blocks(u, v, 2, 1, 0, out id, out bu, out bv);
        double d = Math.Min(Math.Min(bu, 1 - bu) * 0.5, Math.Min(bv, 1 - bv));
        bool rail = d == Math.Min(bv, 1 - bv) && d < 0.07;
        double gu = rail ? v : u, gv = rail ? u : v;
        double warp = Fbm(gu, gv, 5, 2, 4, 21), grain = Fbm(gu + warp * 0.03, gv, 70, 3, 3, 25), ring = 0.5 + 0.5 * Math.Sin((gu * 8 + warp * 3.2) * 6.283);
        C col = C.Mix(C.Hex(0x4A2611), C.Hex(0x9A5C2B), grain * 0.65 + ring * 0.3);
        double groove = Math.Exp(-Math.Pow((d - 0.07) / 0.006, 2)), bevel = Step(0.075, 0.115, d);
        double seam = Step(0.0, 0.004, d);
        return Pt(col * (1 - groove * 0.5) * (0.4 + 0.6 * seam), 0.012 * seam - groove * 0.010 + bevel * 0.014 + grain * 0.002, 0.3);
    }
    static P DungeonBlue(double u, double v)
    {
        double wu = u + (Fbm(u, v, 8, 8, 3, 2) - 0.5) * 0.03, wv = v + (Fbm(u, v, 8, 8, 3, 6) - 0.5) * 0.03, e, c; int id;
        Cells(wu, wv, 6, 7, 0.75, 50, out e, out c, out id);
        double n = Fbm(u, v, 14, 14, 5, 15), body = Step(0.04, 0.30, e);
        C col = C.Mix(C.Hex(0x35425E), C.Hex(0x8294B8), Hash(id, 2, 5) * 0.55 + n * 0.55);
        col = C.Mix(C.Hex(0x12151F), col, Step(0.03, 0.14, e));
        return Pt(col, body * 0.045 + n * 0.014, 0.15);
    }

    // ---------- Floors ----------
    static P MarbleChecker(double u, double v)
    {
        int id; double bu, bv, e = Blocks(u, v, 2, 2, 0, out id, out bu, out bv); bool dark = id == 0 || id == 3;
        double w = Fbm(u, v, 4, 4, 6, dark ? 31 : 37), vein = Math.Pow(1 - Math.Abs(2 * Fbm(u + w * 0.12, v + w * 0.1, 4, 4, 5, dark ? 41 : 47) - 1), 14);
        C col = dark ? C.Mix(C.Hex(0x15171C) * (0.8 + w * 0.7), C.Hex(0xB9BBC4), vein * 0.55) : C.Mix(C.Hex(0xF1EEE8) * (0.86 + w * 0.2), C.Hex(0x8B8E98), vein * 0.6);
        double body = Step(0.001, 0.005, e);
        return Pt(C.Mix(C.Hex(0x6B675F), col, body), body * 0.005, 0.5);
    }
    static P Cobblestone(double u, double v)
    {
        double e, c; int id; Cells(u, v, 8, 8, 0.62, 80, out e, out c, out id);
        double n = Fbm(u, v, 20, 20, 4, 81), dome = Step(0.03, 0.55, e);
        C col = C.Mix(C.Hex(0x6B6259), C.Hex(0xB3A793), Hash(id, 7, 1) * 0.7 + n * 0.35);
        if (Hash(id, 9, 4) > 0.78) col = C.Mix(col, C.Hex(0x8A5F4B), 0.6);
        col = C.Mix(C.Mix(C.Hex(0x2C2620), C.Hex(0x4A4034), n), col, Step(0.05, 0.16, e));
        return Pt(col, dome * 0.045 + n * 0.008, 0.12);
    }
    static P OakPlanks(double u, double v)
    {
        int row = Mod((int)Math.Floor(v * 6), 6); double off = Hash(row, 1, 90), x = Frac(u + off), bv = Frac(v * 6);
        int half = x < 0.5 ? 0 : 1; double bu = Frac(x * 2), e = Math.Min(Math.Min(bu, 1 - bu) / 2, Math.Min(bv, 1 - bv) / 6); int id = row * 2 + half;
        double warp = Fbm(u, v, 3, 12, 4, 91 + id * 3), grain = Fbm(u, v + warp * 0.012, 4, 110, 3, 95), ring = 0.5 + 0.5 * Math.Sin((bv * 2.2 + warp * 2.6) * 6.283);
        C col = C.Mix(C.Hex(0x8A5426), C.Hex(0xD9A05B), grain * 0.55 + ring * 0.18 + Hash(id, 5, 5) * 0.35);
        double body = Step(0.001, 0.005, e);
        return Pt(C.Mix(C.Hex(0x2E1A0B), col, body), body * 0.008 + grain * 0.002, 0.3);
    }
    static P HexTiles(double u, double v)
    {
        // 6 columns by 7 rows is close enough to regular hexagons and still repeats exactly
        double best = 99, second = 99; int id = 0, nx = 6, ny = 8; double x = u * nx, y = v * ny; int yi = (int)Math.Floor(y);
        for (int j = -1; j <= 2; j++)
        {
            int cy = yi + j; double shift = Mod(cy, 2) * 0.5; int xi = (int)Math.Floor(x - shift);
            for (int i = -1; i <= 2; i++)
            {
                double dx = (xi + i + shift - x), dy = (cy - y) * 0.82, d = Math.Sqrt(dx * dx + dy * dy);
                if (d < best) { second = best; best = d; id = Mod(cy, ny) * 100 + Mod(xi + i, nx); } else if (d < second) second = d;
            }
        }
        double e = second - best, body = Step(0.04, 0.16, e), n = Fbm(u, v, 10, 10, 4, 110), k = Hash(id, 3, 77);
        C tile = k < 0.42 ? C.Hex(0x1F6F78) : k < 0.72 ? C.Hex(0x2E9C9A) : k < 0.9 ? C.Hex(0xE9E2CF) : C.Hex(0xD98A3D);
        return Pt(C.Mix(C.Hex(0xB9B2A2) * 0.75, tile * (0.82 + n * 0.35), Step(0.04, 0.09, e)), body * 0.012, 0.55);
    }
    static P Slate(double u, double v)
    {
        double wu = u + (Fbm(u, v, 10, 10, 3, 121) - 0.5) * 0.015, wv = v + (Fbm(u, v, 10, 10, 3, 125) - 0.5) * 0.015, e, c; int id;
        Cells(wu, wv, 3, 3, 0.95, 124, out e, out c, out id);
        double n = Fbm(u, v, 6, 14, 6, 130 + id % 3), layers = Math.Floor(n * 7) / 7, body = Step(0.02, 0.07, e), k = Hash(id, 1, 60);
        C baseCol = k < 0.35 ? C.Hex(0x56636E) : k < 0.7 ? C.Hex(0x6C6A72) : C.Hex(0x57695F);
        C col = C.Mix(C.Hex(0x8E8778) * 0.7, baseCol * (0.7 + n * 0.75), body);
        return Pt(col, body * 0.016 + layers * 0.014 + n * 0.006, 0.2);
    }
    static P ArcadeCarpet(double u, double v)
    {
        double fuzz = Noise(u * 170, v * 170, 170, 170, 140); C col = C.Hex(0x120A2E); double glow = 0.5;
        C[] neon = { C.Hex(0xFF2E9A), C.Hex(0x16E0E0), C.Hex(0xFFD21F), C.Hex(0x7CFF3A), C.Hex(0xFF7A1A) };
        int n = 5; double x = u * n, y = v * n; int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
        {
            int hx = Mod(xi + i, n), hy = Mod(yi + j, n);
            double dx = x - (xi + i + 0.25 + 0.5 * Hash(hx, hy, 141)), dy = y - (yi + j + 0.25 + 0.5 * Hash(hx, hy, 142)), a = Hash(hx, hy, 143) * 6.283;
            double lx = dx * Math.Cos(a) + dy * Math.Sin(a), ly = -dx * Math.Sin(a) + dy * Math.Cos(a), r = Math.Sqrt(dx * dx + dy * dy), d;
            int kind = (int)(Hash(hx, hy, 144) * 3.999);
            if (kind == 0) d = Math.Abs(r - 0.24) - 0.045;                                                                  // ring
            else if (kind == 1) d = Math.Max(Math.Abs(ly - 0.10 * Math.Sin(lx * 14)) - 0.045, Math.Abs(lx) - 0.42);       // squiggle
            else if (kind == 2) d = Math.Abs(Math.Max(-ly - 0.16, Math.Max(ly * 0.5 + lx * 0.866, ly * 0.5 - lx * 0.866) - 0.16)) - 0.04; // triangle
            else d = r * (1 + 0.45 * Math.Cos(Math.Atan2(ly, lx) * 5)) - 0.20;                                              // star
            col = C.Mix(col, neon[(int)(Hash(hx, hy, 145) * 4.999)], 1 - Step(-0.012, 0.012, d));
        }
        double e, c; int id; Cells(u, v, 14, 14, 1, 150, out e, out c, out id);
        if (Hash(id, 1, 2) > 0.55) col = C.Mix(col, C.Hex(0x8C7BFF), (1 - Step(0.05, 0.09, c)) * 0.9);
        return Pt(col * (0.72 + fuzz * 0.42), fuzz * 0.004, 0, glow);
    }

    // ---------- Ceilings ----------
    static P CloudySky(double u, double v)
    {
        double w = Fbm(u, v, 3, 3, 4, 160), n = Fbm(u + w * 0.15, v + w * 0.12, 4, 4, 7, 165), lit = Fbm(u + w * 0.15 + 0.02, v + w * 0.12 + 0.03, 4, 4, 7, 165);
        double cloud = Step(0.46, 0.68, n);
        C c = C.Mix(C.Hex(0xC3CFE2), C.Hex(0xFFFFFF), 0.65 + (n - lit) * 7);
        return Pt(C.Mix(C.Mix(C.Hex(0x2F6FC4), C.Hex(0x6FA8E6), w), c, cloud), 0, 0, 1);
    }
    static P StarryNight(double u, double v)
    {
        double w = Fbm(u, v, 3, 3, 4, 170), neb = Fbm(u + w * 0.25, v + w * 0.2, 3, 3, 6, 171), neb2 = Fbm(u - w * 0.2, v + w * 0.3, 4, 4, 6, 178);
        C col = C.Hex(0x05071A) + C.Hex(0x5A2A9C) * (Step(0.45, 0.8, neb) * 0.95) + C.Hex(0x136A9E) * (Step(0.48, 0.8, neb2) * 0.8);
        foreach (int n in new[] { 34, 13 })
        {
            double e, c; int id; Cells(u, v, n, n, 0.8, 180 + n, out e, out c, out id); double b = Hash(id, n, 3);
            if (b > 0.45) { double size = n == 13 ? 0.030 : 0.055, i = Math.Exp(-(c * c) / (size * size * (0.5 + b))); col = col + C.Mix(C.Hex(0xA9C8FF), C.Hex(0xFFE9C4), Hash(id, n, 4)) * (i * (0.5 + b * 0.8)); if (n == 13 && b > 0.8) col = col + C.Hex(0x7FA6FF) * (0.30 * Math.Exp(-c * 13)); }
        }
        return Pt(col, 0, 0, 1);
    }
    static P OfficeTiles(double u, double v)
    {
        int id; double bu, bv, e = Blocks(u, v, 2, 2, 0, out id, out bu, out bv);
        if (e < 0.014) return Pt(C.Hex(0xE9E9E4), 0.012 - Math.Abs(e - 0.0) * 0.1, 0.1);
        double n = Fbm(u, v, 30, 30, 4, 190), ec, c; int cid; Cells(u, v, 44, 44, 0.95, 191, out ec, out c, out cid);
        double r = Hash(cid, 1, 9), hole = r > 0.42 ? 1 - Step(0.10 + r * 0.14, 0.17 + r * 0.16, c) : 0;
        double worm = 1 - Step(0.0, 0.05, Math.Abs(Fbm(u, v, 22, 22, 2, 195) - 0.5)); worm *= Step(0.56, 0.66, Fbm(u, v, 16, 16, 2, 197));
        double pit = Math.Max(hole, worm * 0.8), stain = Step(0.62, 0.78, Fbm(u, v, 3, 3, 4, 199));
        C col = C.Mix(C.Hex(0xDAD8CE) * (0.92 + n * 0.14), C.Hex(0xB89B62), stain * 0.25);
        return Pt(col * (1 - pit * 0.55), -pit * 0.007 + n * 0.002 - 0.004);
    }
    static P WoodBeams(double u, double v)
    {
        double b = Math.Abs(Frac(u * 2) - 0.5); bool beam = b < 0.13;
        double warp = Fbm(u, v, 6, 3, 4, 201), grain = Fbm(u + warp * 0.02, v, beam ? 80 : 60, 4, 3, beam ? 203 : 205), plank = Frac(u * 8), e = Math.Min(plank, 1 - plank);
        int id = Mod((int)Math.Floor(u * 8), 8);
        if (beam)
        {
            double edge = Step(0.13, 0.10, b), crack = Step(0.70, 0.78, Fbm(u + warp * 0.02, v, 40, 2, 2, 209));
            return Pt(C.Mix(C.Hex(0x2C170A), C.Hex(0x6A3F1E), grain) * (1 - crack * 0.5), 0.030 + edge * 0.018 + grain * 0.006 - crack * 0.008, 0.08);
        }
        double shade = 0.55 + 0.45 * Step(0.13, 0.24, b), seam = Step(0.0, 0.04, e);
        return Pt(C.Mix(C.Hex(0x9B6A38), C.Hex(0xD8AC6C), grain * 0.7 + Hash(id, 2, 2) * 0.3) * shade * (0.4 + 0.6 * seam), seam * 0.006 + grain * 0.002);
    }
    static P PressedTin(double u, double v)
    {
        int id; double bu, bv, e = Blocks(u, v, 2, 2, 0, out id, out bu, out bv); double x = bu - 0.5, y = bv - 0.5, r = Math.Sqrt(x * x + y * y), a = Math.Atan2(y, x), sq = Math.Max(Math.Abs(x), Math.Abs(y));
        double h = 0;
        h += 0.010 * Math.Exp(-Math.Pow((sq - 0.465) / 0.014, 2));                                            // square frame
        h += 0.006 * Math.Exp(-Math.Pow((sq - 0.42) / 0.008, 2));
        h += 0.008 * Math.Exp(-Math.Pow((r - 0.35) / 0.012, 2));                                              // ring
        double petal = 0.17 + 0.12 * Math.Abs(Math.Cos(a * 4)); h += 0.018 * (1 - Step(petal - 0.05, petal, r)) * (0.65 + 0.35 * Math.Abs(Math.Cos(a * 4))); // flower
        if (r < 0.07) h += 0.35 * Math.Sqrt(0.07 * 0.07 - r * r);
        double cx = Math.Abs(x) - 0.335, cy = Math.Abs(y) - 0.335, cr = Math.Sqrt(cx * cx + cy * cy); if (cr < 0.045) h += 0.4 * Math.Sqrt(0.045 * 0.045 - cr * cr);
        double n = Fbm(u, v, 10, 10, 5, 211);
        C col = C.Mix(C.Hex(0x8F7A45), C.Hex(0xD9BE78), 0.45 + n * 0.4);
        col = C.Mix(col, C.Hex(0x4B7F6C), Step(0.60, 0.78, n) * 0.35);
        return Pt(col, h, 0.7);
    }
    static P PaintedCoffers(double u, double v)
    {
        int id; double bu, bv; Blocks(u, v, 2, 2, 0, out id, out bu, out bv); double x = bu - 0.5, y = bv - 0.5, sq = Math.Max(Math.Abs(x), Math.Abs(y)), r = Math.Sqrt(x * x + y * y), a = Math.Atan2(y, x);
        double n = Fbm(u, v, 12, 12, 5, 221); C cream = C.Hex(0xEFE3C8) * (0.9 + n * 0.15), gold = C.Hex(0xD9A93A) * (0.85 + n * 0.3), blue = C.Hex(0x1F3F86) * (0.8 + n * 0.45);
        if (sq > 0.40) return Pt(cream, 0.040, 0.1);
        if (sq > 0.375) return Pt(gold, 0.034 + 0.006 * Math.Sin((sq - 0.375) / 0.025 * 3.1416), 0.6);
        if (sq > 0.33) return Pt(cream * 0.93, 0.016 + (sq - 0.33) * 0.35, 0.1);
        if (sq > 0.315) return Pt(gold, 0.014, 0.6);
        double star = 0.10 + 0.11 * Math.Pow(Math.Abs(Math.Cos(a * 4)), 3);
        if (r < star) return Pt(gold, 0.006 + 0.010 * (1 - r / star), 0.6);
        double dots = Math.Sqrt(Math.Pow(Math.Abs(x) - 0.25, 2) + Math.Pow(Math.Abs(y) - 0.25, 2));
        if (dots < 0.022) return Pt(gold, 0.006, 0.6);
        return Pt(blue, 0, 0.1);
    }

    static Bitmap Render(Surface f)
    {
        var p = new P[N * N];
        Parallel.For(0, N, y => { for (int x = 0; x < N; x++) p[y * N + x] = f((x + 0.5) / N, (y + 0.5) / N); });
        double lx = -0.45, ly = -0.55, lz = 0.70; // light from the upper left
        var lit = new C[N * N];
        Parallel.For(0, N, y =>
        {
            for (int x = 0; x < N; x++)
            {
                P q = p[y * N + x]; int x0 = (x + N - 1) % N, x1 = (x + 1) % N, y0 = (y + N - 1) % N, y1 = (y + 1) % N;
                double dx = (p[y * N + x1].H - p[y * N + x0].H) * N / 2, dy = (p[y1 * N + x].H - p[y0 * N + x].H) * N / 2;
                double l = Math.Sqrt(dx * dx + dy * dy + 1), nx = -dx / l, ny = -dy / l, nz = 1 / l;
                double diff = Math.Max(0, nx * lx + ny * ly + nz * lz), hz = (lz + 1), hl = Math.Sqrt(lx * lx + ly * ly + hz * hz);
                double spec = Math.Pow(Math.Max(0, (nx * lx + ny * ly + nz * hz) / hl), 40) * q.Shine;
                double flat = Math.Pow(hz / hl, 40) * q.Shine; // keep flat areas at their own color
                double light = 0.36 + 0.92 * diff; light = light * (1 - q.Glow) + q.Glow;
                C c = q.Col * light; double s = (spec - flat) * (1 - q.Glow) * 0.8; if (s < 0) s = 0;
                lit[y * N + x] = new C(Sat(c.R + s), Sat(c.G + s), Sat(c.B + s));
            }
        });
        var bmp = new Bitmap(Out, Out, PixelFormat.Format24bppRgb);
        var d = bmp.LockBits(new Rectangle(0, 0, Out, Out), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        var raw = new byte[d.Stride * Out];
        for (int y = 0; y < Out; y++) for (int x = 0; x < Out; x++)
        {
            C c = new C(); for (int j = 0; j < SS; j++) for (int i = 0; i < SS; i++) c = c + lit[(y * SS + j) * N + x * SS + i];
            c = c * (255.0 / (SS * SS)); int o = y * d.Stride + x * 3; raw[o] = (byte)c.B; raw[o + 1] = (byte)c.G; raw[o + 2] = (byte)c.R;
        }
        Marshal.Copy(raw, 0, d.Scan0, raw.Length); bmp.UnlockBits(d); return bmp;
    }
    static void Save(string root, string folder, string name, Surface f)
    {
        string path = Path.Combine(root, folder, name + ".bmp");
        if (File.Exists(path)) { Console.WriteLine("kept existing " + path); return; }
        using (var b = Render(f)) b.Save(path, ImageFormat.Bmp);
        Console.WriteLine("made " + path);
    }
    static void Main(string[] a)
    {
        string r = a[0];
        Save(r, "Walls", "Mossy Stone", MossyStone); Save(r, "Walls", "Sandstone Blocks", Sandstone); Save(r, "Walls", "Hedge", Hedge);
        Save(r, "Walls", "Space Station", SpacePanels); Save(r, "Walls", "Oak Panels", OakPanels); Save(r, "Walls", "Blue Dungeon", DungeonBlue);
        Save(r, "Floors", "Marble Checkerboard", MarbleChecker); Save(r, "Floors", "Cobblestone", Cobblestone); Save(r, "Floors", "Oak Planks", OakPlanks);
        Save(r, "Floors", "Hex Tiles", HexTiles); Save(r, "Floors", "Slate", Slate); Save(r, "Floors", "Arcade Carpet", ArcadeCarpet);
        Save(r, "Cielings", "Cloudy Sky", CloudySky); Save(r, "Cielings", "Starry Night", StarryNight); Save(r, "Cielings", "Office Tiles", OfficeTiles);
        Save(r, "Cielings", "Wood Beams", WoodBeams); Save(r, "Cielings", "Pressed Tin", PressedTin); Save(r, "Cielings", "Painted Coffers", PaintedCoffers);
    }
}
