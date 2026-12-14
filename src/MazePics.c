/* MAZEPICS.dll - sits between the old 3D Maze program and Windows' OPENGL32.dll.
 * Everything passes straight through, except three of Maze's built-in pictures:
 *     the rat                 -> rat_00.raw, rat_01.raw ...  (creatures)
 *     the floating OpenGL sign-> txt_00.raw ...              (lines of text)
 *     the special wall picture-> pic_00.raw ...              (photos, one per wall)
 * The .raw files are made by "Windows 98 Advanced.scr" in the folder named by the MAZE_ART
 * environment variable: six 32-bit integers (width, height, shape, used width, used height, blocky) then RGBA rows,
 * bottom row first. The picture fills the used part, from the bottom left corner; the rest is empty.
 * Width and height must be powers of two; shape is the real width / height x 1000.
 * Only OpenGL 1.1 features are used, because that is all this old program may be given.
 * Without that folder, Maze looks the way it always did.
 * Built by build-mazepics.sh.
 */
#define S __attribute__((stdcall))
typedef unsigned int u;
typedef void *P;

P S CreateFileA(const char *, u, u, P, u, u, P);
int S DeleteFileA(const char *);
int S ReadFile(P, void *, u, u *, P);
int S CloseHandle(P);
u S GetFileSize(P, u *);
u S GetEnvironmentVariableA(const char *, char *, u);
P S LoadLibraryA(const char *);
P S GetProcAddress(P, const char *);
u S GetTickCount(void);
void S Sleep(u);
P S OpenEventA(u, int, const char *);
int S SetEvent(P);
u S WaitForSingleObject(P, u);
P S VirtualAlloc(P, u, u, u);
int S VirtualFree(P, u, u);
int S VirtualProtect(P, u, u, u *);
typedef unsigned short W;
u S GetEnvironmentVariableW(const W *, W *, u);
#include "OwnSettings.h"
#include "Smooth.h"
int __attribute__((cdecl)) wsprintfA(char *, const char *, ...);

#define TEX2D 0x0DE1
enum { NONE = -1, RAT = 0, TEXT = 1, PIC = 2, KINDS = 3 };

static P gl;
static char dir[400];
static void (S *rTexImage)(u, int, int, int, int, int, u, u, const void *);
static void (S *rBind)(u, u);
static void (S *rBegin)(u);
static void (S *rEnd)(void);
static void (S *rV3)(float, float, float);
static void (S *rT2)(float, float);
static void (S *rT2d)(double, double);
static void (S *rGen)(int, u *);
static void (S *rParam)(u, u, int);
static void (S *rGetF)(u, float *);
static void (S *rGetI)(u, int *);
static void (S *rStore)(u, int);

/* ---- walking speed ----
 * Maze moves everything a fixed bit in every frame, and made 40 frames a second. It now makes as many as the monitor
 * shows (see Smooth.h), so everything moves by less at a time: "finer" is how many of our frames go into one of Maze's.
 * Walking one square, or making one turn, took 18 of those (so does each creature). 26 = about 30% slower than 18.
 * The settings window can change these three, through MAZE_TUNE="steps,percent,hide text". */
static int walkSteps = 26, speedPercent = 75, hideText = 0;
static void readTuning(void)
{
    char b[40]; u n = GetEnvironmentVariableA("MAZE_TUNE", b, 40), i; int v[3] = { 0, 0, 0 }, k = 0;
    if (n == 0 || n >= 40) return;
    for (i = 0; i < n; i++) if (b[i] == ',') { if (++k > 2) return; } else if (b[i] >= '0' && b[i] <= '9' && v[k] < 10000) v[k] = v[k] * 10 + b[i] - '0'; else return;
    if (k != 2) return;
    if (v[0] >= 4 && v[0] <= 200) walkSteps = v[0];
    if (v[1] >= 10 && v[1] <= 100) speedPercent = v[1];
    hideText = v[2] == 1;
}
static double finer = 1;
#ifndef NATURAL_MS
#define NATURAL_MS 25
#endif
static int whole(double x) { int n = (int)(x + 0.5); return n < 1 ? 1 : n; }
static void smallSteps(void)
{
    /* walls sinking and rising, by 1/40 of their height; turning upside down, 18 times 10 degrees; spinning things */
    float *sink = (float *)0x1001750, *rise = (float *)0x1001758, *spin = (float *)0x100175c; double *flip = (double *)0x1001738; unsigned char *flips = (unsigned char *)0x1004a3f;
    int n; u old;
    if (*(u *)sink != 0x3ccccccd || *(u *)rise != 0xbccccccd || *(u *)spin != 0x3c8efa35 || *flip != -10.0 || *flips != 18) return; /* not the program we know */
    if (!framesPerSecond) findMonitor();
    finer = NATURAL_MS * 100.0 / speedPercent * framesPerSecond / 1000;
    if (finer > 13) finer = 13;
    if (!VirtualProtect((P)0x1001000, 0x4000, 0x40, &old)) { finer = 1; return; }
    /* A hair more than needed, or rounding could leave the last step just short of the end */
    n = whole(40 * finer); *sink = (float)(1.000001 / n); *rise = -*sink;
    n = whole(18 * finer); if (n > 127) n = 127;
    *flips = n; *flip = -180.0000001 / n;
    *spin = (float)(*spin / finer);
    VirtualProtect((P)0x1001000, 0x4000, old, &old);
}
/* Some things spin by whole degrees, so those are counted as before and divided here */
static void (S *rRotated)(double, double, double, double);
static void init(void);
void S my_glRotated(double angle, double x, double y, double z)
{
    init();
    rRotated((u)__builtin_return_address(0) == 0x1002c04u ? angle / finer : angle, x, y, z);
}

static void slowWalking(void)
{
    int n = whole(walkSteps * finer);
    /* forward, curve, left, right and turn-round amounts per step, then the two step counts in the code */
    static float *const amount[5] = { (float *)0x10017b4, (float *)0x10017b8, (float *)0x10017bc, (float *)0x10017c0, (float *)0x10017b0 };
    static const u was[5] = { 0x3d638e39, 0x3ce38e39, 0xbdb2b8c3, 0x3db2b8c3, 0x3e32b8c3 };
    static u *const steps[2] = { (u *)0x1005541, (u *)0x1005599 };
    u old; int i;
    for (i = 0; i < 5; i++) if (*(u *)amount[i] != was[i]) return; /* not the program we know: leave it alone */
    if (*steps[0] != 18 || *steps[1] != 18) return;
    if (!VirtualProtect((P)0x1001000, 0x5000, 0x40, &old)) return;
    for (i = 0; i < 5; i++) *amount[i] = *amount[i] * 18.0f / n;
    *steps[0] = *steps[1] = n;
    VirtualProtect((P)0x1001000, 0x5000, old, &old);
}

static void init(void)
{
    if (gl) return;
    readTuning();
    smallSteps();
    slowWalking();
    gl = LoadLibraryA("opengl32.dll");
#define G(v, n) *(P *)&v = GetProcAddress(gl, n)
    G(rTexImage, "glTexImage2D"); G(rBind, "glBindTexture"); G(rBegin, "glBegin"); G(rEnd, "glEnd");
    G(rRotated, "glRotated"); G(rV3, "glVertex3f"); G(rT2, "glTexCoord2f"); G(rT2d, "glTexCoord2d"); G(rGen, "glGenTextures");
    G(rParam, "glTexParameteri"); G(rGetF, "glGetFloatv"); G(rGetI, "glGetIntegerv"); G(rStore, "glPixelStorei");
    {
        u n = GetEnvironmentVariableA("MAZE_ART", dir, 360);
        if (n == 0 || n >= 360) dir[0] = 0;
    }
}

/* ---- pictures ---- */
#define MAXPIC 64
static u texId[KINDS][MAXPIC];
static float aspect[KINDS][MAXPIC]; /* width / height */
static float usedS[KINDS][MAXPIC], usedT[KINDS][MAXPIC];
static int have[KINDS], next[KINDS];

static int loadOne(int kind, int n)
{
    static const char *const prefix[KINDS] = { "rat", "txt", "pic" };
    char path[460];
    P f, mem;
    u size, got = 0;
    int ok = 0, *head, align, biggest = 0;
    wsprintfA(path, "%s\\%s_%02d.raw", dir, prefix[kind], n);
    f = CreateFileA(path, 0x80000000u, 1, 0, 3, 0x80, 0);
    if (f == (P)-1) return 0;
    size = GetFileSize(f, 0);
    if (size > 24 && size < 0x4000000u && (mem = VirtualAlloc(0, size, 0x3000, 4)) != 0) {
        head = (int *)mem;
        if (ReadFile(f, mem, size, &got, 0) && got == size && head[0] > 0 && head[1] > 0 && head[0] <= 4096 && head[1] <= 4096
            && !(head[0] & (head[0] - 1)) && !(head[1] & (head[1] - 1)) && (u)head[0] * (u)head[1] * 4u + 24u == size
            && head[3] > 0 && head[3] <= head[0] && head[4] > 0 && head[4] <= head[1]) {
            rGen(1, &texId[kind][n]);
            rBind(TEX2D, texId[kind][n]);
            rParam(TEX2D, 0x2801, head[5] ? 0x2600 : 0x2703); /* when small: square dots, or smooth */
            rParam(TEX2D, 0x2800, head[5] ? 0x2600 : 0x2601); /* when large: the same */
            rParam(TEX2D, 0x2802, 0x2900); /* do not wrap at the edges */
            rParam(TEX2D, 0x2803, 0x2900);
            rGetI(0x0D33, &biggest); if (biggest < 64) biggest = 1024; /* what this graphics driver can take */
            rGetI(0x0CF5, &align); rStore(0x0CF5, 4);
            {
                int w = head[0], h = head[1], level = 0, x, y, c;
                unsigned char *px = (unsigned char *)(head + 6);
                for (;;) { /* every size down to a single dot, each half the one before */
                    int w2 = w > 1 ? w / 2 : 1, h2 = h > 1 ? h / 2 : 1, sx = w > 1, sy = h > 1;
                    if (w <= biggest && h <= biggest) rTexImage(TEX2D, level++, 0x1908, w, h, 0, 0x1908, 0x1401, px);
                    if (w == 1 && h == 1) break;
                    for (y = 0; y < h2; y++) for (x = 0; x < w2; x++) for (c = 0; c < 4; c++) {
                        const unsigned char *a = px + ((y * (sy + 1)) * w + x * (sx + 1)) * 4 + c;
                        px[(y * w2 + x) * 4 + c] = (unsigned char)((a[0] + a[sx * 4] + a[sy * w * 4] + a[sy * w * 4 + sx * 4] + 2) / 4);
                    }
                    w = w2; h = h2;
                }
            }
            rStore(0x0CF5, align);
            rBind(TEX2D, 0);
            usedS[kind][n] = (float)head[3] / (float)head[0]; usedT[kind][n] = (float)head[4] / (float)head[1];
            aspect[kind][n] = head[2] > 0 ? (float)head[2] / 1000.0f : 1.0f;
            ok = 1;
        }
        VirtualFree(mem, 0, 0x8000);
    }
    CloseHandle(f);
    DeleteFileA(path); /* makes room: only a few are kept waiting at a time */
    return ok;
}

/* ---- which object in the maze has which picture ----
 * Maze keeps one fixed record per rat, sign and wall, and has a pointer to it in a register when it
 * calls glBegin (see my_glBegin). That pointer is the key here, so an object keeps its picture however
 * far it wanders and however long it is out of sight. Choices are only dropped when a new maze is built. */
typedef struct { int kind, pic; const void *key; } Slot;
#define SLOTS 512
static Slot slot[SLOTS];
static int nSlots, complete[KINDS];
static u waited; /* total time spent waiting for pictures, in ms */

#ifdef LOGGING
P S CreateFileW(P, u, u, P, u, u, P);
int S WriteFile(P, const void *, u, u *, P);
static void note(const char *what, int kind, const void *key, int pic, int a, int b)
{
    static P f; char s[160]; u n; int len;
    if (!f) { char p[460]; wsprintfA(p, "%s.log", dir); f = CreateFileA(p, 0x40000000u, 1, 0, 2, 0x80, 0); }
    len = wsprintfA(s, "%u %s %d %p %d %d %d\r\n", GetTickCount(), what, kind, key, pic, a, b);
    WriteFile(f, s, len, &n, 0);
}
#else
#define note(a, b, c, d, e, f)
#endif

static int exists(const char *name)
{
    char path[460]; P f;
    wsprintfA(path, "%s\\%s", dir, name);
    f = CreateFileA(path, 0x80000000u, 7, 0, 3, 0x80, 0);
    if (f == (P)-1) return 0;
    CloseHandle(f);
    return 1;
}

/* The pictures are still being prepared when the maze starts. Wait briefly for the next one rather than
 * showing something else first and swapping it later. */
static int nextPicture(int kind)
{
    while (next[kind] >= have[kind] && !complete[kind]) {
        int done = exists("done"); /* look at this before the picture, so a last-moment one is not missed */
        if (have[kind] < MAXPIC && loadOne(kind, have[kind])) { have[kind]++; continue; }
        if (done || have[kind] >= MAXPIC) { complete[kind] = 1; break; }
        if (waited >= 4000) break;
        Sleep(20); waited += 20;
    }
    return have[kind] ? next[kind]++ % have[kind] : -1; /* -1: nothing to show, so keep Maze's own picture */
}

static int choose(int kind, const void *key)
{
    int i;
    for (i = 0; i < nSlots; i++) if (slot[i].key == key && slot[i].kind == kind) return slot[i].pic;
    if (nSlots >= SLOTS) return -1;
    slot[nSlots].kind = kind; slot[nSlots].key = key; slot[nSlots].pic = nextPicture(kind);
    note("assign", kind, key, slot[nSlots].pic, have[kind], waited);
    return slot[nSlots++].pic;
}

/* At the end of a maze its walls sink into the floor, a new maze is built, and the walls rise again. */
static void watchForNewMaze(void)
{
    static float last = 0; static int sinking = 0;
    float height = *(const float *)0x1022b80; /* Maze's own wall height, 0 to 1 */
    if (height < last) sinking = 1;
    else if (height > last && sinking) { sinking = 0; nSlots = 0; note("newmaze", 0, 0, 0, 0, 0); }
    last = height;
}

/* ---- recognising Maze's own pictures ---- */
static struct { const void *p; int kind; } known[64];
static int nKnown, current = NONE;

static u checksum(const unsigned char *p, int n)
{
    u h = 2166136261u;
    while (n-- > 0) h = (h ^ *p++) * 16777619u;
    return h;
}
static int recognise(const void *p, int w, int h, u fmt)
{
    int i, kind = NONE;
    if (!p) return NONE;
    for (i = 0; i < nKnown; i++) if (known[i].p == p) return known[i].kind;
    if (fmt == 0x1900 && w == 256 && h == 128) {
        u c = checksum(p, w * h);
        if (c == SUM_RAT) kind = RAT; else if (c == SUM_TEXT) kind = TEXT;
    } else if (fmt == 0x1907 && w == 256 && h == 256 && checksum(p, w * h * 3) == SUM_PIC) kind = PIC;
    if (nKnown < 64) { known[nKnown].p = p; known[nKnown++].kind = kind; }
    return kind;
}

/* ---- the calls we step into ---- */
static int holding, count;
static u mode;
static struct { float x, y, z, s, t; } v[8];
static float curS, curT;

void S my_glTexImage2D(u target, int level, int internal, int w, int h, int border, u fmt, u type, const void *p)
{
    init();
    if (level == 0) current = recognise(p, w, h, fmt);
    rTexImage(target, level, internal, w, h, border, fmt, type, p);
}
void S my_glBindTexture(u target, u id) { init(); current = NONE; rBind(target, id); }
void S my_glTexCoord2f(float s, float t) { init(); if (holding) { curS = s; curT = t; } else rT2(s, t); }
void S my_glTexCoord2d(double s, double t) { init(); if (holding) { curS = (float)s; curT = (float)t; } else rT2d(s, t); }
/* Remember who called and what was in the two registers that point at the object being drawn. */
u callRet, callEsi, callEdi;
void S begin2(u m) __attribute__((used));
__asm__(".text\n.globl _my_glBegin@4\n_my_glBegin@4:\n"
        " movl (%esp), %eax\n movl %eax, _callRet\n movl %esi, _callEsi\n movl %edi, _callEdi\n jmp _begin2@4\n");
#define FROM_WALL 0x1002877u   /* esi = the wall's record */
#define FROM_OBJECT 0x1002caeu /* edi = its place in the maze, which points to the object's record */
static const void *key;

void S begin2(u m)
{
    init();
    key = 0;
    if (callRet == FROM_WALL) key = (const void *)callEsi;
    else if (callRet == FROM_OBJECT) key = ((const void *const *)callEdi)[1];
    if (key) watchForNewMaze();
    if (key && current != NONE && dir[0] && (m == 9 || m == 7 || m == 6)) { holding = 1; count = 0; mode = m; return; }
    rBegin(m);
}
void S my_glVertex3f(float x, float y, float z)
{
    if (!holding) { rV3(x, y, z); return; }
    if (count < 8) { v[count].x = x; v[count].y = y; v[count].z = z; v[count].s = curS; v[count].t = curT; count++; }
}

/* Would this card look mirrored from where we stand? */
static int mirrored(void)
{
    float p[16], m[16], c[16], q[3][3], det;
    int i, j, k, a = 0, b = -1, d = -1;
    rGetF(0x0BA7, p); rGetF(0x0BA6, m);
    for (i = 0; i < 4; i++) for (j = 0; j < 4; j++) {
        c[j * 4 + i] = 0;
        for (k = 0; k < 4; k++) c[j * 4 + i] += p[k * 4 + i] * m[j * 4 + k];
    }
    for (i = 1; i < count; i++) {
        if (v[i].t == v[a].t && v[i].s != v[a].s) b = i; /* along the picture's width */
        if (v[i].s == v[a].s && v[i].t != v[a].t) d = i; /* along its height */
    }
    if (b < 0 || d < 0) return 0;
    for (i = 0; i < 3; i++) {
        int n = i == 0 ? a : i == 1 ? b : d;
        q[i][0] = c[0] * v[n].x + c[4] * v[n].y + c[8] * v[n].z + c[12];
        q[i][1] = c[1] * v[n].x + c[5] * v[n].y + c[9] * v[n].z + c[13];
        q[i][2] = c[3] * v[n].x + c[7] * v[n].y + c[11] * v[n].z + c[15];
    }
    det = q[0][0] * (q[1][1] * q[2][2] - q[1][2] * q[2][1]) - q[0][1] * (q[1][0] * q[2][2] - q[1][2] * q[2][0]) + q[0][2] * (q[1][0] * q[2][1] - q[1][1] * q[2][0]);
    if (v[b].s < v[a].s) det = -det;
    if (v[d].t < v[a].t) det = -det;
    return det < 0;
}

void S my_glEnd(void)
{
    int i, pic = -1, kind = current, flip = 0;
    float cx = 0, cy = 0, z0 = 1e9f, z1 = -1e9f;
    if (!holding) { rEnd(); return; }
    holding = 0;
    if (kind == TEXT && hideText) return;
    if (count == 4) {
        for (i = 0; i < 4; i++) { cx += v[i].x / 4; cy += v[i].y / 4; if (v[i].z < z0) z0 = v[i].z; if (v[i].z > z1) z1 = v[i].z; }
        pic = choose(kind, key);
        note("draw", kind, key, pic, (int)(cx * 1000), (int)(cy * 1000));
    }
    if (pic >= 0) {
        if (kind != RAT) flip = mirrored();
        if (kind != PIC && z1 > z0) {
            /* Resize the card to suit the picture. "rise" keeps the pop-up effect when a maze starts. */
            float w = kind == RAT ? 0.62f : 0.92f, maxH = kind == RAT ? 0.58f : 0.60f;
            float oldH = kind == RAT ? 0.256f : 0.676f, oldW = kind == RAT ? 0.5f : 0.6667f;
            float h = w / aspect[kind][pic], rise = (z1 - z0) / oldH, mid = (z0 + z1) / 2, k;
            if (h > maxH) { w *= maxH / h; h = maxH; }
            if (rise > 1) rise = 1;
            h *= rise; k = w / oldW;
            for (i = 0; i < 4; i++) {
                int top = v[i].z > mid;
                v[i].x = cx + (v[i].x - cx) * k; v[i].y = cy + (v[i].y - cy) * k;
                if (kind == RAT) v[i].z = z0 + (top ? h : 0); else v[i].z = mid + (top ? h / 2 : -h / 2);
            }
        }
        rBind(TEX2D, texId[kind][pic]);
    }
    rBegin(mode);
    for (i = 0; i < count; i++) {
        float s = flip ? 1 - v[i].s : v[i].s, t = v[i].t;
        if (pic >= 0) { s *= usedS[kind][pic]; t *= usedT[kind][pic]; }
        rT2(s, t); rV3(v[i].x, v[i].y, v[i].z);
    }
    rEnd();
    if (pic >= 0) rBind(TEX2D, 0);
}

/* ---- speed ----
 * Maze moves everything one fixed step per frame, so the time between frames sets its speed. Left alone a
 * frame takes about NATURAL_MS, unevenly. Here each one is held until its turn, evenly, at speedPercent. */
#define FROM_FRAME_END 0x10045ebu

/* ---- one maze, then the next ----
 * Left alone, Maze builds a new maze with the same pictures when one is solved. Here each copy of Maze does one maze,
 * and the next copy, with other pictures, is already waiting behind it. MAZE_TURN is the start of the names of three events:
 *     _go     set for us: our walls may rise
 *     _shown  set by us: we have started, so the copy in front of us can be closed
 *     _down   set by us: our maze is solved and its walls have sunk into the floor
 * Waiting is done by giving Maze a stage it does not know: it then keeps drawing the same thing. */
#define STAGE (*(int *)0x101c13c) /* 0 build a maze, 1 walls rise, 2 walk, 3 walls sink, 4 turned upside down */
#define WAITING 5
static void takeTurns(void)
{
    static P go, shown, down; static int begun = -1, held; static u since;
    if (begun < 0) {
        char name[120], full[140]; u n = GetEnvironmentVariableA("MAZE_TURN", name, 120);
        begun = 3; /* without it, Maze goes on by itself as it always did */
        if (n == 0 || n >= 120) return;
        wsprintfA(full, "%s_go", name); go = OpenEventA(0x100002, 0, full);
        wsprintfA(full, "%s_shown", name); shown = OpenEventA(0x100002, 0, full);
        wsprintfA(full, "%s_down", name); down = OpenEventA(0x100002, 0, full);
        if (!go || !shown || !down) return;
        begun = 0;
    }
#ifdef SOLVE_AFTER
    { static int steps; if (begun == 2 && STAGE == 2 && ++steps == SOLVE_AFTER) STAGE = 3; } /* for testing */
#endif
    if (begun == 0) {
        if (WaitForSingleObject(go, 0) == 0) { begun = 1; if (held) STAGE = held; }
        else { if (!held) held = STAGE; STAGE = WAITING; Sleep(60); }
    } else if (begun == 1) { begun = 2; SetEvent(shown); } /* the frame before this one is on the screen by now */
    else if (begun == 2) {
        if (STAGE == 0) { STAGE = WAITING; since = GetTickCount(); SetEvent(down); }
        else if (STAGE == WAITING && GetTickCount() - since > 20000) STAGE = 0; /* nobody took over: go on alone */
    }
}

void S begin2(u m);
void S my_glFlush(void)
{
    static void (S *rFlush)(void); static P (S *currentDC)(void), (S *windowOf)(P); static int (S *post)(P, u, u, u); static u (S *waiting)(u);
    init();
    if (!rFlush) {
        P user = LoadLibraryA("user32.dll"), (S *more)(const char *) = 0; int (S *interval)(int) = 0;
        *(P *)&rFlush = GetProcAddress(gl, "glFlush"); *(P *)&currentDC = GetProcAddress(gl, "wglGetCurrentDC"); *(P *)&more = GetProcAddress(gl, "wglGetProcAddress");
        if (user) { *(P *)&windowOf = GetProcAddress(user, "WindowFromDC"); *(P *)&post = GetProcAddress(user, "PostMessageA"); *(P *)&waiting = GetProcAddress(user, "GetQueueStatus"); }
        if (more) *(P *)&interval = more("wglSwapIntervalEXT");
        if (interval) interval(0); /* we do the waiting */
    }
    rFlush();
    if ((u)__builtin_return_address(0) == FROM_FRAME_END) {
        P w = windowOf && post ? windowOf(currentDC()) : 0;
        takeTurns();
        nextFrame();
        /* Maze draws when its timer rings, at most 64 times a second. Ring it now, unless the mouse, the keyboard or a
         * repaint is waiting: those only get their turn when nothing else is. */
        if (w && waiting && !(waiting(0x27) >> 16 & 0x27)) post(w, 0x113, 1, 0);
    }
    note("frame", (int)(*(float *)0x1022fe8 * 10000), 0, (int)GetTickCount(), (int)(*(float *)0x1022fe0 * 10000), (int)(*(float *)0x1022fe4 * 10000)); /* where we stand */
}

int S DllMain(P h, u reason, P x) { if (reason == 1) useOwnSettings(); return 1; }
