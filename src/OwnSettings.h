/* Gives one running copy of an old screensaver its own settings, so several can start at the same moment with
 * different looks and nobody's saved settings are touched.
 * "Pipes on every screen.scr" and the others pass them in the SAVER_SETTINGS environment variable, one per line:
 *     name=number   or   name="text"
 * The program's calls that read settings (registry or .ini) are answered from that list. Names that are not in it,
 * and everything else, go to Windows as usual. The including file declares u, W, P and S. */
int S MultiByteToWideChar(u, u, const char *, int, W *, int);
int S WideCharToMultiByte(u, u, const W *, int, char *, int, const char *, int *);
P S GetModuleHandleA(const char *);

static W own[8192];
static int (S *realQuery)(P, const W *, u *, u *, unsigned char *, u *);
static u (S *realInt)(const char *, const char *, int, const char *);
static u (S *realText)(const char *, const char *, const char *, char *, u, const char *);

/* Finds a setting. 0 = not listed, 1 = number, 2 = text (from/length point into the list) */
static int lookUp(const W *name, int *number, const W **from, u *length)
{
    const W *p = own; u i;
    if (!name) return 0;
    while (*p) {
        for (i = 0; name[i] && p[i] == name[i]; i++) ;
        if (!name[i] && p[i] == '=') {
            p += i + 1;
            if (*p == '"') { *from = ++p; while (*p && *p != '"') p++; *length = (u)(p - *from); return 2; }
            *number = 0; while (*p >= '0' && *p <= '9') *number = *number * 10 + *p++ - '0';
            return 1;
        }
        while (*p && *p != '\n') p++;
        if (*p) p++;
    }
    return 0;
}
static int S myQuery(P key, const W *name, u *reserved, u *type, unsigned char *data, u *size)
{
    int n = 0; const W *t = 0; u len = 0, need, i, kind = lookUp(name, &n, &t, &len);
    if (!kind) return realQuery(key, name, reserved, type, data, size);
    need = kind == 1 ? 4 : (len + 1) * 2;
    if (type) *type = kind == 1 ? 4 : 1; /* REG_DWORD or REG_SZ */
    if (data && size) {
        if (*size < need) { *size = need; return 234; } /* ERROR_MORE_DATA */
        if (kind == 1) *(int *)data = n; else { for (i = 0; i < len; i++) ((W *)data)[i] = t[i]; ((W *)data)[len] = 0; }
    }
    if (size) *size = need;
    return 0;
}
static u S myInt(const char *section, const char *name, int def, const char *ini)
{
    W w[64]; int n = 0; const W *t; u len;
    if (name && MultiByteToWideChar(0, 0, name, -1, w, 64) && lookUp(w, &n, &t, &len) == 1) return (u)n;
    return realInt(section, name, def, ini);
}
static u S myText(const char *section, const char *name, const char *def, char *out, u size, const char *ini)
{
    W w[64]; int n, done; const W *t; u len;
    if (name && size && MultiByteToWideChar(0, 0, name, -1, w, 64) && lookUp(w, &n, &t, &len) == 2) {
        done = len ? WideCharToMultiByte(0, 0, t, (int)len, out, (int)size - 1, 0, 0) : 0;
        out[done] = 0; return (u)done;
    }
    return realText(section, name, def, out, size, ini);
}

static int same(const char *a, const char *b) { while (*a && *a == *b) a++, b++; return *a == *b; }
/* Replaces one function in the program's table of imported Windows functions. */
static void replaceImport(const char *name, P with, P *real)
{
    unsigned char *base = GetModuleHandleA(0);
    u *dir = (u *)(base + *(u *)(base + 0x3c) + 0x80), *d, old; /* import directory of a 32-bit program */
    for (d = (u *)(base + *dir); d[3]; d += 5) {
        u *names = (u *)(base + (d[0] ? d[0] : d[4])); P *slot = (P *)(base + d[4]);
        for (; *names; names++, slot++)
            if (!(*names & 0x80000000u) && same((char *)base + *names + 2, name) && VirtualProtect(slot, 4, 0x40, &old)) {
                *real = *slot; *slot = with; VirtualProtect(slot, 4, old, &old);
            }
    }
}
static void useOwnSettings(void)
{
    static const W var[] = { 'S','A','V','E','R','_','S','E','T','T','I','N','G','S',0 };
    u n = GetEnvironmentVariableW(var, own, 8192);
    if (n == 0 || n >= 8192) { own[0] = 0; return; }
    replaceImport("RegQueryValueExW", myQuery, (P *)&realQuery);
    replaceImport("GetPrivateProfileIntA", myInt, (P *)&realInt);
    replaceImport("GetPrivateProfileStringA", myText, (P *)&realText);
}
