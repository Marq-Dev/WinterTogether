# Two live, disposable games. Session.ps1 handles profile isolation and cleanup.
[CmdletBinding()]
param(
    [string] $Plugin = "$PSScriptRoot\..\dist\WinterTogether.dll",
    [string] $Game = "${env:ProgramFiles(x86)}\Steam\steamapps\common\My Winter Car",
    [ValidateRange(160,600)] [int] $TimeoutSeconds = 240,
    [string] $Analyze
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$context = @{Directory=$null}

function Build-GameplayProbe {
    $context.Directory = $run
    $managed = Join-Path $Game 'mywintercar_Data\Managed'
    $refs = foreach ($lib in 'mscorlib','System','System.Core','UnityEngine','PlayMaker','Assembly-CSharp','Assembly-CSharp-firstpass','Assembly-UnityScript','Assembly-UnityScript-firstpass') {
        "/reference:$managed\$lib.dll"
    }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /noconfig /target:library /nostdlib+ /warnaserror+ @refs "/reference:$tools\msc\managed\MSCLoader.dll" "/out:$run\GameplayProbe.dll" "$PSScriptRoot\GameplayProbe.cs"
    if ($LASTEXITCODE) { throw 'Gameplay probe compilation failed.' }
}

function Invoke-GameplayProbe {
    $hLog = $instances[0].Log
    $gLog = $instances[1].Log
    $started = $false
    do {
        foreach ($i in $instances) {
            if ($i.Process.HasExited) { throw "$($i.Role) exited during gameplay checks." }
        }
        $hSample = Read-SessionLog "$hLog\GameplayProbe.log"
        $gSample = Read-SessionLog "$gLog\GameplayProbe.log"
        if (!$started -and $hSample -match 'Ready' -and $gSample -match 'Ready' -and
            (Read-SessionLog "$hLog\WinterTogether.log") -match 'Snapshot acknowledged by #1' -and
            (Read-SessionLog "$gLog\WinterTogether.log") -match 'Snapshot received from host, matched [1-9]') {
            Start-Sleep -Seconds 8
            Write-Host 'Beginning synchronized gameplay checks.'
            $correct = 'Corrected flatbed lookup from Sorbet to Kekmet|Flatbed already uses Kekmet'
            if ((Read-SessionLog "$hLog\WinterTogether.log") -match $correct -and (Read-SessionLog "$gLog\WinterTogether.log") -match $correct) {
                foreach ($i in $instances) { [IO.File]::WriteAllText("$($i.Log)\gameplay.flatbed", '') }
            }
            foreach ($i in $instances) { [IO.File]::WriteAllText("$($i.Log)\gameplay.begin", '') }
            $started = $true
        }
        if ($hSample -match ' Done' -and $gSample -match ' Done') {
            Write-Host 'Both peers finished the gameplay checks.'
            return
        }
        Start-Sleep -Milliseconds 300
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Gameplay probe timeout. Host $hSample Guest $gSample"
}

function Get-Evidence([string]$Text, [string]$Pattern) {
    $match = [regex]::Match($Text, $Pattern)
    if (!$match.Success) { throw "Missing evidence for $Pattern" }
    return $match.Groups[1].Value
}
function Measure-Separation([string]$Left, [string]$Right) {
    $a = $Left.Split(',')
    $b = $Right.Split(',')
    $d = 0.0
    foreach ($axis in 0,1,2) {
        $difference = [double]$a[$axis] - [double]$b[$axis]
        $d += $difference * $difference
    }
    return [Math]::Sqrt($d)
}
function Test-Outcome([string]$Name, [scriptblock]$Check) {
    try {
        if (!(& $Check)) { throw 'Observed states did not match.' }
        Write-Host "PASS  $Name"
        $results.Add([pscustomobject]@{ Test=$Name; Passed=$true; Detail='' })
    } catch {
        Write-Host "FAIL  $Name ($($_.Exception.Message))"
        $results.Add([pscustomobject]@{ Test=$Name; Passed=$false; Detail=$_.Exception.Message })
    }
}
function Test-GameplayResults([string]$Directory) {
    $h = Get-Content -LiteralPath "$Directory\host\diagnostics\GameplayProbe.log" -Raw
    $g = Get-Content -LiteralPath "$Directory\client\diagnostics\GameplayProbe.log" -Raw
    $hm = Get-Content -LiteralPath "$Directory\host\diagnostics\mwcoop.log" -Raw
    $gm = Get-Content -LiteralPath "$Directory\client\diagnostics\mwcoop.log" -Raw
    $results = [Collections.Generic.List[object]]::new()
    $xyz = '([-\d.]+,[-\d.]+,[-\d.]+)'
    Test-Outcome 'Both probes finished without errors' {
        $h -match ' Done' -and $g -match ' Done' -and ($h+$g) -notmatch ' ERROR '
    }
    Test-Outcome 'Host position reached the guest avatar' {
        (Measure-Separation (Get-Evidence $h " Player $xyz") (Get-Evidence $g " Player $xyz")) -lt 1
    }
    Test-Outcome 'Host took the wheel and guest saw the driver' {
        $h -match 'Car5 .*conduite ici' -and $g -match 'Car5 .*menee par #0 au volant'
    }
    Test-Outcome 'Passenger occupied and left seat 0' {
        $h -match '(?s)Seat5 0.*Seat11 0.*Seat14 -1' -and $g -match '(?s)Seat5 0.*Seat11 0.*Seat14 -1'
    }
    Test-Outcome 'Host opened rear door and guest closed it' {
        $pattern = '(?s)Door5 [^\n]*Open=False.*Door8 [^\n]*Open=True.*Door10 [^\n]*Open=False'
        $h -match $pattern -and $g -match $pattern -and $g -match ' Close SORBET'
    }
    Test-Outcome 'Sorbet travelled at least 2 m and ended within 1 m on both peers' {
        $first = Get-Evidence $h " Car10 $xyz"
        $last = Get-Evidence $h " Car11 $xyz"
        $remote = Get-Evidence $g " Car11 $xyz"
        (Measure-Separation $first $last) -ge 2 -and (Measure-Separation $last $remote) -lt 1
    }
    Test-Outcome 'Guest took the wheel after the host exited' {
        $g -match 'Handoff2 .*conduite ici' -and $h -match 'Handoff2 .*menee par #1 au volant'
    }
    Test-Outcome 'Guest drove at least 2 m and ended within 1 m on both peers' {
        $first = Get-Evidence $g " Handoff2 $xyz"
        $last = Get-Evidence $g " Handoff3 $xyz"
        $remote = Get-Evidence $h " Handoff3 $xyz"
        (Measure-Separation $first $last) -ge 2 -and (Measure-Separation $last $remote) -lt 1
    }
    Test-Outcome 'Guest basket reserved two items on both peers' {
        $h -match ' Stock .*panier 0, paniers des autres 2, visibles 10' -and
        $g -match ' Stock .*panier 2, paniers des autres 0, visibles 10'
    }
    Test-Outcome 'Only the guest paid 20 mk' {
        $before = ' Balance before ([\d.]+)'
        $after = ' Balance after ([\d.]+)'
        (Get-Evidence $h $before) -eq (Get-Evidence $h $after) -and
        [double](Get-Evidence $g $before) - [double](Get-Evidence $g $after) -eq 20
    }
    Test-Outcome 'Matching purchased bag ID' {
        $bag = ' Bags (shoppingbag\S+)'
        (Get-Evidence $h $bag) -ceq (Get-Evidence $g $bag)
    }
    Test-Outcome 'Corris part mounted and first bolt tightened three steps' {
        $bolt = ' Bolts (VIN\w+ \S+=3)\b'
        $part = Get-Evidence $h ' Mount montage de (VIN\w+)'
        $h -match " Fitted $part\b" -and $g -match " Fitted $part\b" -and
            $h -match " Bolts $part " -and (Get-Evidence $h $bolt) -ceq (Get-Evidence $g $bolt)
    }
    foreach ($vehicle in 'Trailer','Hydro') {
        Test-Outcome "$vehicle became available from a simulated paid result" {
            $pattern = "(?s)$vehicle paid=False root=False active=False registered=False.*$vehicle paid=True root=True active=True registered=True"
            if ($vehicle -eq 'Hydro') { $pattern += ' key=1' }
            $h -match $pattern -and $g -match $pattern
        }
    }
    Test-Outcome 'Tow rope attached across Sorbet and Gifu' {
        $hm -match 'notre corde SORBET.*HookRear <-> GIFU.*HookFront : joint SpringJoint' -and
        $gm -match 'corde de host SORBET.*HookRear <-> GIFU.*HookFront : joint ConfigurableJoint.*visible,'
    }
    Test-Outcome 'Tow rope removed without a dangling endpoint' {
        $clear = 'remorque t=[67]\d : aucune corde .*bouts sous crochet 0, cordes tenues vues 0'
        $hm -match 'remorque : retrait' -and $hm -match $clear -and $gm -match $clear
    }
    Test-Outcome 'Kekmet physical flatbed joint matched on both peers' {
        $joint = '(?s)Hitch29 False.*Hitch30 True base=True.*Hitch31 True base=True.*Hitch32 True base=True'
        $h -match $joint -and $g -match $joint
    }
    Test-Outcome 'Flatbed moved over 2 m and settled within 2 m on both peers' {
        $first = Get-Evidence $h " Hitch30 .*?bed=$xyz"
        $last = Get-Evidence $h " Hitch32 .*?bed=$xyz"
        $remote = Get-Evidence $g " Hitch32 .*?bed=$xyz"
        (Measure-Separation $first $last) -ge 2 -and (Measure-Separation $last $remote) -lt 2
    }
    Test-Outcome 'Loose spanner set travelled on the flatbed and settled on both peers' {
        # Stage 30 precedes loading. Compare the in-motion sample to the final
        # one so the test cannot pass just by placing the tool on the bed.
        $first = Get-Evidence $h " Loose31 $xyz"
        $moving = Get-Evidence $g " Loose31 $xyz"
        $last = Get-Evidence $h " Loose32 $xyz"
        $remote = Get-Evidence $g " Loose32 $xyz"
        $bed = Get-Evidence $h " Hitch32 .*?bed=$xyz"
        $key = ' Loose32 .*item=([^\r\n]+spanner set[^\r\n]*)'
        (Get-Evidence $h $key) -ceq (Get-Evidence $g $key) -and
            (Measure-Separation $first $moving) -lt 1 -and
            (Measure-Separation $first $last) -ge 2 -and (Measure-Separation $last $remote) -lt 1 -and
            (Measure-Separation $bed $last) -lt 3
    }
    $results | ConvertTo-Json | Set-Content -LiteralPath "$Directory\gameplay.json" -Encoding UTF8
    $failed = @($results | Where-Object { !$_.Passed }).Count
    Write-Host "$($results.Count - $failed)/$($results.Count) gameplay checks passed. See $Directory\gameplay.json"
    if ($failed) { throw "$failed gameplay checks failed." }
}

if ($Analyze) {
    $context.Directory = (Resolve-Path -LiteralPath $Analyze).ProviderPath
} else {
    & "$PSScriptRoot\Session.ps1" -Plugin $Plugin -Game $Game -Gameplay -TimeoutSeconds $TimeoutSeconds
}
Test-GameplayResults $context.Directory
