# Runs an Atari program in Altirra, saves a screenshot of its window after a few seconds, then closes it. Altirra
# needs a window: its debugger has no screenshot or quit. The window's client area (the emulated screen, without the
# title bar, whose colour changes with focus, or the menu) is captured with PrintWindow, so it need not be in front
# (other windows over it are not in the picture). Windows only, PowerShell 7.
#   pwsh altirra-shot.ps1 <file.xex or .car> <shot.png> <seconds> <altirra switches...> [-Altirra <path to Altirra64.exe>]
# e.g. ... build/game/game.xex shot.png 8 /skipsetup /hardware:800xl /kernel:default /memsize:64K /nobasic
# <seconds> may be a list, such as 22,26,30: one run, a shot at each time (counted from Altirra's start), named
# shot-<seconds>.png. -Reset <seconds>, also a list, presses the Atari's RESET key (Altirra's F5, a warm reset) at each
# of those times; put a shot at another time. Altirra is Altirra64.exe or Altirra.exe found on PATH, or the one given with -Altirra.
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory, Position = 0)] [string] $Xex,
    [Parameter(Mandatory, Position = 1)] [string] $Shot,
    [Parameter(Mandatory, Position = 2)] [string] $Seconds,
    [string] $Altirra,
    [string] $Reset,
    [Parameter(ValueFromRemainingArguments)] [string[]] $Switches = @()
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw "altirra-shot.ps1 captures a window, which works on Windows only" }
if (-not $Altirra) {
    $Altirra = (Get-Command Altirra64, Altirra -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if (-not $Altirra) { throw "Altirra not found: put its folder on PATH, or give Altirra64.exe with -Altirra <path>" }
}
$Xex = [IO.Path]::GetFullPath($Xex)
# A cartridge image is put in the slot; /run does not start one.
$open = if ([IO.Path]::GetExtension($Xex) -eq '.car') { '/cart' } else { '/run' }

# From Git Bash, a switch with no ':' (/skipsetup, /nobasic, /pal) arrives as a path under Git's root
# (.../Program Files/Git/skipsetup), and Altirra says "Cannot open ...\Program": such an argument is turned back into
# the switch, so the script works from PowerShell and Git Bash alike.
$Switches = @($Switches | ForEach-Object { if ($_ -match '^[A-Za-z]:[\\/]Program Files[\\/]Git[\\/]([^\\/]+)$') { '/' + $Matches[1] } else { $_ } })

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Win {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string name, string title);
    // The pane of the emulated screen, which takes the keys: two windows down from the main one.
    public static IntPtr Screen(IntPtr main) { return FindWindowEx(FindWindowEx(main, IntPtr.Zero, "ATUINativeWindow", null), IntPtr.Zero, "ATUINativeWindow", null); }
    public struct RECT { public int Left, Top, Right, Bottom; }
}
"@

# Altirra runs on a copy of its settings (/portablealt): Altirra.ini next to Altirra64.exe (portable mode) if there
# is one, otherwise new settings. In the copy "Pause when inactive" is off: with it on, Altirra stops whenever
# another window takes the focus, and every shot shows the same frame. The copy keeps runs from sharing the .ini file,
# and the user's settings are left as they are. It also places the main window at a fixed size, not maximized (left,
# top, right, bottom, maximized, dpi), so every shot is 1424 x 694, however the window was left in Altirra itself.
function Set-IniValue([Collections.Generic.List[string]] $lines, [string] $section, [string] $key, [string] $value) {
    $header = $lines.IndexOf("[$section]")
    if ($header -lt 0) { $lines.Add(''); $lines.Add("[$section]"); $lines.Add("`"$key`" = $value"); return }
    for ($i = $header + 1; $i -lt $lines.Count -and -not $lines[$i].StartsWith('['); $i++) {
        if ($lines[$i].StartsWith("`"$key`" = ")) { $lines[$i] = "`"$key`" = $value"; return }
    }
    $lines.Insert($header + 1, "`"$key`" = $value")
}
$own = Join-Path (Split-Path $Altirra) 'Altirra.ini'
$lines = [Collections.Generic.List[string]]::new([string[]]$(if (Test-Path $own) { Get-Content $own } else { @('; Altirra settings file. EDIT AT YOUR OWN RISK.') }))
$root = 'User\Software\virtualdub.org\Altirra'
Set-IniValue $lines $root 'ShownSetupWizard' '1'
Set-IniValue $lines "$root\Profiles\00000000" 'Pause when inactive' '0'
Set-IniValue $lines "$root\Window Placement" 'Main window' '[BA 00 00 00 F9 00 00 00 5A 06 00 00 EA 03 00 00 00 00 00 00 60 00 00 00]'
$ini = Join-Path ([IO.Path]::GetTempPath()) "altirra-shot-$PID.ini"
Set-Content $ini $lines

$times = @($Seconds -split ',' | ForEach-Object { [double]$_ })
$resets = @($Reset -split ',' | Where-Object { $_ } | ForEach-Object { [double]$_ })
$base = [IO.Path]::ChangeExtension([IO.Path]::GetFullPath($Shot), $null).TrimEnd('.')
$clock = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath $Altirra -ArgumentList (@("/portablealt:`"$ini`"") + $Switches + @($open, "`"$Xex`"")) -PassThru
foreach ($t in @($times + $resets | Sort-Object)) {
    $wait = $t * 1000 - $clock.ElapsedMilliseconds
    if ($wait -gt 0) { Start-Sleep -Milliseconds $wait }
    $p.Refresh()
    $h = $p.MainWindowHandle
    if ($resets -contains $t) {
        $pane = [Win]::Screen($h)
        if ($pane -eq [IntPtr]::Zero) { throw "altirra-shot.ps1 did not find the window of Altirra that takes the RESET key" }
        [void][Win]::PostMessage($pane, 0x100, [IntPtr]0x74, [IntPtr]0x003F0001)             # WM_KEYDOWN, VK_F5
        [void][Win]::PostMessage($pane, 0x101, [IntPtr]0x74, [IntPtr]0xC03F0001L)            # WM_KEYUP
        "reset at $t"
        continue
    }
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
