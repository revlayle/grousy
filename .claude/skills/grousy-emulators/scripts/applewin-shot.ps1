# Boots a disk image in AppleWin, saves a screenshot of its window's inside (no title bar) after a few seconds, then
# closes it. AppleWin needs a window, as Altirra does. The window is captured with PrintWindow, so other windows in
# front of it do not matter. Windows only, PowerShell 7.
#   pwsh applewin-shot.ps1 <disk.po> <shot.png> <seconds> <AppleWin switches...> [-AppleWin <path to AppleWin-x64.exe>]
# e.g. ... game.po shot.png 10 -model apple2ee
#      ... game.po shot.png 10 -model apple2p -s0 languagecard
# The disk goes in slot 6, drive 1 (-s7 empty -d1), sound is off (-m), and no message box asks
# where to save a screenshot (-no-printscreen-dlg). Make the disk with apple2-disk.ps1.
# <seconds> may be a list, such as 22,26: one run, a shot at each time (counted from AppleWin's start), named
# shot-<seconds>.png. The run ends early once a file shot.stop is there: whoever reads the shots makes it when one is
# what they wait for. A shot that cannot be taken (no window yet) is left out of a list.
# AppleWin is AppleWin-x64.exe or AppleWin.exe found on PATH, or the one given with -AppleWin.
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory, Position = 0)] [string] $Disk,
    [Parameter(Mandatory, Position = 1)] [string] $Shot,
    [Parameter(Mandatory, Position = 2)] [string] $Seconds,
    [string] $AppleWin,
    [Parameter(ValueFromRemainingArguments)] [string[]] $Switches = @()
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw "applewin-shot.ps1 captures a window, which works on Windows only" }
if (-not $AppleWin) {
    $AppleWin = (Get-Command AppleWin-x64, AppleWin -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if (-not $AppleWin) { throw "AppleWin not found: put its folder on PATH, or give AppleWin-x64.exe with -AppleWin <path>" }
}

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Win {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    public struct RECT { public int Left, Top, Right, Bottom; }
}
"@

# AppleWin runs on a copy of its settings (-conf): AppleWin.ini next to AppleWin-x64.exe (portable mode) if there is
# one, otherwise new settings, so the user's file does not change. AppleWin saves the last disk's path in its settings
# and opens it at the next start, with a message box when the file is gone: the copy leaves it out.
$own = Join-Path (Split-Path $AppleWin) 'AppleWin.ini'
$settings = Join-Path ([IO.Path]::GetTempPath()) "applewin-$PID.ini"
if (Test-Path $own) { Get-Content $own | Where-Object { $_ -notmatch '^(Last Disk Image|Starting Directory)' } | Set-Content $settings }
else { Set-Content $settings @() }
$arguments = @('-conf', "`"$settings`"") + $Switches + @('-s7', 'empty', '-d1', "`"$([IO.Path]::GetFullPath($Disk))`"", '-no-printscreen-dlg', '-m')
$times = @($Seconds -split ',' | ForEach-Object { [double]$_ })
$base = [IO.Path]::ChangeExtension([IO.Path]::GetFullPath($Shot), $null).TrimEnd('.')
$clock = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath $AppleWin -ArgumentList $arguments -PassThru
foreach ($t in $times) {
    $wait = $t * 1000 - $clock.ElapsedMilliseconds
    if ($wait -gt 0) { Start-Sleep -Milliseconds $wait }
    if (Test-Path "$base.stop") { break }
    if ($p.HasExited) { "AppleWin has stopped"; Remove-Item $settings; exit 1 }
    $p.Refresh()
    $h = $p.MainWindowHandle
    $r = New-Object Win+RECT
    [void][Win]::GetClientRect($h, [ref]$r)
    if ($r.Right -eq 0 -and $times.Count -gt 1) { "no window at $t s"; continue }
    $bmp = New-Object System.Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $dc = $g.GetHdc()
    [void][Win]::PrintWindow($h, $dc, 3)      # PW_CLIENTONLY and PW_RENDERFULLCONTENT
    $g.ReleaseHdc($dc)
    $name = if ($times.Count -eq 1) { $Shot } else { "$base-$t.png" }
    $bmp.Save($name, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    "saved $name"
}
"title: " + $p.MainWindowTitle
if (-not $p.CloseMainWindow()) { $p | Stop-Process -Force }
if (-not $p.WaitForExit(5000)) { $p | Stop-Process -Force }
Remove-Item $settings -ErrorAction SilentlyContinue
