# Builds everything. Run from any folder; nothing is installed. "Build installer.cmd" runs this with a double-click.
#   .\build.ps1            the programs, into build\, and the setup program, into installer\
#   .\build.ps1 -Quick     only the screensaver, into build\
# Needs: .NET Framework 4 (part of Windows), and for the two small C helpers Git for Windows and 32-bit capable Cygwin gcc in C:\cygwin64.
param([switch]$Quick)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $src = "$root\src"; $out = "$root\build"
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bash = "$env:ProgramFiles\Git\bin\bash.exe"

# Say what's missing before starting
$needs = @{ $csc = '.NET Framework 4 (part of Windows)' }
if (!$Quick) { $needs[$bash] = 'Git for Windows, https://git-scm.com'; foreach ($f in 'gcc','ld','dlltool','nm') { $needs["C:\cygwin64\bin\$f.exe"] = 'Cygwin with the gcc-core and binutils packages, https://cygwin.com' } }
$missing = @($needs.Keys | Where-Object { !(Test-Path $_) } | Sort-Object)
if ($missing) { $missing | ForEach-Object { "missing: $_  (from $($needs[$_]))" }; exit 1 }

$null = New-Item -ItemType Directory -Force $out, "$root\installer"
$forms = '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll'

& $csc /nologo /target:winexe /platform:x64 /optimize "/out:$out\Windows 98 Advanced.scr" $forms "$src\EveryScreen.cs" "$src\MazeArt.cs" "$src\Settings.cs" "$src\PipeMotion.cs"
if ($LASTEXITCODE) { throw 'compile failed' }
if ($Quick) { return }

# The helpers, and the copies of the old programs that load them
foreach ($s in 'mazepics','pipepics') {
    & $bash ("$src/build-$s.sh" -replace '\\','/') ($out -replace '\\','/'); if ($LASTEXITCODE) { throw "build-$s.sh failed" }
}

# The setup program, with everything packed inside
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$work = "$out\setup.tmp"; if (Test-Path $work) { Remove-Item $work -Recurse -Force }; $null = New-Item -ItemType Directory $work
$common = @('/nologo','/nowarn:0429','/target:winexe','/platform:x64','/optimize',"/win32icon:$src\setup.ico","/win32manifest:$src\setup.manifest","/res:$src\setup-side.png,side.png",'/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll') + $forms
& $csc $common /define:UNINSTALL "/out:$work\Uninstall.exe" "$src\Setup.cs"; if ($LASTEXITCODE) { throw 'uninstaller failed to compile' }
$zip = [IO.Compression.ZipFile]::Open("$work\payload.zip", 'Create')
function Add-File($from, $as) { $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $from, $as, 'Optimal') }
Add-File "$out\Windows 98 Advanced.scr" "System32/Windows 98 Advanced.scr"
foreach ($n in 'EveryScreenMaze.exe','MAZEPICS.dll','EveryScreenPipes.exe','PIPX.dll','EveryScreenFlowerBox.exe') { Add-File "$out\$n" "Program/$n" }
Add-File "$work\Uninstall.exe" 'Program/Uninstall.exe'
$count = 0
foreach ($n in 'Walls','Floors','Cielings','Creatures','Pipes') {
    foreach ($f in Get-ChildItem "$root\$n" -Recurse -File -Exclude .gitkeep) { Add-File $f.FullName ('Pictures/' + $f.FullName.Substring($root.Length + 1).Replace('\','/')); $count++ }
}
Add-File "$root\floating_text.txt" 'Pictures/floating_text.txt'
$zip.Dispose()
$setup = "$root\installer\Windows 98 Advanced Screensavers Setup.exe"
& $csc $common "/res:$work\payload.zip,payload.zip" "/out:$setup" "$src\Setup.cs"; if ($LASTEXITCODE) { throw 'setup failed to compile' }
Remove-Item $work -Recurse -Force
"built: $count picture files, " + [math]::Round((Get-Item $setup).Length / 1MB, 1) + ' MB'
