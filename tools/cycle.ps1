<#
.SYNOPSIS
Runs the code and review loop of docs/workflow.md unattended: /code in the coding
worktree, then /review in the main checkout, repeated until a step's last "Next:"
line says anything other than to go on.

.DESCRIPTION
Each step is a new headless Claude session (the same as /clear and the command).
It stops when:
  - a review says "Next: merge" (ready; merging stays manual). When that review has
    suggestions, one more round runs first: /code fixes the suggestions, then /review
    checks the changes. That round runs once; after it, a ready review stops the loop,
  - any step says "Next: spec" or "Next: human", or gives no "Next:" line,
  - the coding worktree ends up on another branch,
  - -Rounds reviews have run.
Logs go to cycle-logs/<time>-<branch>/ in the main checkout, one .jsonl per step
(follow one with Get-Content -Wait). A step's session can be opened afterwards
with "claude --resume <id>", run from the step's directory.

.EXAMPLE
pwsh tools/cycle.ps1 v1-smashy-atari -Rounds 1
pwsh tools/cycle.ps1 v1-smashy-atari -Start review
pwsh tools/cycle.ps1 v1-apple2 -Task "V1 batch 4"     # a new branch: the first /code creates it
#>
param(
    [Parameter(Mandatory)][string]$Branch,
    [int]$Rounds = 3,
    [ValidateSet('code', 'review')][string]$Start = 'code',
    [string]$Task = '',
    [double]$BudgetUsd = 25
)
$ErrorActionPreference = 'Stop'

$main = Split-Path $PSScriptRoot -Parent
$dev = Join-Path (Split-Path $main -Parent) '6502-language-dev'
$logs = Join-Path $main "cycle-logs/$(Get-Date -Format yyyyMMdd-HHmmss)-$Branch"
New-Item -ItemType Directory -Force $logs | Out-Null
$unattended = 'This session runs unattended from tools/cycle.ps1: nobody can answer questions. ' +
    'Do not ask the user anything; follow the command, and end with its Next: line.'
$steps = @()

function Invoke-Step([string]$Name, [string]$Dir, [string]$Prompt) {
    $log = Join-Path $logs "$Name.jsonl"
    Write-Host "[$(Get-Date -Format HH:mm)] $Name in $Dir`: $Prompt"
    Write-Host "  log: $log"
    Push-Location $Dir
    try {
        claude -p $Prompt --permission-mode auto --permission-prompts none `
            --output-format stream-json --verbose --max-budget-usd $BudgetUsd `
            --append-system-prompt $unattended > $log
    } finally { Pop-Location }

    $result = Get-Content $log | Where-Object { $_ -match '"type":"result"' } |
        ForEach-Object { $_ | ConvertFrom-Json } | Where-Object { $_.type -eq 'result' } |
        Select-Object -Last 1
    $text = if ($result -and $result.result) { $result.result } else { '' }
    $line = { param($key) $m = [regex]::Matches($text, "(?m)^[ \t]*$key`:[ \t]*(\S.*?)\s*$")
              if ($m.Count) { $m[$m.Count - 1].Groups[1].Value } else { '' } }
    $step = [pscustomobject]@{
        Name    = $Name
        Dir     = $Dir
        Session = if ($result) { $result.session_id } else { '' }
        Cost    = if ($result) { [math]::Round($result.total_cost_usd, 2) } else { 0 }
        Next    = & $line 'Next'
        Review  = & $line 'Review'
        Text    = $text
    }
    if (-not $step.Next) { $step.Next = 'human (the step ended without a Next: line; see its log)' }
    Write-Host "  -> Next: $($step.Next)   (`$$($step.Cost))"
    $script:steps += $step
    return $step
}

function Stop-Cycle([string]$Reason) {
    $last = $steps[-1]
    Write-Host ''
    Write-Host "Stopped: $Reason"
    Write-Host "Branch $Branch was at $startCommit when the loop started."
    Write-Host "Total cost: `$$(($steps | Measure-Object Cost -Sum).Sum)"
    Write-Host 'Steps (claude --resume <id>, from the directory shown):'
    foreach ($s in $steps) { Write-Host "  $($s.Name): $($s.Session)  [$($s.Dir)]  Next: $($s.Next)" }
    Write-Host ''
    Write-Host "Last report ($($last.Name)):"
    Write-Host $last.Text
    exit 0
}

$codePrompt = "/code $Task".Trim()
git -C $main rev-parse --verify --quiet "refs/heads/$Branch" | Out-Null
if ($LASTEXITCODE -eq 0) {
    $startCommit = git -C $main rev-parse --short $Branch
} else {
    if ($Start -eq 'review') { Write-Host "There is no branch '$Branch' to review."; exit 1 }
    $startCommit = git -C $main rev-parse --short main
    $codePrompt += " (the milestone branch does not exist yet: create it from main as '$Branch')"
}
# The review's findings headed "Suggestion:" ("### 2. Suggestion: ...", "**1. Suggestion: ...").
function Get-Suggestions([string]$Review) {
    if (-not $Review) { return 0 }
    $path = Join-Path $main $Review
    if (-not (Test-Path $path)) { return 0 }
    return @(Select-String -Path $path -Pattern '^[#*\s\d.]*Suggestion\b').Count
}

$round = 1
$step = $Start
$suggestionsRound = $false
while ($true) {
    if ($step -eq 'code') {
        $s = Invoke-Step "round$round-code" $dev $codePrompt
        $now = git -C $dev branch --show-current
        if ($now -ne $Branch) { Stop-Cycle "the coding worktree is on '$now', not '$Branch'" }
        if ($s.Next -notmatch '^review\b') { Stop-Cycle "the coding step says Next: $($s.Next)" }
        $step = 'review'
    } else {
        $s = Invoke-Step "round$round-review" $main "/review $Branch"
        if ($s.Next -match '^merge\b') {
            $n = Get-Suggestions $s.Review
            if ($suggestionsRound -or $n -eq 0) { Stop-Cycle "ready to merge; run /merge $Branch when you agree" }
            Write-Host "  ready, with $n suggestion(s): one more round fixes them before the merge"
            $suggestionsRound = $true
            $round++
            $codePrompt = "/code fix the suggestions in $($s.Review) (the review found the branch ready to merge)"
            $step = 'code'
            continue
        }
        if ($s.Next -notmatch '^code\b') { Stop-Cycle "the review says Next: $($s.Next)" }
        if ($round -ge $Rounds) { Stop-Cycle "the round limit ($Rounds reviews) is reached" }
        $round++
        $codePrompt = if ($s.Review) { "/code fix the must-fix findings in $($s.Review)" }
                      else { "/code fix the must-fix findings of the latest review of $Branch" }
        $step = 'code'
    }
}
