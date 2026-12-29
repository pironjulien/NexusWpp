# Run by the Release workflow (.github/workflows/release.yml, job checks): waits until the CI, CodeQL and Security
# workflows are green on the commit to publish. Same rule as the shared product-promote of NexusSystem: one that is red
# or cancelled refuses at once; one still running is awaited up to TimeoutMinutes; one that never started is refused
# after StartMinutes, never awaited for good. The latest run of each workflow counts. Needs only actions: read.
#Requires -Version 7
param(
    [string]$Repository = $env:REPOSITORY,
    [string]$Commit = $env:GITHUB_SHA,
    [string[]]$Workflows = @('ci.yml', 'codeql.yml', 'security.yml'),
    [double]$StartMinutes = 10,
    [double]$TimeoutMinutes = 90,
    [double]$PollSeconds = 30
)
$ErrorActionPreference = 'Stop'
$clock = [Diagnostics.Stopwatch]::StartNew()

function Deny([string]$reason, [string[]]$lines) {
    foreach ($line in @("Nothing is published: $reason") + $lines) { Write-Host "::error::$line" }
    exit 1
}

while ($true) {
    $red = @(); $waiting = @(); $absent = @()
    foreach ($workflow in $Workflows) {
        $answer = & gh api "repos/$Repository/actions/workflows/$workflow/runs?head_sha=$Commit&per_page=100" 2>&1 | Out-String
        if ($LASTEXITCODE -ne 0) {
            # A refused request stays refused; an outage or a rate limit is asked again until the deadline.
            if ($answer -match 'HTTP 40[0-4]' -and $answer -notmatch 'rate limit') { $red += "${workflow}: $($answer.Trim())" }
            else { $waiting += "${workflow}: GitHub API unavailable, $($answer.Trim())" }
            continue
        }
        $run = ($answer | ConvertFrom-Json).workflow_runs | Sort-Object id | Select-Object -Last 1
        if (-not $run) { $absent += "${workflow}: no run on $Commit" }
        elseif ($run.status -ne 'completed') { $waiting += "${workflow}: $($run.status), $($run.html_url)" }
        elseif ($run.conclusion -ne 'success') { $red += "${workflow}: $($run.conclusion), $($run.html_url)" }
    }
    if ($red) { Deny 'a check of this commit is not green. Re-run it, then the failed jobs of this Release run, or push a fix to main.' $red }
    if ($absent -and $clock.Elapsed.TotalMinutes -ge $StartMinutes) {
        Deny 'a workflow never ran on this commit. Push a new commit to main: every workflow runs on it.' $absent
    }
    $waiting += $absent
    if (-not $waiting) { Write-Host "Green on ${Commit}: $($Workflows -join ', ')."; exit 0 }
    if ($clock.Elapsed.TotalMinutes -ge $TimeoutMinutes) {
        Deny 'the checks of this commit did not finish in time. Once they are green, re-run the failed jobs of this Release run.' $waiting
    }
    Write-Host "Waiting for:`n$($waiting -join "`n")"
    Start-Sleep -Seconds $PollSeconds
}
