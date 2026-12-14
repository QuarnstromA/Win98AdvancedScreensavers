# Windows 98 Advanced Screensavers

The classic 3D Pipes, 3D Maze and FlowerBox on every monitor at once, plus "Windows 98 Advanced", which picks one per monitor.

**To install:** run `installer\Windows 98 Advanced Screensavers Setup.exe` (64-bit Windows). Then pick
"Windows 98 Advanced" or one of the "... on every screen" entries in Windows' Screen Saver Settings. Its **Settings** button opens all the options.

## Folders

| Folder | What's in it |
| --- | --- |
| `Walls`, `Floors`, `Cielings` | Maze textures |
| `Creatures` | What walks around in the maze (pictures with a see-through background) |
| `Pipes` | Pipe textures. While it's empty, pipes use the maze textures |
| `floating_text.txt` | Maze's floating text, one line each |
| `src` | The program. `src\tools` made some of the pictures |
| `originals` | Microsoft's own screensavers, which do the drawing |
| `installer` | The setup program |
| `build` | Made by `build.ps1`; not kept in git |

Moving GIFs play on pipes, and 256-color .bmp files whose names start with "Psychedelic" shift their colors there.
In the maze, GIFs stay still.

These pictures go into the installer. An installed copy uses the ones in
`C:\Program Files\windows98AdvancedScreensavers`, unless the Folders tab in Settings says otherwise.

## Building

```powershell
.\build.ps1
```

Needs Git for Windows and Cygwin with 32-bit gcc in `C:\cygwin64`. `.\build.ps1 -Quick` rebuilds only the four screensavers.

## Before sharing

`originals` and the installer contain Microsoft's programs, which aren't ours to hand out. Keep this repository private.
