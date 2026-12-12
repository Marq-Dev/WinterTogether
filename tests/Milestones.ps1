# Uses Session.ps1's disposable gameplay hook. Run on a trusted network.
[CmdletBinding()]
param(
    [string] $Plugin = "$PSScriptRoot\..\dist\WinterTogether.dll",
    [string] $Game = "${env:ProgramFiles(x86)}\Steam\steamapps\common\My Winter Car"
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
    Write-Host (Read-SessionLog "$g\Milestones.log")
}

& "$PSScriptRoot\Session.ps1" -Plugin $Plugin -Game $Game -Gameplay -ObserveSeconds 2
