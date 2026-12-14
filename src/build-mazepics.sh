#!/bin/bash
# Builds MAZEPICS.dll (32-bit) with Cygwin's gcc, and EveryScreenMaze.exe, a copy of originals/ssmaze.scr that loads it.
# Usage: build-mazepics.sh [output folder]
set -e
export PATH=/c/cygwin64/bin:/usr/bin:$PATH
src="$(cd "$(dirname "$0")" && pwd)"
out="${1:-$src}"
work="$out/build.tmp2"; rm -rf "$work"; mkdir "$work"
trap 'rm -rf "$work"' EXIT
cp "$src/MazePics.c" "$work/m.c"; cp "$src/OwnSettings.h" "$src/Smooth.h" "$work/"
cd "$work"
# Checksums of Maze's own rat, OpenGL sign and special wall pictures
sums="-DSUM_RAT=0xC35CFE8Cu -DSUM_TEXT=0x419FAE9Eu -DSUM_PIC=0x6766A70Bu"
hook="glRotated glFlush glTexImage2D glBindTexture glBegin glEnd glVertex3f glTexCoord2f glTexCoord2d"
all="glVertex3f glTexEnvi glTexCoord2f glEnd glTexCoord2d glBegin glEnable glRotatef glTranslatef glHint glColor3fv glColor3f glVertex2f glMatrixMode glLoadIdentity glPushMatrix glTranslated glScaled glRotated glPopMatrix glNormal3f glCallList glGetTexEnviv glFinish glScissor glViewport glLightModelfv glLightModeli glCullFace glFrontFace glGetString wglGetProcAddress glDeleteTextures glGetIntegerv glGenTextures glBindTexture glTexImage2D glShadeModel glPolygonMode glClearDepth glPixelStorei glTexParameteri glLightfv glBlendFunc glClear glFlush wglDeleteContext wglCreateContext wglMakeCurrent glGenLists glNormal3dv glVertex3dv glNewList glEndList glDisable glColor4fv"
gcc -m32 -O2 -Wall -Wno-unused -ffreestanding -fno-builtin -fno-asynchronous-unwind-tables -fno-ident $sums $EXTRA -c m.c -o m.o
lib() { # make a small import library for the functions we use from one Windows DLL
    { echo "LIBRARY $1"; echo EXPORTS; l=$1; shift; for s in "$@"; do nm m.o | awk '$1=="U"{print $2}' | sed 's/^_//' | grep -E "^$s(@|\$)" || true; done; } > i.def
    dlltool -m i386 --as-flags=--32 -k -d i.def -l "lib$l.a"
}
lib kernel32.dll CreateFileA DeleteFileA ReadFile CloseHandle GetFileSize GetEnvironmentVariableA GetEnvironmentVariableW MultiByteToWideChar WideCharToMultiByte GetModuleHandleA LoadLibraryA GetProcAddress GetTickCount GetCommandLineA Sleep OpenEventA SetEvent WaitForSingleObject WriteFile VirtualAlloc VirtualFree VirtualProtect
lib user32.dll wsprintfA
{ echo "LIBRARY MAZEPICS.dll"; echo EXPORTS
  for f in $all; do
    if [[ " $hook " == *" $f "* ]]; then echo "$f=$(nm m.o | awk '$2=="T"{print $3}' | sed 's/^_//' | grep "^my_$f@")"; else echo "$f=opengl32.$f"; fi
  done; } > e.def
ld -m i386pe --shared --enable-stdcall-fixup -s -e _DllMain@12 -o MAZEPICS.dll m.o e.def libkernel32.dll.a libuser32.dll.a
cp MAZEPICS.dll "$out/MAZEPICS.dll"
cp "$src/../originals/ssmaze.scr" m.exe; chmod u+w m.exe
# The addresses in MazePics.c are only right for this exact ssmaze.scr
echo "7668fa314b15bec2771ce48aa558b54d23800dc70795b011a30caf82fd6e9929 *m.exe" | sha256sum -c --quiet
put() { printf "$2" | dd of=m.exe bs=1 seek=$(($1)) conv=notrunc status=none; }
put 0x6504 '\xeb'         # send each picture again when switching (see EveryScreen.cs)
put 0x153AC MAZEPICS      # OPENGL32.dll -> MAZEPICS.dll
cp m.exe "$out/EveryScreenMaze.exe"
echo "built $out/MAZEPICS.dll"
