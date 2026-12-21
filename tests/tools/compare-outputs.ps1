# Rule 1 of the architecture review's brief (docs/roadmap-archive.md, "Architecture review: SOLID"): a refactoring keeps
# every output identical. This script builds the compiler, then builds every project file's builds (the examples
# and the validation programs, spec 12.4), and runs a corpus of programs with errors through `grousy --json`. It keeps every output
# (the binary, the listing, the labels, the line table, overlays, the report and the --json text) in one folder.
#
#   pwsh tests/tools/compare-outputs.ps1 <folder>              # write the outputs to <folder>
#   pwsh tests/tools/compare-outputs.ps1 <folder> -Against <b>  # write them, then compare with folder <b>
#   pwsh tests/tools/compare-outputs.ps1 <folder> -Repo <checkout>  # the compiler and programs of another checkout
#
# A build's outputs are filed by its project's folder and its name (examples_c64/player/), not by the paths it
# writes, so that checkouts that write them to different places (build/<name>/, spec 12.4) compare.
# Compare after each commit with the folder written before the first one. Exit code 0: identical (or no -Against).
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$Against,
    [string]$Repo = "$PSScriptRoot/../.."
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path $Repo).Path
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path $Out) { Remove-Item -Recurse -Force $Out }
$work = Join-Path ([IO.Path]::GetTempPath()) ("grousy-compare-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$bin = Join-Path $work 'bin'
New-Item -ItemType Directory -Force $Out, $work | Out-Null

dotnet build "$repo/src/Grousy.Cli" -c Release -o $bin --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
$grousy = Join-Path $bin 'grousy.exe'

# The sources, copied so that nothing is written into the repository. Only the files git tracks: a build file left in
# the checkout (examples/c64/player.prg, which player_host.grousy includes) would make the outputs differ by checkout.
$src = Join-Path $work 'src'
git -C $repo ls-files -z examples validation | ForEach-Object { $_ -split "`0" } | Where-Object { $_ } | ForEach-Object {
    $to = Join-Path $src $_
    New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
    Copy-Item -LiteralPath (Join-Path $repo $_) $to
}
if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed' }
# The sample platform package, which building its plug-in puts together (examples/packages/plugin/vic20.csproj).
if (Test-Path "$repo/examples/packages/plugin") {
    dotnet build "$repo/examples/packages/plugin" --nologo -v q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'the sample package''s build failed' }
    Copy-Item -Recurse "$repo/examples/packages/build" "$src/examples/packages/build"
}
Copy-Item -Recurse "$PSScriptRoot/compare-errors" "$src/errors"

$targets = 'c64', 'atari', 'apple2', 'nes'
$jobs = [Collections.Generic.List[object]]::new()
# The programs: each project file's builds (spec 12.4), one job per project, so that its builds run in the file's order
# and a build that reads another's output (player_host.grousy reads player.prg) finds it.
Get-ChildItem "$src/examples", "$src/validation" -Recurse -Filter grousy.json -File | ForEach-Object {
    $builds = @((Get-Content -Raw $_.FullName | ConvertFrom-Json).builds.PSObject.Properties | ForEach-Object { @{ Name = $_.Name } })
    $jobs.Add(@{ Project = $_.FullName; Builds = $builds })
}
# The error corpus, through --json, on every target.
Get-ChildItem "$src/errors" -Filter e*.grousy -File | ForEach-Object {
    foreach ($t in $targets) { $jobs.Add(@{ File = $_.FullName; Target = $t }) }
}

$jobs | ForEach-Object -ThrottleLimit 8 -Parallel {
    $job = $_
    # Paths differ from run to run: write them relative, as they are and as JSON escapes them.
    function Relative([string]$text, [string]$dir) {
        foreach ($p in @(@($dir, '<out>'), @($using:src, '<src>'), @($using:work, '<work>'))) {
            $text = $text.Replace($p[0], $p[1]).Replace($p[0].Replace('\', '\\'), $p[1])
        }
        $text
    }
    function Folder([string]$file, [string]$target) {
        $rel = [IO.Path]::GetRelativePath($using:src, $file) -replace '[\\/]', '_'
        $dir = Join-Path $using:Out ($rel -replace '\.grousy$', '') | Join-Path -ChildPath $target
        New-Item -ItemType Directory -Force $dir | Out-Null
        $dir
    }
    if ($job.File) {
        $dir = Folder $job.File $job.Target
        Push-Location (Split-Path $job.File)
        try { $text = & $using:grousy --target $job.Target -o (Join-Path $dir 'program.out') --json $job.File 2>&1 | Out-String; $code = $LASTEXITCODE }
        finally { Pop-Location }
        [IO.File]::WriteAllText((Join-Path $dir "console.txt"), "exit $code`n$(Relative $text $dir)")
        return
    }
    foreach ($build in $job.Builds) {
        $rel = [IO.Path]::GetRelativePath($using:src, (Split-Path $job.Project)) -replace '[\\/]', '_'
        $dir = Join-Path $using:Out $rel | Join-Path -ChildPath $build.Name
        New-Item -ItemType Directory -Force $dir | Out-Null
        Push-Location (Split-Path $job.Project)
        try { $lines = @(& $using:grousy $job.Project $build.Name 2>&1 | ForEach-Object { "$_" }); $code = $LASTEXITCODE }
        finally { Pop-Location }
        # The files as the comparison names them: the program as program.out, its listing, labels and line table as
        # program.*, overlays and API modules under their own names; then the build's heading is left out.
        $written = @($lines | Where-Object { $_ -like 'Wrote *' } | ForEach-Object { $_.Substring(6) })
        $text = ($lines | Select-Object -Skip 1 | ForEach-Object {
            if ($_ -like 'Wrote *') {
                $f = $_.Substring(6)
                $name = if ($f -eq $written[-1]) { 'program.out' } else { Split-Path -Leaf $f }
                "Wrote $(Join-Path $dir $name)"
            } else { $_ }
        }) -join [Environment]::NewLine
        if ($written.Count) {
            $program = $written[-1]
            foreach ($f in $written) { if ($f -ne $program) { Copy-Item -LiteralPath $f (Join-Path $dir (Split-Path -Leaf $f)) } }
            Copy-Item -LiteralPath $program (Join-Path $dir 'program.out')
            foreach ($f in Get-ChildItem ([IO.Path]::ChangeExtension($program, '.*')) -File) {
                if ($f.FullName -ne $program -and $f.Extension -ne '.grousy') { Copy-Item -LiteralPath $f.FullName (Join-Path $dir ('program' + $f.Extension)) }
            }
        }
        [IO.File]::WriteAllText((Join-Path $dir "console.txt"), "exit $code`n$(Relative ($text + [Environment]::NewLine) $dir)")
    }
}

Remove-Item -Recurse -Force $work
Write-Host "Wrote $(@($jobs | ForEach-Object { if ($_.Builds) { $_.Builds.Count } else { 1 } } | Measure-Object -Sum).Sum) builds to $Out"

if ($Against) {
    $Against = [IO.Path]::GetFullPath($Against)
    $a = Get-ChildItem $Against -Recurse -File | ForEach-Object { [IO.Path]::GetRelativePath($Against, $_.FullName) }
    $b = Get-ChildItem $Out -Recurse -File | ForEach-Object { [IO.Path]::GetRelativePath($Out, $_.FullName) }
    $diff = @(Compare-Object @($a) @($b) | ForEach-Object { "$($_.InputObject): only in $(if ($_.SideIndicator -eq '<=') { $Against } else { $Out })" })
    foreach ($f in $a | Where-Object { $b -contains $_ }) {
        $x = [IO.File]::ReadAllBytes((Join-Path $Against $f)); $y = [IO.File]::ReadAllBytes((Join-Path $Out $f))
        if (-not [Linq.Enumerable]::SequenceEqual($x, $y)) { $diff += "$f differs" }
    }
    if ($diff.Count) { $diff | Select-Object -First 40 | ForEach-Object { Write-Host $_ }; Write-Host "$($diff.Count) differences"; exit 1 }
    Write-Host "Identical: $($a.Count) files"
}
exit 0
