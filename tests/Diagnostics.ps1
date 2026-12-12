# Summarize each Unity process separately, including a guest's first visit.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Run,
    [switch] $Baseline
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Run).Path
$reports = foreach ($role in 'host','client','late') {
    foreach ($visit in 'first-visit','diagnostics') {
        $folder = Join-Path $root "$role\$visit"
        if (!(Test-Path -LiteralPath $folder)) {
            if ($visit -eq 'diagnostics' -and $role -ne 'late') { throw "Missing $role diagnostics." }
            continue
        }
        $unity = [IO.File]::ReadAllText("$folder\output_log.txt")
        $sync = if (!$Baseline) { [IO.File]::ReadAllText("$folder\WinterTogether.log") } else { '' }
        $exceptions = [regex]::Matches($unity, '(?m)^[\w.]+Exception:.*$')
        $errors = [regex]::Matches($sync, 'Disabled after error|Ignored invalid packet|Startup guard unavailable|Stopped job compatibility|Steam startup guard unavailable')
        [pscustomobject]@{
            Process = "$role/$visit"
            Exceptions = $exceptions.Count
            SyncErrors = $errors.Count
            ListIndex = [regex]::Matches($unity, 'Index is less than 0 or more than or equal to the list count').Count
            Audio = [regex]::Matches($unity, 'Trying to play disposed sound!').Count
            Input = [regex]::Matches($unity, '<RI> Failed to get input data').Count
            SteamLookups = [regex]::Matches($unity, 'SteamUserStats.GetAchievement failed').Count
        }
    }
}
$reports | Format-Table -AutoSize | Out-Host
if (!$Baseline -and ($reports | Where-Object { $_.Exceptions -or $_.SyncErrors })) {
    throw "A game exception or sync error was detected. Review the logs under $root."
}
