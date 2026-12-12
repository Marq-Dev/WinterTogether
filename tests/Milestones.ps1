# Uses Session.ps1's disposable gameplay hook. Run on a trusted network.
[CmdletBinding()]
param(
    [string] $Plugin = "$PSScriptRoot\..\dist\WinterTogether.dll",
    [string] $Game = "${env:ProgramFiles(x86)}\Steam\steamapps\common\My Winter Car",
    [switch] $Settled
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Build-GameplayProbe {
    $refs = foreach ($lib in 'mscorlib','System','System.Core','UnityEngine','PlayMaker','Assembly-CSharp','Assembly-CSharp-firstpass','Assembly-UnityScript','Assembly-UnityScript-firstpass') {
        "/reference:$Game\mywintercar_Data\Managed\$lib.dll"
    }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /noconfig /target:library /nostdlib+ /warnaserror+ @refs "/reference:$tools\msc\managed\MSCLoader.dll" "/out:$run\GameplayProbe.dll" "$PSScriptRoot\Milestones.cs"
    if ($LASTEXITCODE) { throw 'Milestone probe compilation failed.' }
}

function Invoke-GameplayProbe {
    $h = $instances[0].Log
    $g = $instances[1].Log
    Wait-Session 'initial shared world' {
        (Read-SessionLog "$h\WinterTogether.log") -match 'Snapshot acknowledged by #1' -and
        (Read-SessionLog "$g\WinterTogether.log") -match 'Snapshot received from host, matched [1-9]'
    }
    # The base mod registers jobs and world machines in separate, delayed scans.
    # By default probe immediately to keep exercising the early join window.
    if ($Settled) {
        Write-Host 'Waiting 20 seconds after the initial shared snapshot before probing.'
        $readyAt = [DateTime]::UtcNow.AddSeconds(20)
        Wait-Session 'job and world registration window' { [DateTime]::UtcNow -ge $readyAt } 25
    }
    foreach ($dir in $h,$g) { [IO.File]::WriteAllText("$dir\milestones.ready", '') }
    Wait-Session 'native observations' {
        (Read-SessionLog "$h\Milestones.log") -match 'Observed ' -and
        (Read-SessionLog "$g\Milestones.log") -match 'Observed '
    } 10
    $initial = [regex]::Match((Read-SessionLog "$h\Milestones.log"), 'Observed (\S+)').Groups[1].Value
    if (!(Read-SessionLog "$g\Milestones.log").Contains("Observed $initial")) { throw 'Initial milestone mismatch.' }
    [IO.File]::WriteAllText("$h\milestones.begin", '')
    Wait-Session 'game events on host' { (Read-SessionLog "$h\Milestones.log") -match 'Events |FAILED' } 5
    $events = Read-SessionLog "$h\Milestones.log"
    Write-Host $events
    if ($events -notmatch 'Events taxi=Delay 2 stall=Wait trigger (CabStage=1,Appointment=[1-5],RentalDays=7,\S+)') {
        throw 'Unexpected job event outcome.'
    }
    $changed = $Matches[1]
    Wait-Session 'guest transition held for one second' {
        (Read-SessionLog "$g\Milestones.log").Contains("Stable $changed") -and
        (Read-SessionLog "$h\Milestones.log").Contains("Stable $changed")
    } 6
    [IO.File]::WriteAllText("$h\milestones.end", '')
    Wait-Session 'guest recovery' {
        (Read-SessionLog "$h\Milestones.log").Contains("Restored $initial") -and
        (Read-SessionLog "$g\Milestones.log") -match ("(?s)Stable " + [regex]::Escape($changed) + ".*Stable " + [regex]::Escape($initial))
    } 8
    $guestEvidence = Read-SessionLog "$g\Milestones.log"
    if (!$guestEvidence.Contains("Stable $changed taxi=Delay 2 stall=Wait trigger")) {
        throw 'The guest missed the taxi appointment or rental stall transition.'
    }
    if ($guestEvidence -match 'RentalDays=14,') { throw 'The guest received two rental periods.' }
    # The stall rechecks the rental after eight seconds. Do not force a reset.
    Wait-Session 'both guest jobs back to idle' {
        (Read-SessionLog "$g\Milestones.log").Contains("Both idle $initial")
    } 18
    Write-Host (Read-SessionLog "$g\Milestones.log")
    if ((Read-SessionLog "$h\mwcoop.log") -match '(?:quete|monde) de #1 : (?:JOBS/TAXIJOB|FleaMarket/SaleTable)::Logic#0 ') {
        throw 'A guest job transition echoed back to the host.'
    }
}

& "$PSScriptRoot\Session.ps1" -Plugin $Plugin -Game $Game -Gameplay -ObserveSeconds 2
