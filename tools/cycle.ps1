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
A step stopped by a usage limit waits: its session is resumed every -PollMinutes
(default 30) until it gets through, for at most -WaitHours (default 12).
Logs go to cycle-logs/<time>-<branch>/ in the main checkout, one .jsonl per step
and <step>-attempt<n>.jsonl for each resume after a usage limit (follow one with
Get-Content -Wait). A step's session can be opened afterwards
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
    [double]$BudgetUsd = 25,
    [int]$PollMinutes = 30,
    [double]$WaitHours = 12
)
$ErrorActionPreference = 'Stop'

$main = Split-Path $PSScriptRoot -Parent
$dev = Join-Path (Split-Path $main -Parent) '6502-language-dev'
$logs = Join-Path $main "cycle-logs/$(Get-Date -Format yyyyMMdd-HHmmss)-$Branch"
New-Item -ItemType Directory -Force $logs | Out-Null
$unattended = 'This session runs unattended from tools/cycle.ps1: nobody can answer questions. ' +
    'Do not ask the user anything; follow the command, and end with its Next: line.'
$steps = @()

# The last "<Key>: value" line of a report. Bold and backticks are dropped, and a list
# marker is allowed: "- **Next:** merge x".
function Get-Line([string]$Text, [string]$Key) {
    $plain = $Text -replace '[*`]', ''
    $m = [regex]::Matches($plain, "(?m)^[ \t]*(?:-[ \t]+)?$Key`:[ \t]*(\S.*?)\s*$")
    if ($m.Count) { $m[$m.Count - 1].Groups[1].Value } else { '' }
}

# One claude -p run. Limited: the CLI reported a rejected usage limit (a rate_limit_event).
function Invoke-Claude([string]$Dir, [string]$Log, [string[]]$Arguments) {
    Write-Host "  log: $Log"
    Push-Location $Dir
    try {
        claude @Arguments --permission-mode auto --permission-prompts none `
            --output-format stream-json --verbose --max-budget-usd $BudgetUsd `
            --append-system-prompt $unattended > $Log
    } finally { Pop-Location }
    $events = Get-Content $Log | Where-Object { $_ -match '"type":"(result|rate_limit_event|system)"' } |
        ForEach-Object { try { $_ | ConvertFrom-Json } catch { } }
    $result = $events | Where-Object { $_.type -eq 'result' } | Select-Object -Last 1
    [pscustomobject]@{
        Session = ($events | Where-Object { $_.session_id } | Select-Object -Last 1).session_id
        Cost    = if ($result) { [double]$result.total_cost_usd } else { 0 }
        Text    = if ($result -and $result.result) { $result.result } else { '' }
        Limited = [bool]($events | Where-Object { $_.type -eq 'rate_limit_event' -and
                                                  $_.rate_limit_info.status -eq 'rejected' })
    }
}

function Invoke-Step([string]$Name, [string]$Dir, [string]$Prompt) {
    Write-Host "[$(Get-Date -Format HH:mm)] $Name in $Dir`: $Prompt"
    $run = Invoke-Claude $Dir (Join-Path $logs "$Name.jsonl") @('-p', $Prompt)
    $session = $run.Session
    $cost = $run.Cost
    # A step stopped by a usage limit is resumed every -PollMinutes, for at most -WaitHours.
    $giveUp = (Get-Date).AddHours($WaitHours)
    $attempt = 1
    while ($run.Limited -and -not (Get-Line $run.Text 'Next')) {
        $retryAt = (Get-Date).AddMinutes($PollMinutes)
        if ($retryAt -gt $giveUp) { break }
        Write-Host "  usage limit reached; trying again at $($retryAt.ToString('HH:mm'))"
        while ((Get-Date) -lt $retryAt) { Start-Sleep -Seconds 60 }   # wall clock, so sleep does not stretch it
        $attempt++
        $arguments = if ($session) {
            @('-p', 'You were stopped by a usage limit. Continue where you stopped, and end with the Next: line.', '--resume', $session)
        } else { @('-p', $Prompt) }
        Write-Host "[$(Get-Date -Format HH:mm)] $Name, attempt $attempt"
        $run = Invoke-Claude $Dir (Join-Path $logs "$Name-attempt$attempt.jsonl") $arguments
        if ($run.Session) { $session = $run.Session }
        $cost += $run.Cost
    }
    $text = $run.Text
    $step = [pscustomobject]@{
        Name    = $Name
        Dir     = $Dir
        Session = $session
        Cost    = [math]::Round($cost, 2)
        Next    = Get-Line $text 'Next'
        Review  = Get-Line $text 'Review'
        Suggestions = Get-Line $text 'Suggestions'
        Text    = $text
    }
    if (-not $step.Next) {
        $step.Next = if ($run.Limited) { "human (still at the usage limit after $WaitHours hours; resume the session)" }
                     else { 'human (the step ended without a Next: line; see its log)' }
    }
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
# The review's "Suggestions: <n>" line; without one, the review file's finding headings
# that say suggestion ("### 2. Suggestion: ...", "### 3. ... (suggestion)").
function Get-Suggestions($Step) {
    if ($Step.Suggestions -match '^\d+') { return [int]$Matches[0] }
    if (-not $Step.Review) { return 0 }
    $path = Join-Path $main $Step.Review
    if (-not (Test-Path $path)) { return 0 }
    return @(Select-String -Path $path -Pattern '^(#+|\*\*)\s*\d+\..*\bsuggestion\b').Count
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
            $n = Get-Suggestions $s
            if ($suggestionsRound -or $n -eq 0) { Stop-Cycle "ready to merge; run /merge $Branch when you agree" }
            Write-Host "  ready, with $n suggestion(s): one more round fixes them before the merge"
            $suggestionsRound = $true
            $round++
            $codePrompt = "/code fix the suggestions in $($s.Review) (the review found the branch ready to merge)"
            $step = 'code'
            continue
        }
        if ($s.Next -notmatch '^code\b') { Stop-Cycle "the review says Next: $($s.Next)" }
        # The suggestions round does not count against -Rounds.
        if ($round - [int]$suggestionsRound -ge $Rounds) { Stop-Cycle "the round limit ($Rounds reviews) is reached" }
        $round++
        $codePrompt = if ($s.Review) { "/code fix the must-fix findings in $($s.Review)" }
                      else { "/code fix the must-fix findings of the latest review of $Branch" }
        $step = 'code'
    }
}
