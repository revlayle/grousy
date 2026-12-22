<#
.SYNOPSIS
The relative links of a release zip's README.md and guide (docs/guide/), for release.yml.

.DESCRIPTION
With -Ref: a relative link to a file or folder that the zip does not hold at that path becomes its GitHub address
at that tag or commit, in the zip's copies. A link that the repository does not have either stays as it is, so the
check finds it.

Without -Ref: checks that the guide is there and that every relative link names a file or folder in the zip. Exits
with 1 when one does not, after printing the file and the link of each.

Links in code (blocks and `spans`) are text, and are left alone. Names are compared with their case, on every machine.

.PARAMETER Zip
The folder that is zipped, or the unpacked zip.

.PARAMETER Ref
The release's tag, or a commit.
#>
param([Parameter(Mandatory)][string] $Zip, [string] $Ref)

$ErrorActionPreference = 'Stop'
$GitHub = 'https://github.com/revlayle/grousy'
$Zip = (Resolve-Path -LiteralPath $Zip).Path

# Code comes first, so that a link inside it is not taken for one: a fenced block, then a span. Then a Markdown link
# or image, a reference's definition, and an HTML attribute.
$Link = [regex] @'
(?mx)
  ^[ \t]*(?<fence>`{3,}|~{3,})[^\n]*\n (?s:.*?) ^[ \t]*\k<fence>
| (?<!`)(?<ticks>`+)(?!`) (?:(?!\n\s*\n)(?s:.))*? (?<!`)\k<ticks>(?!`)
| \]\([ \t]*<?(?<target>[^)\s>]+)
| ^[ ]{0,3}\[[^\]\n]+\]:[ \t]*<?(?<target>[^\s>]+)
| \b(?:src|href)=["'](?<target>[^"']+)
'@

# Every file's path from the root with '/', and every folder's.
function Get-PathSet([string[]] $Files) {
    $folders = [Collections.Generic.HashSet[string]]::new()
    foreach ($file in $Files) {
        for ($i = $file.LastIndexOf('/'); $i -gt 0; $i = $file.LastIndexOf('/', $i - 1)) { [void] $folders.Add($file.Substring(0, $i)) }
    }
    @{ Files = [Collections.Generic.HashSet[string]]::new($Files); Folders = $folders }
}

# The path from the root that a link in $File names, without its #section; null when it leaves the root.
function Resolve-Link([string] $File, [string] $Target) {
    $path = [Collections.Generic.List[string]]::new()
    if ($Target.StartsWith('/')) { return $null }
    foreach ($part in ($File -replace '[^/]*$') + ($Target -replace '#.*$') -split '/') {
        if ($part -eq '..') {
            if ($path.Count -eq 0) { return $null }
            $path.RemoveAt($path.Count - 1)
        }
        elseif ($part -notin '', '.') { $path.Add($part) }
    }
    $path -join '/'
}

function Test-Relative([string] $Target) { $Target -and $Target -notmatch '^(#|//|[A-Za-z][A-Za-z0-9+.-]*:)' }

$inZip = Get-PathSet (Get-ChildItem -LiteralPath $Zip -Recurse -File -Force |
    ForEach-Object { [IO.Path]::GetRelativePath($Zip, $_.FullName).Replace('\', '/') })
if (-not $inZip.Files.Contains('docs/guide/README.md')) { Write-Host 'docs/guide/README.md is not in the zip'; exit 1 }
$pages = @('README.md') + @($inZip.Files | Where-Object { $_ -like 'docs/guide/*.md' } | Sort-Object)

if ($Ref) {
    $tracked = git -C $PSScriptRoot/../.. ls-files
    if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed' }
    $inRepository = Get-PathSet $tracked
}

$broken = 0
foreach ($page in $pages) {
    $file = Join-Path $Zip $page
    $text = [IO.File]::ReadAllText($file)
    $new = [Text.StringBuilder]::new()
    $end = 0
    foreach ($match in $Link.Matches($text)) {
        $group = $match.Groups['target']
        $target = $group.Value
        if (-not (Test-Relative $target)) { continue }
        $path = Resolve-Link $page $target
        if ($path -and ($inZip.Files.Contains($path) -or $inZip.Folders.Contains($path))) { continue }
        if (-not $Ref) {
            Write-Host "${page}: the link '$target' names no file or folder in the zip"
            $broken++
            continue
        }
        $kind = if (-not $path) { $null } elseif ($inRepository.Files.Contains($path)) { 'blob' } elseif ($inRepository.Folders.Contains($path)) { 'tree' }
        if (-not $kind) { continue }
        $section = if ($target.Contains('#')) { $target.Substring($target.IndexOf('#')) } else { '' }
        [void] $new.Append($text, $end, $group.Index - $end).Append("$GitHub/$kind/$Ref/$path$section")
        $end = $group.Index + $group.Length
    }
    if ($end -gt 0) { [IO.File]::WriteAllText($file, $new.Append($text, $end, $text.Length - $end).ToString()) }
}
if ($broken -gt 0) { Write-Host "Broken links: $broken"; exit 1 }
exit 0
