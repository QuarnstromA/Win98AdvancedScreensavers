/* PIPX.dll - gives every pipe in the old 3D Pipes program its own texture, and gives Pipes and FlowerBox
 * their own settings (see OwnSettings.h).
 * Pipes normally loads one picture and puts it on every pipe. EveryScreenPipes.exe (sspipes.scr with
 * its d3d8.dll import renamed; FlowerBox the same way) loads this instead; it passes the one d3d8 call straight on, and steps in
 * at the two places where a pipe sets its texture: when it starts and each time it grows.
 * The pictures are listed in the PIPES_TEXTURES environment variable, separated by "|", already shuffled
 * by "Pipes on every screen.scr". New pipes take them in order, and each is loaded when first needed.
 * Without that list, or with solid pipes, Pipes looks the way it always did.
 * Built by build-pipepics.sh.
 */
#define S __attribute__((stdcall))
typedef unsigned int u;
typedef unsigned short W;
typedef void *P;

u S GetEnvironmentVariableW(const W *, W *, u);
int S VirtualProtect(P, u, u, u *);
#include "OwnSettings.h"

/* The loader already inside Pipes, called the way Pipes itself calls it */
typedef int (S *Loader)(P dev, const W *file, u w, u h, u levels, u usage, u format, u pool, u filter, u mipFilter, u key, P info, P palette, P *out);
#define LOAD ((Loader)0x10482bf)
typedef int (S *SetTexture)(P dev, u stage, P tex);
#define CALL_START ((unsigned char *)0x100bb6d)
#define CALL_GROW ((unsigned char *)0x100be0c)

#define MAXPIC 64
#define MAXPIPE 16
static W list[16384];
static const W *file[MAXPIC];
static P tex[MAXPIC], device;
static int nFiles = -1, turn;
static struct { P pipe; int pic; } owner[MAXPIPE];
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
    }
}

/* All pictures are brought to the size of the one Pipes loaded, because its pipe shapes are made for that size. */
static P picture(int i, const u *state)
{
    if (!tex[i] && file[i] && LOAD(device, file[i], state[3], state[4], ~0u, 0, 0x15, 1, 0x70004, 0x70004, 0, 0, 0, &tex[i]) < 0) { tex[i] = 0; file[i] = 0; }
    return tex[i];
}

int S choose(P pipe, int isNew, P dev, u stage, P original) __attribute__((used));
int S choose(P pipe, int isNew, P dev, u stage, P original)
{
    SetTexture set = (*(SetTexture **)dev)[61];
    const u *state = ((const u **)pipe)[6]; /* [2] = its picture, [3] and [4] = width and height */
    P use = original;
    int i, k;
    if (nFiles < 0) readList();
    if (!original || nFiles == 0) return set(dev, stage, original); /* solid pipes */
    if (dev != device) { for (i = 0; i < MAXPIC; i++) tex[i] = 0; device = dev; }
    for (k = 0; k < MAXPIPE; k++) if (owner[k].pipe == pipe) break;
    if (k == MAXPIPE) { k = nextOwner++ % MAXPIPE; owner[k].pipe = pipe; isNew = 1; }
    if (isNew) {
        owner[k].pic = -1; /* stays so if no picture can be read: keep Pipes' own */
        for (i = 0; i < nFiles; i++) {
            int pic = turn++ % nFiles;
            if (picture(pic, state)) { owner[k].pic = pic; break; }
        }
    }
    if (owner[k].pic >= 0 && picture(owner[k].pic, state)) use = tex[owner[k].pic];
    return set(dev, stage, use);
}
/* Both places have the pipe in esi. Slip it and "is it new" in front of the three values already there. */
void fromStart(void); void fromGrow(void);
__asm__(".text\n"
        "_fromStart:\n popl %eax\n pushl $1\n pushl %esi\n pushl %eax\n jmp _choose@20\n"
        "_fromGrow:\n popl %eax\n pushl $0\n pushl %esi\n pushl %eax\n jmp _choose@20\n");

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
    if (!VirtualProtect((P)0x100b000, 0x1000, 0x40, &old)) return 1;
    if (expected(CALL_START) && expected(CALL_GROW)) { /* else not the program we know: leave it alone */
        redirect(CALL_START, fromStart); redirect(CALL_GROW, fromGrow);
    }
    VirtualProtect((P)0x100b000, 0x1000, old, &old);
    return 1;
}
