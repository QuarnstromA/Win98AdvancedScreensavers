/* PIPX.dll - gives every pipe in the old 3D Pipes program its own texture, lets more pipes grow at once, lets
 * FlowerBox show several shapes at once, and gives both their own settings (see OwnSettings.h).
 * Pipes normally loads one picture and puts it on every pipe. EveryScreenPipes.exe (sspipes.scr with
 * its d3d8.dll import renamed; FlowerBox the same way) loads this instead; it passes the one d3d8 call straight on, and steps in
 * at the two places where a pipe sets its texture: when it starts and each time it grows.
 * The pictures are listed in the PIPES_TEXTURES environment variable, separated by "|", already shuffled
 * by "Windows 98 Advanced.scr". New pipes take them in order, and each is loaded when first needed.
 * A moving picture is listed as "still picture*moving file" (made by PipeMotion.cs). Pipes paints every piece
 * of pipe once and leaves it on the screen, so the pieces with a moving picture are remembered here and painted
 * over themselves whenever that picture changes.
 * Without that list, or with solid pipes, Pipes keeps its own colors and picture.
 * Pipes also grows smoothly: see "growing" below.
 * Built by build-pipepics.sh.
 */
#define S __attribute__((stdcall))
typedef unsigned int u;
typedef unsigned short W;
typedef void *P;

u S GetEnvironmentVariableW(const W *, W *, u);
int S VirtualProtect(P, u, u, u *);
P S CreateFileW(const W *, u, u, P, u, u, P);
int S ReadFile(P, void *, u, u *, P);
int S CloseHandle(P);
u S GetFileSize(P, u *);
P S VirtualAlloc(P, u, u, u);
int S VirtualFree(P, u, u);
int S QueryPerformanceCounter(long long *);
int S QueryPerformanceFrequency(long long *);
P S GetProcAddress(P, const char *);
#include "OwnSettings.h"
#include "Smooth.h"

/* The loader already inside Pipes, called the way Pipes itself calls it */
typedef int (S *Loader)(P dev, const W *file, u w, u h, u levels, u usage, u format, u pool, u filter, u mipFilter, u key, P info, P palette, P *out);
#define LOAD ((Loader)0x10482bf)
typedef int (S *SetTexture)(P dev, u stage, P tex);
#define CALL_START ((unsigned char *)0x100bb6d)
#define CALL_GROW ((unsigned char *)0x100be0c)

#define MAXPIC 64
#define MAXPIPE 64
static W list[16384];
static const W *file[MAXPIC], *moving[MAXPIC];
static P tex[MAXPIC], device, painted; /* painted: the picture on the pipe being drawn */
static int nFiles = -1, turn;
static struct { P pipe; int pic, moves; } owner[MAXPIPE];
static int nextOwner;

static void readList(void)
{
    static const W name[] = { 'P','I','P','E','S','_','T','E','X','T','U','R','E','S',0 };
    u n = GetEnvironmentVariableW(name, list, 16384), i, start = 0;
    nFiles = 0;
    if (n == 0 || n >= 16384) return;
    for (i = 0; i <= n; i++) if (i == n || list[i] == '|') {
        list[i] = 0;
        if (i > start && nFiles < MAXPIC) file[nFiles++] = list + start;
        start = i + 1;
    } else if (list[i] == '*' && nFiles < MAXPIC) { list[i] = 0; moving[nFiles] = list + i + 1; }
}

/* All pictures are brought to the size of the one Pipes loaded, because its pipe shapes are made for that size. */
static P picture(int i, const u *state)
{
    if (!tex[i] && file[i] && LOAD(device, file[i], state[3], state[4], ~0u, 0, 0x15, 1, 0x70004, 0x70004, 0, 0, 0, &tex[i]) < 0) { tex[i] = 0; file[i] = 0; }
    return tex[i];
}

/* ---- moving pictures ----
 * The file: kind (1 = shifting colors, 2 = frames), width, height, frames; then for kind 1 a list of 256 colors
 * and one byte per dot, for kind 2 the time in ms at which each frame ends and the frames, four bytes per dot. */
typedef struct { const int *data; P tex; int shown; } Motion;
static Motion motion[MAXPIC];
#define COLOR_MS 33 /* time between color steps; 256 steps go round once */
#define REPAINT_MS 30

typedef struct { float world[16]; u material[17]; P vertices; u stride, type, start, count; Motion *m; } Piece;
#define MAXPIECE 16000
static Piece piece[MAXPIECE];
static int nPieces;
static Motion *now; /* of the pipe being painted, or 0 */
static float world[16];
static u material[17], stride;
static P vertices;

typedef int (S *F1)(P); typedef int (S *F2)(P, u); typedef int (S *F3)(P, u, const void *); typedef int (S *F4)(P, u, u, u);
typedef int (S *FClear)(P, u, P, u, u, float, u); typedef int (S *FPresent)(P, P, P, P, P); typedef int (S *FStream)(P, u, P, u);
static FClear realClear; static FPresent realPresent; static F3 realTransform; static F2 realMaterial; static FStream realStream; static F4 realDraw;

static void copy(void *to, const void *from, int words) { u *a = to; const u *b = from; while (words--) *a++ = *b++; }

/* Puts the frame that belongs to this moment into the texture. Returns whether anything changed. */
static int advance(Motion *m, u time)
{
    const int *d = m->data; int n = d[3], w = d[1], h = d[2], f = 0, x, y;
    struct { int pitch; unsigned char *bits; } r;
    if (d[0] == 1) f = time / COLOR_MS % n;
    else { time %= d[4 + n - 1]; while (f < n - 1 && (int)time >= d[4 + f]) f++; }
    if (f == m->shown) return 0;
    if ((*(int (S ***)(P, u, void *, P, u))m->tex)[16](m->tex, 0, &r, 0, 0) < 0) return 0;
    for (y = 0; y < h; y++) {
        u *to = (u *)(r.bits + y * r.pitch);
        if (d[0] == 1) { const unsigned char *from = (const unsigned char *)(d + 4 + 256) + y * w; for (x = 0; x < w; x++) to[x] = d[4 + ((from[x] + f) & 255)]; }
        else copy(to, d + 4 + n + (f * h + y) * w, w);
    }
    (*(F2 **)m->tex)[17](m->tex, 0);
    m->shown = f;
    return 1;
}

/* The moving version of a picture, or 0. GIFs are still being prepared the first time they are used; then the
 * pipe keeps the still picture, and later pipes move. */
static Motion *movingPicture(int i)
{
    Motion *m = &motion[i]; P f, mem; u size, got = 0, need; int *d, ok = 0;
    if (m->data) return m->tex ? m : 0;
    if (!moving[i]) return 0;
    f = CreateFileW(moving[i], 0x80000000u, 1, 0, 3, 0x80, 0);
    if (f == (P)-1) return 0;
    size = GetFileSize(f, 0);
    if (size > 16 && size < 0x2000000u && (mem = VirtualAlloc(0, size, 0x3000, 4)) != 0) {
        d = mem;
        if (ReadFile(f, mem, size, &got, 0) && got == size && d[1] > 0 && d[1] <= 1024 && d[2] > 0 && d[2] <= 1024 && d[3] > 0 && d[3] <= 256) {
            need = d[0] == 1 ? 16 + 1024 + d[1] * d[2] : d[0] == 2 ? 16 + d[3] * 4 + (u)d[3] * d[1] * d[2] * 4 : 0;
            ok = need == size && (d[0] == 1 || d[4 + d[3] - 1] > 0)
                && (*(int (S ***)(P, u, u, u, u, u, u, P *))device)[20](device, d[1], d[2], 1, 0, 0x15, 1, &m->tex) >= 0;
        }
        if (ok) { m->data = d; m->shown = -1; advance(m, GetTickCount()); } else { VirtualFree(mem, 0, 0x8000); m->tex = 0; }
    }
    CloseHandle(f);
    if (!ok) moving[i] = 0; /* not usable: do not try again */
    return ok ? m : 0;
}

static void remember(const float *at, const u *looks, P v, u size, u type, u start, u count, Motion *m)
{
    Piece *p;
    if (!m || !v || nPieces >= MAXPIECE) return;
    p = &piece[nPieces++];
    copy(p->world, at, 16); copy(p->material, looks, 17);
    p->vertices = v; p->stride = size; p->type = type; p->start = start; p->count = count; p->m = m;
}

/* ---- growing ----
 * Pipes adds a whole section to every pipe at once and then waits, 5 to 95 ms depending on the speed. Here the
 * sections of one such step are kept back, and painted a bit further at every frame until the next step. Nothing
 * on the screen is ever wiped, so painting a longer bit over a shorter one is enough.
 * Everything Pipes draws is one of three shapes, recognized by its points:
 *   tube   starts at 0 and runs along z. Cut off by a plane that moves along with the end.
 *   elbow  ends at 0, heading along z. Cut off by a plane that turns around the inside of the bend.
 *   ball   around its middle. Swells up. */
enum { TUBE, ELBOW, BALL };
typedef struct { P vertices; int kind; float from, length, middle[3], in[3]; } Shape;
typedef struct { float world[16]; u material[17]; P vertices, tex; u stride, type, start, count; Motion *m; Shape shape; float begin; int done; } Part;
#define MAXPART 64
#define MAXSHAPE 32
static Part part[MAXPART]; static int nParts;
static Shape shapes[MAXSHAPE]; static int nShapes;
static int stepping;           /* Pipes is adding sections right now */
static float run;              /* length so far of the pipe being added to */
static double stepAt, pace;    /* when the last step was, and the usual time between steps, in ms */
static int canCut = -1;

static double msNow(void)
{
    static long long perSecond; long long t;
    if (!perSecond) QueryPerformanceFrequency(&perSecond);
    QueryPerformanceCounter(&t);
    return (double)t * 1000.0 / (double)perSecond;
}

static int shapeOf(P d, P v, u size, u start, u count, Shape *out)
{
    const unsigned char *p; float lo[3], hi[3], r, eps; int i, k, n = count * 3, side[4] = { 0, 0, 0, 0 }, best = 0; Shape *s;
    for (i = 0; i < nShapes; i++) if (shapes[i].vertices == v) { *out = shapes[i]; return 1; }
    if (start || size < 12 || n < 3) return 0;
    if ((*(int (S ***)(P, u, u, const unsigned char **, u))v)[11](v, 0, 0, &p, 0x10) < 0) return 0; /* to read */
    for (k = 0; k < 3; k++) lo[k] = hi[k] = ((const float *)p)[k];
    for (i = 1; i < n; i++) for (k = 0; k < 3; k++) { float x = ((const float *)(p + i * size))[k]; if (x < lo[k]) lo[k] = x; if (x > hi[k]) hi[k] = x; }
    r = (hi[0] - lo[0]) / 2; eps = r * 0.02f; s = out;
    s->vertices = v; s->from = lo[2]; s->length = hi[2] - lo[2];
    for (k = 0; k < 3; k++) { s->middle[k] = (lo[k] + hi[k]) / 2; s->in[k] = 0; }
    if (lo[2] > -eps && hi[2] > eps) s->kind = TUBE;
    else if (hi[2] < eps && lo[2] < -eps) {
        /* the side with the most points on it is the open end where the pipe comes in */
        for (i = 0; i < n; i++) for (k = 0; k < 2; k++) {
            float x = ((const float *)(p + i * size))[k];
            if (x < lo[k] + eps) side[k * 2]++;
            if (x > hi[k] - eps) side[k * 2 + 1]++;
        }
        for (k = 1; k < 4; k++) if (side[k] > side[best]) best = k;
        s->kind = ELBOW; s->in[best / 2] = best & 1 ? -1 : 1; /* the way it is heading there: away from that side */
        s->from = r; s->length = 1.5708f * r;
    } else s->kind = BALL;
    (*(F1 **)v)[12](v);
    if (nShapes < MAXSHAPE) shapes[nShapes++] = *s;
    return 1;
}

static void sinCos(float a, float *s, float *c) { __asm__("fsincos" : "=t"(*c), "=u"(*s) : "0"(a)); }

/* A direction (w = 0) or a point (w = 1) of a shape, in the scene */
static void toScene(const float *m, const float *v, float w, float *out)
{
    int k; for (k = 0; k < 3; k++) out[k] = v[0] * m[k] + v[1] * m[4 + k] + v[2] * m[8 + k] + w * m[12 + k];
}

/* Paints the first bit of a part: much = 0 to 1 of it. The caller puts the states back. */
typedef int (S *F3u)(P, u, u);
static void paint(P d, Part *p, float much)
{
    P *t = *(P **)d; F3u state = t[50]; F3 cut = t[48]; const Shape *s = &p->shape; float m[16]; int k;
    ((SetTexture)t[61])(d, 0, p->tex);
    realMaterial(d, (u)p->material); realStream(d, 0, p->vertices, p->stride);
    copy(m, p->world, 16);
    if (much >= 1) ; /* as it is */
    else if (s->kind == BALL) {
        float size = 0.3f + 0.7f * much, at[3]; toScene(m, s->middle, 1, at);
        for (k = 0; k < 12; k++) m[k] *= size;
        for (k = 0; k < 3; k++) m[12 + k] = at[k] - (s->middle[0] * m[k] + s->middle[1] * m[4 + k] + s->middle[2] * m[8 + k]);
        state(d, 143, 1); /* the light goes by the length of these */
    } else {
        float way[3] = { 0, 0, 1 }, at[3] = { 0, 0, 0 }, w[3], q[3], plane[4];
        if (s->kind == TUBE) at[2] = s->from + s->length * much;
        else {
            float sine, cosine; sinCos(1.5708f * much, &sine, &cosine);
            for (k = 0; k < 3; k++) { way[k] = s->in[k] * cosine; at[k] = -s->in[k] * s->from; } /* the middle of the bend */
            way[2] = sine;
        }
        toScene(m, way, 0, w); toScene(m, at, 1, q);
        for (k = 0; k < 3; k++) plane[k] = -w[k];
        plane[3] = w[0] * q[0] + w[1] * q[1] + w[2] * q[2];
        cut(d, 0, plane); state(d, 152, 1);
        state(d, 22, 1); /* also paint the inside, or the open end would be see-through */
    }
    realTransform(d, 0x100, m);
    realDraw(d, p->type, p->start, p->count);
}

/* Paints everything up to where it should be by now. Needs to be between BeginScene and EndScene. */
static void grow(P d, float much)
{
    P *t = *(P **)d; F3u state = t[50]; F3u ask = t[51]; u cull = 3, normal = 0; int i, j, left = 0;
    if (!nParts) return;
    ask(d, 22, (u)&cull); ask(d, 143, (u)&normal);
    for (i = 0; i < nParts; i = j) {
        float all = 0, at;
        for (j = i; j < nParts && (j == i || part[j].begin > 0); j++) all = part[j].begin + part[j].shape.length; /* the parts of one pipe */
        at = all * much;
        for (; i < j; i++) {
            Part *p = &part[i]; float f = much >= 1 ? 1 : (at - p->begin) / p->shape.length;
            if (p->done) continue;
            if (f < 1) left = 1;
            if (f <= 0.01f) continue;
            if (f >= 1) { f = 1; p->done = 1; }
            state(d, 152, 0); state(d, 22, cull); state(d, 143, normal);
            paint(d, p, f);
            if (p->done) remember(p->world, p->material, p->vertices, p->stride, p->type, p->start, p->count, p->m);
        }
    }
    state(d, 152, 0); state(d, 22, cull); state(d, 143, normal);
    if (!left) nParts = 0;
}

/* A pipe is about to get a section */
static void nextPipe(P d)
{
    if (!stepping) {
        double t = msNow(), since = t - stepAt;
        if (canCut < 0) { u caps[53]; canCut = (*(F2 **)d)[7](d, (u)caps) >= 0 && caps[41] > 0; } /* MaxUserClipPlanes */
        grow(d, 1); nParts = 0;
        if (since < 200) pace = pace > 0 ? pace * 0.8 + since * 0.2 : since; /* else it was busy with something else */
        stepAt = t; stepping = 1;
    }
    run = 0;
}

static int S myClear(P d, u n, P rects, u flags, u color, float z, u stencil) { nPieces = nParts = nShapes = 0; return realClear(d, n, rects, flags, color, z, stencil); }
static int S myTransform(P d, u which, const void *m) { if (which == 0x100) copy(world, m, 16); return realTransform(d, which, m); }
static int S myMaterial(P d, const void *m) { copy(material, m, 17); return realMaterial(d, (u)m); }
static int S myStream(P d, u n, P v, u size) { if (n == 0) { vertices = v; stride = size; } return realStream(d, n, v, size); }

static int fading; /* at the end of a scene Pipes paints dark dots over everything: leave it alone then */
static int S myDraw(P d, u type, u start, u count)
{
    if (type != 4) { fading = 1; nParts = 0; }
    else {
        if (fading) { fading = 0; nPieces = 0; }
        if (stepping && vertices && canCut > 0 && pace > 20 && nParts < MAXPART && shapeOf(d, vertices, stride, start, count, &part[nParts].shape)) {
            Part *p = &part[nParts++];
            copy(p->world, world, 16); copy(p->material, material, 17);
            p->vertices = vertices; p->stride = stride; p->type = type; p->start = start; p->count = count; p->m = now; p->tex = painted;
            p->begin = run; p->done = 0; run += p->shape.length;
            return 0;
        }
        remember(world, material, vertices, stride, type, start, count, now);
    }
    return realDraw(d, type, start, count);
}
static int S myPresent(P d, P a, P b, P c, P e)
{
    static u last; u time = GetTickCount(); int i, changed[MAXPIC], any = 0;
    stepping = 0;
    if (nParts && (*(F1 **)d)[34](d) >= 0) { double f = (msNow() - stepAt) / pace; grow(d, f < 1 ? (float)f : 1); (*(F1 **)d)[35](d); }
    if (nPieces && !fading && time - last >= REPAINT_MS) {
        last = time;
        for (i = 0; i < MAXPIC; i++) any |= changed[i] = motion[i].tex && advance(&motion[i], time);
        if (any && (*(F1 **)d)[34](d) >= 0) {
            SetTexture set = (*(SetTexture **)d)[61]; const u *had = 0; Motion *m = 0; P v = 0; int k;
            for (i = 0; i < nPieces; i++) {
                Piece *p = &piece[i];
                if (!changed[p->m - motion]) continue;
                if (p->m != m) { m = p->m; set(d, 0, m->tex); }
                for (k = 0; had && k < 17 && had[k] == p->material[k]; k++) ;
                if (!had || k < 17) { realMaterial(d, (u)p->material); had = p->material; }
                if (p->vertices != v) { v = p->vertices; realStream(d, 0, v, p->stride); }
                realTransform(d, 0x100, p->world);
                realDraw(d, p->type, p->start, p->count);
            }
            (*(F1 **)d)[35](d);
        }
    }
    return realPresent(d, a, b, c, e);
}
/* Before this (after a display change, or the computer waking up) Pipes throws its shapes away and makes new ones */
static F2 realReset;
static void forget(void) { nPieces = nParts = nShapes = 0; vertices = 0; }
static int S myReset(P d, u how) { forget(); return realReset(d, how); }

/* Pipes has one device, so its table of functions can be changed in place. Windows can put its own functions back,
 * so this looks every time. */
static void stepIn(P dev)
{
    P *t = *(P **)dev; u old;
    if (t[14] == myReset && t[15] == myPresent && t[36] == myClear && t[37] == myTransform && t[42] == myMaterial && t[70] == myDraw && t[83] == myStream) return;
    forget();
    if (!VirtualProtect(t, 97 * 4, 0x40, &old)) return;
#define STEP(n, real, mine) if (t[n] != (P)mine) { *(P *)&real = t[n]; t[n] = mine; }
    STEP(14, realReset, myReset); STEP(15, realPresent, myPresent); STEP(36, realClear, myClear); STEP(37, realTransform, myTransform);
    STEP(42, realMaterial, myMaterial); STEP(70, realDraw, myDraw); STEP(83, realStream, myStream);
    VirtualProtect(t, 97 * 4, old, &old);
}

int S choose(P pipe, int isNew, P dev, u stage, P original) __attribute__((used));
int S choose(P pipe, int isNew, P dev, u stage, P original)
{
    SetTexture set = (*(SetTexture **)dev)[61];
    const u *state = ((const u **)pipe)[6]; /* [2] = its picture, [3] and [4] = width and height */
    P use = original;
    int i, k;
    if (nFiles < 0) readList();
    if (dev != device) { for (i = 0; i < MAXPIC; i++) { tex[i] = 0; motion[i].tex = 0; } forget(); device = dev; }
    stepIn(dev); vertices = 0; /* until this pipe sets its own */
    if (realDraw) nextPipe(dev);
    now = 0; painted = original;
    if (!original || nFiles == 0) return set(dev, stage, original); /* solid pipes */
    for (k = 0; k < MAXPIPE; k++) if (owner[k].pipe == pipe) break;
    if (k == MAXPIPE) { k = nextOwner++ % MAXPIPE; owner[k].pipe = pipe; isNew = 1; }
    if (isNew) {
        owner[k].moves = 0;
        owner[k].pic = -1; /* stays so if no picture can be read: keep Pipes' own */
        for (i = 0; i < nFiles; i++) {
            int pic = turn++ % nFiles;
            if (picture(pic, state)) { owner[k].pic = pic; owner[k].moves = movingPicture(pic) != 0; break; }
        }
    }
    if (owner[k].pic >= 0 && owner[k].moves && motion[owner[k].pic].tex) { now = &motion[owner[k].pic]; use = now->tex; }
    else if (owner[k].pic >= 0 && picture(owner[k].pic, state)) use = tex[owner[k].pic];
    painted = use;
    return set(dev, stage, use);
}
/* Both places have the pipe in esi. Slip it and "is it new" in front of the three values already there. */
void fromStart(void); void fromGrow(void);
__asm__(".text\n"
        "_fromStart:\n popl %eax\n pushl $1\n pushl %esi\n pushl %eax\n jmp _choose@20\n"
        "_fromGrow:\n popl %eax\n pushl $0\n pushl %esi\n pushl %eax\n jmp _choose@20\n");

/* ---- how many pipes grow at once ----
 * Pipes draws 2 to 4 at once, or always 1, and has a list with room for 4 near the end of its scene record. With
 * the settings PipesMin and PipesMax, the record gets a bigger list behind it, and the code below picks the number
 * for every new scene. */
#define ROOM 10
static int pipesMin, pipesMax;
int S howMany(unsigned char *scene, int total) __attribute__((used));
int S howMany(unsigned char *scene, int total)
{
    int n = ((int (__attribute__((cdecl)) *)(int, int))0x100e1b4)(pipesMin, pipesMax); /* Pipes' own random number, both ends included */
    int all = total * 3 / 2; /* pipes in the whole scene before it starts over */
    if (n > 1) { if (all < n * 3 / 2) all = n * 3 / 2; *(int *)(scene + 0x1a0) = all; }
    *(int *)(scene + 0x19c) = 0; /* Pipes decides afterwards whether the others chase the first one */
    return n;
}
void pickPipes(void);
__asm__(".text\n_pickPipes:\n pushl -4(%ebp)\n pushl %esi\n call _howMany@8\n ret\n");

static void moreRoom(void)
{
    static u *const listAt[9] = { (u *)0x100eec8, (u *)0x100f593, (u *)0x100f5e5, (u *)0x100f730, (u *)0x100f888, (u *)0x100f905, (u *)0x100efac, (u *)0x100ee31, (u *)0x100f9b6 };
    static const u was[9] = { 0x1b0, 0x1b0, 0x1b0, 0x1b0, 0x1b0, 0x1b0, 0x1b4, 0x1b8, 0x1b8 };
    u *size = (u *)0x100dd8b, *maker = (u *)0x100eec2, *remover = (u *)0x100f5ba; unsigned char *pick = (unsigned char *)0x100f6a1;
    const W *t; u len, old; int i;
    static const W lowName[] = { 'P','i','p','e','s','M','i','n',0 }, highName[] = { 'P','i','p','e','s','M','a','x',0 };
    if (lookUp(lowName, &pipesMin, &t, &len) != 1 || lookUp(highName, &pipesMax, &t, &len) != 1) return;
    if (pipesMin < 1 || pipesMax < pipesMin || pipesMax > ROOM) return;
    for (i = 0; i < 9; i++) if (*listAt[i] != was[i]) return; /* not the program we know: leave it alone */
    if (*size != 0x1f4 || (*maker & 0xffff) != 0x046a || (*remover & 0xffff) != 0x046a || *(u *)pick != 0x717ef83b) return;
    if (!VirtualProtect((P)0x100d000, 0x3000, 0x40, &old)) return;
    *size = 0x1f4 + ROOM * 16;
    ((unsigned char *)maker)[1] = ((unsigned char *)remover)[1] = ROOM;
    for (i = 0; i < 9; i++) *listAt[i] = was[i] - 0x1b0 + 0x1f4;
    /* call pickPipes; cmp eax,1; jle 0x100f716 (just one); jmp 0x100f6dc (several) */
    pick[0] = 0xe8; *(u *)(pick + 1) = (u)pickPipes - (u)(pick + 5);
    pick[5] = 0x83; pick[6] = 0xf8; pick[7] = 1;
    pick[8] = 0x7e; pick[9] = 0x100f716 - 0x100f6ab;
    pick[10] = 0xeb; pick[11] = 0x100f6dc - 0x100f6ad;
    VirtualProtect((P)0x100d000, 0x3000, old, &old);
}

/* ---- several FlowerBox shapes at once ----
 * FlowerBox knows one shape. Everything about it is in three places: the settings and shape descriptions, the
 * points and colors, and a few values in the program object (where it is, how far it has turned). So each shape
 * gets its own copy of those, which is put in place before FlowerBox's own "move" and "draw" are run for it.
 * The settings of the first shape have the usual names, the others are Geom1, Geom2 ... up to Boxes - 1. */
#define MAXBOX 10
typedef int (__attribute__((fastcall)) *Step)(unsigned char *app);
#define STEPS ((Step *)0x10012f4) /* make ready, move, draw */
#define CONFIG 0x1054190 /* ten settings, then the descriptions of the five shapes */
#define CONFIG_WORDS 197
#define POINTS 0x105a788 /* sizes, colors and the order of the points */
#define POINTS_WORDS 0x8c4
#define APP_WORDS 13 /* from app + 0x27ec */
#define MAXPOINT 968
static const u perPoint[3] = { 0x105cca0, 0x10654c0, 0x1068220 }; /* three numbers for each point: now, facing, original */
static struct { int config[CONFIG_WORDS]; u points[POINTS_WORDS], at[3][MAXPOINT * 3]; float app[APP_WORDS]; int placed; float from[2], to[2]; } box[MAXBOX];
static int nBoxes, config0[CONFIG_WORDS]; static Step realReady, realMove, realDrawBox;
static u dice;
static float chance(void) { dice = dice * 1664525 + 1013904223; return (float)(dice >> 8) / 16777216.0f; } /* 0 to 1 */

/* FlowerBox moves a square around that has room for the shape at its biggest, and turns back when that square
 * touches the edge of the screen. Most of the time the shape is far smaller, so it seemed to bounce off nothing.
 * Here the part of the square that the shape really fills is worked out from what is drawn: from and to, 0 to 1,
 * across and down. That part is what bounces. */
static float eye[16];
static int S boxTransform(P d, u which, const void *m)
{
    if (which == 2) copy(eye, m, 16);
    if (which == 0x100) copy(world, m, 16);
    return realTransform(d, which, m);
}
static void outline(int i, int n)
{
    const float *p = (const float *)perPoint[0]; float m[16]; int r, c, k;
    for (r = 0; r < 4; r++) for (c = 0; c < 4; c++) { m[r * 4 + c] = 0; for (k = 0; k < 4; k++) m[r * 4 + c] += world[r * 4 + k] * eye[k * 4 + c]; }
    for (k = 0; k < 2; k++) { box[i].from[k] = 1; box[i].to[k] = 0; }
    for (; n-- > 0; p += 3) {
        float away = p[0] * m[2] + p[1] * m[6] + p[2] * m[10] + m[14]; if (away < 0) away = -away; /* it is always in front */
        if (away < 2) away = 2; /* closer is cut off */
        for (k = 0; k < 2; k++) {
            float at = 0.5f + (p[0] * m[k] + p[1] * m[4 + k] + p[2] * m[8 + k] + m[12 + k]) / (0.8f * away); /* as FlowerBox's projection does */
            if (at < 0) at = 0;
            if (at > 1) at = 1;
            if (at < box[i].from[k]) box[i].from[k] = at;
            if (at > box[i].to[k]) box[i].to[k] = at;
        }
    }
    for (k = 0; k < 2; k++) if (box[i].from[k] >= box[i].to[k]) { box[i].from[k] = 0; box[i].to[k] = 1; }
}

static int __attribute__((fastcall)) boxReady(unsigned char *app)
{
    static const char name[10][10] = { "Smooth", "Slanted", "Cycle", "Spin", "Bloom", "Subdiv", "ColorPick", "ImageSize", "Geom", "TwoSided" };
    float *state = (float *)(app + 0x27ec); int i, k, j, n; const W *t; u len; W w[12];
    static int known;
    if (!*(P *)(app + 0x2358)) return 0; /* no device yet */
    { /* listen in on where FlowerBox puts things */
        P *d = *(P **)*(P *)(app + 0x2358); u old;
        if (d[37] != (P)boxTransform && VirtualProtect(d + 37, 4, 0x40, &old)) { *(P *)&realTransform = d[37]; d[37] = boxTransform; VirtualProtect(d + 37, 4, old, &old); }
    }
    if (!known) { known = 1; dice = GetTickCount() * 2654435761u; copy(config0, (P)CONFIG, CONFIG_WORDS); }
    for (i = 0; i < nBoxes; i++) {
        copy((P)CONFIG, config0, CONFIG_WORDS);
        for (k = 0; i && k < 10; k++) {
            for (j = 0; name[k][j]; j++) w[j] = name[k][j];
            w[j] = '0' + i; w[j + 1] = 0;
            if (lookUp(w, &n, &t, &len) == 1) ((int *)CONFIG)[k] = n;
        }
        if (((int *)CONFIG)[5] < 3) ((int *)CONFIG)[5] = 3; /* the same limits as for the first one */
        if (((int *)CONFIG)[5] > 10) ((int *)CONFIG)[5] = 10;
        if ((u)((int *)CONFIG)[8] > 4) ((int *)CONFIG)[8] = 0;
        realReady(app);
        copy(box[i].config, (P)CONFIG, CONFIG_WORDS); copy(box[i].points, (P)POINTS, POINTS_WORDS);
        for (k = 0; k < 3; k++) copy(box[i].at[k], (P)perPoint[k], MAXPOINT * 3);
        if (!box[i].placed) copy(box[i].app, state, APP_WORDS);
        else for (k = 9; k < APP_WORDS; k++) if (k != 11) ((u *)box[i].app)[k] = ((u *)state)[k]; /* keep the place and the turn */
    }
    return 0;
}
static int __attribute__((fastcall)) boxMove(unsigned char *app) { return 0; } /* done while drawing, for each one */
static int __attribute__((fastcall)) boxDraw(unsigned char *app)
{
    /* the more there are, the smaller */
    static const float scale[MAXBOX] = { 1, 0.95f, 0.90f, 0.86f, 0.82f, 0.79f, 0.76f, 0.73f, 0.71f, 0.69f };
    float *state = (float *)(app + 0x27ec); const int *screen = (const int *)(app + 0x235c);
    P dev = *(P *)(app + 0x2358); int i, k, n;
    if (!dev) return 0;
    if (framesPerSecond) { /* the frames are even, so make the steps exactly even too */
        float *passed = (float *)(app + 0x26e0), frames = *passed * framesPerSecond; int whole = (int)(frames + 0.5f);
        if (whole > 0 && whole < 5 && frames - whole < 0.35f && whole - frames < 0.35f) *passed = (float)whole / framesPerSecond;
    }
    for (i = 0; i < nBoxes; i++) {
        const unsigned char *shape;
        copy((P)CONFIG, box[i].config, CONFIG_WORDS); copy((P)POINTS, box[i].points, POINTS_WORDS);
        copy(state, box[i].app, APP_WORDS);
        shape = *(const unsigned char **)(state + 12);
        n = *(const int *)(shape + 0x78); if (n < 0 || n > MAXPOINT) continue;
        for (k = 0; k < 3; k++) copy((P)perPoint[k], box[i].at[k], n * 3);
        if (box[i].placed) {
            float speed[2], passed = *(const float *)(app + 0x26e0); /* seconds */
            for (k = 0; k < 2; k++) {
                float first = screen[k] - box[i].from[k] * state[2 + k], last = screen[2 + k] - box[i].to[k] * state[2 + k];
                float v = state[4 + k];
                state[k] += v * passed * 20;
                if (state[k] < first) { state[k] = first; if (v < 0) v = -v; }
                else if (state[k] > last) { state[k] = last; if (v > 0) v = -v; }
                speed[k] = v; state[4 + k] = 0; /* so FlowerBox itself leaves the place alone */
            }
            realMove(app); state[4] = speed[0]; state[5] = speed[1];
        } else realMove(app);
        if (!box[i].placed) { /* it starts in the middle: give each its own place, direction, turn and color */
            box[i].placed = 1;
            for (k = 0; k < 2; k++) {
                float size = state[2 + k] * scale[nBoxes - 1], room = (float)(screen[2 + k] - screen[k]) - size;
                state[2 + k] = size; state[k] = screen[k] + room * chance();
                state[4 + k] *= (0.6f + 0.8f * chance()) * (chance() < 0.5f ? -1 : 1);
                if (((int *)CONFIG)[3]) state[6 + k] = 360 * chance();
            }
            state[11] = 360 * chance();
            if (((int *)CONFIG)[4]) state[9] = *(const float *)(shape + 0x7c) + (*(const float *)(shape + 0x80) - *(const float *)(shape + 0x7c)) * chance();
        }
        (*(int (S ***)(P, u, u))dev)[50](dev, 22, ((int *)CONFIG)[9] == 0x408 ? 1 : 2); /* show the insides or not */
        *(unsigned char *)0x1005542 = i ? 2 : 3; /* only the first one clears the picture; the others just go in front */
        realDrawBox(app); outline(i, n);
        copy(box[i].app, state, APP_WORDS);
    }
    return 0;
}
static void moreBoxes(void)
{
    static const W name[] = { 'B','o','x','e','s',0 }; unsigned char *save = (unsigned char *)0x100449e; u old; const W *t; u len;
    if (STEPS[0] != (Step)0x1004e91 || STEPS[1] != (Step)0x1004b88 || STEPS[2] != (Step)0x10054d8) return; /* not FlowerBox */
    { /* Work in real pixels. Otherwise, on a monitor with display scaling, Windows gives FlowerBox a smaller size and
       * its window covers only part of the screen: shapes turned back well before the right and bottom edges. */
        P user = GetModuleHandleA("user32.dll");
        int (S *real)(P) = user ? GetProcAddress(user, "SetProcessDpiAwarenessContext") : 0;
        if (real) real((P)-4);
    }
    if (*(u *)save != 0x100415ff || *(unsigned short *)0x1005541 != 0x036a || !own[0]) return;
    if (!VirtualProtect((P)0x1004000, 0x2000, 0x40, &old)) return; /* stays so: boxDraw changes one number in there */
    /* FlowerBox saves its settings every time it starts. These are not the user's: skip that.
     * (Instead of opening the registry key, take away the nine values and go on as if that failed.) */
    save[0] = 0x83; save[1] = 0xc4; save[2] = 0x24; save[3] = save[4] = save[5] = 0x90;
    if (lookUp(name, &nBoxes, &t, &len) != 1 || nBoxes < 1 || nBoxes > MAXBOX) return;
    if (!VirtualProtect((P)STEPS, 12, 0x40, &old)) return;
    realReady = STEPS[0]; realMove = STEPS[1]; realDrawBox = STEPS[2];
    STEPS[0] = boxReady; STEPS[1] = boxMove; STEPS[2] = boxDraw;
    VirtualProtect((P)STEPS, 12, old, &old);
}

/* Both programs sleep 10 ms between frames */
static void S betweenFrames(u ms) { if (ms == 10) nextFrame(); else Sleep(ms); }
static void evenFrames(void)
{
    static const struct { unsigned char *call; P *function; } at[2] = { { (unsigned char *)0x104ad5c, (P *)0x1001140 }, { (unsigned char *)0x100dd67, (P *)0x100113c } }; /* FlowerBox, Pipes */
    int i = STEPS[0] == (Step)0x1004e91 || STEPS[0] == boxReady ? 0 : 1; u old; const unsigned char *c = at[i].call;
    if (c[0] != 0x6a || c[1] != 10 || c[2] != 0xff || c[3] != 0x15 || *(P *)(c + 4) != (P)at[i].function) return; /* not the program we know */
    if (!VirtualProtect(at[i].function, 4, 0x40, &old)) return;
    *at[i].function = betweenFrames;
    VirtualProtect(at[i].function, 4, old, &old);
}

static int expected(const unsigned char *p) { return p[0] == 0xff && p[1] == 0x92 && *(const u *)(p + 2) == 0xf4; }
static void redirect(unsigned char *p, void (*to)(void))
{
    p[0] = 0xe8; *(u *)(p + 1) = (u)to - (u)(p + 5); p[5] = 0x90;
}
int S DllMain(P h, u reason, P x)
{
    u old;
    if (reason != 1) return 1;
    useOwnSettings();
    moreBoxes();
    moreRoom();
    evenFrames();
    if (!VirtualProtect((P)0x100b000, 0x1000, 0x40, &old)) return 1;
    if (expected(CALL_START) && expected(CALL_GROW)) { /* else not the program we know: leave it alone */
        redirect(CALL_START, fromStart); redirect(CALL_GROW, fromGrow);
    }
    VirtualProtect((P)0x100b000, 0x1000, old, &old);
    return 1;
}
