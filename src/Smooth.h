/* One frame for every time the monitor refreshes: shared by MazePics.c and PipePics.c.
 * The old programs wait a rough number of milliseconds between frames, which never quite fits the monitor, so now and
 * then a frame was shown twice or not at all. Here they wait for the monitor itself. Monitors faster than 100 Hz get a
 * frame every second (or third) refresh. */
P S LoadLibraryA(const char *);
char *S GetCommandLineA(void);
void S Sleep(u);
u S GetTickCount(void);

static struct { u adapter, device, source; } blank;        /* which monitor to wait for */
static int (S *waitBlank)(const void *);
static int framesPerSecond, blanksPerFrame = 1;
static u (S *msClock)(void);

/* The monitor is the one with the window we were told to draw in: "/p <window>" */
static void findMonitor(void)
{
    P user = LoadLibraryA("user32.dll"), gdi = LoadLibraryA("gdi32.dll"), mm = LoadLibraryA("winmm.dll"), w = 0, dc; const char *c = GetCommandLineA(); u n = 0, hz = 60;
    struct { u size; int at[8]; u flags; char name[32]; } info; u mode[40]; struct { P dc; u adapter, luid[2], source; } open;
    int i; for (i = 0; i < 40; i++) mode[i] = 0;
#define FROM(dll, name, how) ((how)GetProcAddress(dll, name))
    if (mm) { *(P *)&msClock = GetProcAddress(mm, "timeGetTime"); FROM(mm, "timeBeginPeriod", u (S *)(u))(1); } /* lets Sleep wake on time; ends with the program */
    framesPerSecond = 60;
    if (!user || !gdi) return;
    for (i = 0; c[i]; i++) ;
    while (i > 0 && (c[i - 1] < '0' || c[i - 1] > '9')) i--;
    while (i > 0 && c[i - 1] >= '0' && c[i - 1] <= '9') i--;
    for (; c[i] >= '0' && c[i] <= '9'; i++) n = n * 10 + c[i] - '0';
    w = FROM(user, "MonitorFromWindow", P (S *)(P, u))((P)n, 1); /* 1 = the main one if that is no window */
    info.size = sizeof info;
    if (!w || !FROM(user, "GetMonitorInfoA", int (S *)(P, P))(w, &info)) return;
    ((unsigned short *)mode)[18] = 156;
    if (FROM(user, "EnumDisplaySettingsA", int (S *)(const char *, u, P))(info.name, ~0u, mode) && mode[30] >= 24 && mode[30] <= 1000) hz = mode[30];
    if (hz % 10 == 9 && hz != 99) hz++; /* 59.94 is reported as 59 */
    blanksPerFrame = (hz + 99) / 100; framesPerSecond = hz / blanksPerFrame;
    dc = FROM(gdi, "CreateDCA", P (S *)(const char *, const char *, P, P))(0, info.name, 0, 0);
    if (!dc) return;
    open.dc = dc; open.adapter = 0;
    { int (S *opener)(P) = GetProcAddress(gdi, "D3DKMTOpenAdapterFromHdc"); int (S *waiter)(const void *) = GetProcAddress(gdi, "D3DKMTWaitForVerticalBlankEvent");
      if (opener && waiter && opener(&open) >= 0) { blank.adapter = open.adapter; blank.device = 0; blank.source = open.source; waitBlank = waiter; } }
    FROM(gdi, "DeleteDC", int (S *)(P))(dc);
}

static void nextFrame(void)
{
    static u due, quick, last; u t; int i;
    if (!framesPerSecond) findMonitor();
    if (waitBlank) {
        t = msClock ? msClock() : GetTickCount();
        /* Putting the picture on the screen can wait for the monitor by itself. Waiting again would skip a refresh. */
        if (t - last >= 750u / framesPerSecond && t - last < 100) { last = t; return; }
        for (i = 0; i < blanksPerFrame; i++) if (waitBlank(&blank) < 0) break;
        if (i == blanksPerFrame) {
            /* a monitor that is off may not make us wait at all */
            last = msClock ? msClock() : GetTickCount();
            if (last != t) quick = 0; else if (++quick > 50) waitBlank = 0;
            return;
        }
        waitBlank = 0;
    }
    t = msClock ? msClock() : GetTickCount();
    i = (int)(due - t);
    if (i > 0 && i < 100) Sleep(i); else if (i < -20 || i >= 100) due = t;
    due += 1000 / framesPerSecond;
}
