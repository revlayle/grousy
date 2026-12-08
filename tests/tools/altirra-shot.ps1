# Runs a program in Altirra (portable mode: C:\Altirra\Altirra.ini), saves a screenshot of its window
# after a few seconds, then closes it. Altirra needs a window: its debugger has no screenshot or quit. The window's
# client area (the emulated screen, without the title bar, whose colour changes with focus, or the menu) is captured
# with PrintWindow, so it need not be in front (other windows over it are not in the picture).
#   pwsh tests/tools/altirra-shot.ps1 <file.xex> <shot.png> <seconds> <altirra switches...>
# e.g. ... examples\atari\dli.xex shot.png 8 /skipsetup /hardware:800xl /kernel:default /memsize:64K /nobasic
# <seconds> may be a list, such as 22,26,30: one run, a shot at each time (counted from Altirra's start), named
# shot-<seconds>.png.
param([string]$Xex, [string]$Shot, [string]$Seconds, [Parameter(ValueFromRemainingArguments)][string[]]$Switches)

# From Git Bash, a switch with no ':' (/skipsetup, /nobasic, /pal) arrives as a path under Git's root
# (C:/Program Files/Git/skipsetup), and Altirra says "Cannot open C:\Program": such an argument is turned back into
# the switch, so the script works from PowerShell and Git Bash alike.
$Switches = @($Switches | ForEach-Object { if ($_ -match '^[A-Za-z]:[\\/]Program Files[\\/]Git[\\/]([^\\/]+)$') { '/' + $Matches[1] } else { $_ } })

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

# Altirra runs on a copy of its settings (/portablealt) with "Pause when inactive" off: with it on, Altirra stops
# whenever another window takes the focus, and every shot shows the same frame. The copy also keeps runs from sharing
# the .ini file, and C:\Altirra\Altirra.ini is left as it is. The copy also places the main window at a fixed size,
# not maximized (left, top, right, bottom, maximized, dpi), so the shots are 1424 x 694 as the expected ones are,
# however the window was left in Altirra itself.
$ini = Join-Path ([IO.Path]::GetTempPath()) "altirra-shot-$PID.ini"
$placement = '"Main window" = [BA 00 00 00 F9 00 00 00 5A 06 00 00 EA 03 00 00 00 00 00 00 60 00 00 00]'
(Get-Content 'C:\Altirra\Altirra.ini') -replace '^"Pause when inactive" = 1$', '"Pause when inactive" = 0' `
    -replace '^"Main window" = \[.*\]$', $placement | Set-Content $ini

$times = @($Seconds -split ',' | ForEach-Object { [double]$_ })
$base = [IO.Path]::ChangeExtension([IO.Path]::GetFullPath($Shot), $null).TrimEnd('.')
$clock = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath 'C:\Altirra\Altirra64.exe' -ArgumentList (@("/portablealt:`"$ini`"") + $Switches + @('/run', "`"$Xex`"")) -PassThru
foreach ($t in $times) {
    $wait = $t * 1000 - $clock.ElapsedMilliseconds
    if ($wait -gt 0) { Start-Sleep -Milliseconds $wait }
    $p.Refresh()
    $h = $p.MainWindowHandle
    $r = New-Object Win+RECT
    [void][Win]::GetClientRect($h, [ref]$r)
    $bmp = New-Object System.Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $dc = $g.GetHdc()
    [void][Win]::PrintWindow($h, $dc, 3)        # PW_CLIENTONLY (1) | PW_RENDERFULLCONTENT (2): as drawn
    $g.ReleaseHdc($dc)
    $name = if ($times.Count -eq 1) { $Shot } else { "$base-$t.png" }
    $bmp.Save($name, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    "saved $name"
}
"title: " + $p.MainWindowTitle
if (-not $p.CloseMainWindow()) { $p | Stop-Process -Force }
if (-not $p.WaitForExit(5000)) { $p | Stop-Process -Force; $p.WaitForExit(5000) | Out-Null }
Remove-Item $ini -ErrorAction SilentlyContinue
