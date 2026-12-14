#!/bin/bash
# Builds PIPX.dll (32-bit) with Cygwin's gcc, and EveryScreenPipes.exe and EveryScreenFlowerBox.exe,
# copies of originals/sspipes.scr and ssflwbox.scr that load it.
# Usage: build-pipepics.sh [output folder]
set -e
export PATH=/c/cygwin64/bin:/usr/bin:$PATH
src="$(cd "$(dirname "$0")" && pwd)"
out="${1:-$src}"
work="$out/build.tmp"; rm -rf "$work"; mkdir "$work"
trap 'rm -rf "$work"' EXIT
cp "$src/PipePics.c" "$work/m.c"; cp "$src/OwnSettings.h" "$src/Smooth.h" "$work/"
cp "$src/../originals/sspipes.scr" "$work/p.exe"; chmod u+w "$work/p.exe"
cd "$work"
# The addresses in PipePics.c are only right for this exact sspipes.scr
echo "664b4b1da036eb36b13a3bce2fd572e37127223cbf6796adde12cbfb3af0d893 *p.exe" | sha256sum -c --quiet
gcc -m32 -O2 -Wall -Wno-unused -ffreestanding -fno-builtin -fno-asynchronous-unwind-tables -fno-ident $EXTRA -c m.c -o m.o
printf 'LIBRARY kernel32.dll\nEXPORTS\nGetEnvironmentVariableW@12\nVirtualProtect@16\nMultiByteToWideChar@24\nWideCharToMultiByte@32\nGetModuleHandleA@4\nCreateFileW@28\nReadFile@20\nCloseHandle@4\nGetFileSize@8\nVirtualAlloc@16\nVirtualFree@12\nGetTickCount@0\nSleep@4\nLoadLibraryA@4\nGetCommandLineA@0\nQueryPerformanceCounter@4\nQueryPerformanceFrequency@4\nGetProcAddress@8\n' > i.def
dlltool -m i386 --as-flags=--32 -k -d i.def -l libk.a
printf 'LIBRARY PIPX.dll\nEXPORTS\nDirect3DCreate8=d3d8.Direct3DCreate8\n' > e.def
ld -m i386pe --shared --enable-stdcall-fixup -s -e _DllMain@12 -o PIPX.dll m.o e.def libk.a
put() { printf "$3" | dd of=$1 bs=1 seek=$(($2)) conv=notrunc status=none; }
rename() { # file, offset of d3d8.dll in its import names
    put $1 $2 PIPX                                        # d3d8.dll -> PIPX.dll
    pe=$(od -An -tu4 -j60 -N4 $1); put $1 $((pe + 24 + 96 + 11*8)) '\0\0\0\0\0\0\0\0'   # drop old address shortcuts for the old name
}
rename p.exe 0x81cee
cp "$src/../originals/ssflwbox.scr" f.exe; chmod u+w f.exe
echo "32d8b929fe3cf0c55e602e8ba72022545ffc183bb871c9d1475fde73ae982136 *f.exe" | sha256sum -c --quiet
rename f.exe 337726
cp PIPX.dll "$out/PIPX.dll"; cp p.exe "$out/EveryScreenPipes.exe"; cp f.exe "$out/EveryScreenFlowerBox.exe"
echo "built $out/PIPX.dll, EveryScreenPipes.exe and EveryScreenFlowerBox.exe"
