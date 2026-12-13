# Rule 1 of the architecture review's brief (docs/roadmap.md, "Architecture review: SOLID"): a refactoring keeps
# every output identical. This script builds the compiler, then compiles every example and every validation game
# for each of its targets, and runs a corpus of programs with errors through `grousy --json`. It keeps every output
# (the binary, the listing, the labels, the line table, overlays, the report and the --json text) in one folder.
#
#   pwsh tests/tools/compare-outputs.ps1 <folder>              # write the outputs to <folder>
#   pwsh tests/tools/compare-outputs.ps1 <folder> -Against <b>  # write them, then compare with folder <b>
#
# Compare after each commit with the folder written before the first one. Exit code 0: identical (or no -Against).
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$Against
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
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
Copy-Item -Recurse "$PSScriptRoot/compare-errors" "$src/errors"

$targets = 'c64', 'atari', 'apple2', 'nes'
$jobs = [Collections.Generic.List[object]]::new()
# The examples, each with the target its folder names.
foreach ($t in $targets) {
    Get-ChildItem "$src/examples/$t" -Filter *.grousy -File | ForEach-Object { $jobs.Add(@{ File = $_.FullName; Target = $t; Json = $false }) }
}
# The games: each main.grousy (src/ and src/<platform>/) on every target, failures included.
Get-ChildItem "$src/examples/smashy-smashy", "$src/validation" -Recurse -Filter main.grousy -File | ForEach-Object {
    foreach ($t in $targets) { $jobs.Add(@{ File = $_.FullName; Target = $t; Json = $false }) }
}
# The error corpus, through --json, on every target.
Get-ChildItem "$src/errors" -Filter e*.grousy -File | ForEach-Object {
    foreach ($t in $targets) { $jobs.Add(@{ File = $_.FullName; Target = $t; Json = $true }) }
}

$jobs | ForEach-Object -ThrottleLimit 8 -Parallel {
    $job = $_
    $rel = [IO.Path]::GetRelativePath($using:src, $job.File) -replace '[\\/]', '_'
    $dir = Join-Path $using:Out ($rel -replace '\.grousy$', '') | Join-Path -ChildPath $job.Target
    New-Item -ItemType Directory -Force $dir | Out-Null
    $output = Join-Path $dir ('program' + '.out')
    $arguments = @('--target', $job.Target, '-o', $output)
    if ($job.Json) { $arguments += '--json' }
    $arguments += $job.File
    Push-Location (Split-Path $job.File)
    try { $text = & $using:grousy @arguments 2>&1 | Out-String; $code = $LASTEXITCODE }
    finally { Pop-Location }
    # Paths differ from run to run: write them relative, as they are and as JSON escapes them.
    foreach ($p in @(@($dir, '<out>'), @($using:src, '<src>'), @($using:work, '<work>'))) {
        $text = $text.Replace($p[0], $p[1]).Replace($p[0].Replace('\', '\\'), $p[1])
    }
    [IO.File]::WriteAllText((Join-Path $dir "console.txt"), "exit $code`n$text")
}

Remove-Item -Recurse -Force $work
Write-Host "Wrote $($jobs.Count) builds to $Out"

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
