# Rule 4 of the architecture review's brief (docs/roadmap-archive.md, "Architecture review: SOLID"): a refactoring must not
# make the compiler or the emulator more than 5% slower. This script builds the compiler (Release) and prints:
#   - the median compile time, over -Runs runs, of Galaxy Stars and smashy smashy on every target, in one process
#     (after warm-up runs, so that the figures leave out .NET's start and the JIT);
#   - the emulator's speed on a long `grousy run` (Galaxy Stars on the C64, -Cycles cycles), the median of 5 runs,
#     in million cycles per second of wall time.
#
#   pwsh tests/tools/measure-speed.ps1 [-Runs 20] [-Cycles 200000000]
param([int]$Runs = 20, [long]$Cycles = 200000000)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
$bin = Join-Path ([IO.Path]::GetTempPath()) ("grousy-speed-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
dotnet build "$repo/src/Grousy.Cli" -c Release -o $bin --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
Add-Type -Path (Join-Path $bin 'Grousy.Compiler.dll')
$lib = Join-Path $bin 'lib'

function Get-Median([double[]]$xs) { $s = $xs | Sort-Object; if ($s.Count % 2) { $s[[int][math]::Floor($s.Count / 2)] } else { ($s[$s.Count / 2 - 1] + $s[$s.Count / 2]) / 2 } }

$games = @{ 'galaxy-stars' = "$repo/validation/all/galaxy-stars"; 'smashy-smashy' = "$repo/examples/smashy-smashy" }
# Each game's builds come from its project file (spec 12.4). The reader and CompileOptions.Build are internal, so
# through reflection.
$assembly = [Grousy.Compiler.CompileOptions].Assembly
$any = [Reflection.BindingFlags]'Public, NonPublic, Static, Instance'
$readProject = $assembly.GetType('Grousy.Compiler.Projects.Project').GetMethod('Read', $any)
$buildProperty = [Grousy.Compiler.CompileOptions].GetProperty('Build', $any)
$catalog = [Grousy.Compiler.PlatformCatalog]::From((Join-Path $bin 'platforms'))
$total = 0.0
foreach ($game in $games.Keys | Sort-Object) {
    $project = $readProject.Invoke($null, @("$($games[$game])/grousy.json", $catalog))
    foreach ($target in 'c64', 'atari', 'apple2', 'nes') {
        $build = @($project.GetType().GetProperty('Builds').GetValue($project) | Where-Object { $_.Name -eq $target })[0]
        $main = $build.GetType().GetProperty('Main').GetValue($build)
        $source = [IO.File]::ReadAllText($main)
        $platform = $catalog.ByName($target)
        $options = [Grousy.Compiler.CompileOptions]@{ Platform = $platform; SourcePath = $main; LibraryDirectory = $lib }
        $buildProperty.SetValue($options, $build)
        $compile = { [void][Grousy.Compiler.GrousyCompiler]::Compile($source, $options) }
        1..3 | ForEach-Object { & $compile }
        $times = 1..$Runs | ForEach-Object { $w = [Diagnostics.Stopwatch]::StartNew(); & $compile; $w.Elapsed.TotalMilliseconds }
        $median = Get-Median $times
        $total += $median
        '{0,-14} {1,-7} {2,8:F1} ms' -f $game, $target, $median
    }
}
'{0,-22} {1,8:F1} ms' -f 'compile, sum of medians', $total

$grousy = Join-Path $bin 'grousy.exe'
$main = "$repo/validation/all/galaxy-stars/src/main.grousy"
& $grousy run --target c64 --no-warnings --cycles 1000000 $main | Out-Null   # the c64 build of the project, found from the file
$rates = 1..5 | ForEach-Object {
    $w = [Diagnostics.Stopwatch]::StartNew()
    & $grousy run --target c64 --no-warnings --cycles $Cycles $main | Out-Null
    $Cycles / $w.Elapsed.TotalSeconds / 1e6
}
'{0,-22} {1,8:F1} million cycles/s ({2} cycles, median of 5)' -f 'emulator', (Get-Median $rates), $Cycles
