# Disposable Unity processes using the base mod's test profiles. Run from PowerShell
# after scripts/Dependencies.ps1 -Full. The guest connects to localhost only.
# The IP host listens on all interfaces. Use a trusted network.
[CmdletBinding(DefaultParameterSetName='Plugin')]
param(
    [Parameter(Mandatory, ParameterSetName='Plugin')] [string] $Plugin,
    [Parameter(ParameterSetName='Plugin')] [switch] $Probe,
    [Parameter(ParameterSetName='Plugin')] [switch] $Auction,
    [Parameter(ParameterSetName='Plugin')] [switch] $Gameplay,
    [Parameter(ParameterSetName='Plugin')] [switch] $Peers,
    [Parameter(Mandatory, ParameterSetName='Baseline')] [switch] $Baseline,
    [string] $Game = "${env:ProgramFiles(x86)}\Steam\steamapps\common\My Winter Car",
    [ValidateRange(30,600)] [int] $TimeoutSeconds = 180,
    [ValidateRange(0,120)] [int] $ObserveSeconds = 25
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$tools = Join-Path (Split-Path -Parent $PSScriptRoot) '.tools'
$launcher = Join-Path $tools 'launcher\MWCoop.exe'
$Game = (Resolve-Path -LiteralPath $Game).ProviderPath
if (!$Baseline) { $Plugin = (Resolve-Path -LiteralPath $Plugin).ProviderPath }
if ($Peers) {
    if ($Gameplay) { throw 'Use the gameplay and peer scenarios separately.' }
    $Probe = $true
    $Auction = $true
    if (!$PSBoundParameters.ContainsKey('TimeoutSeconds')) { $TimeoutSeconds = 360 }
}
if ($Auction -and !$Probe) { throw '-Auction requires -Probe.' }

function Assert-PhysicalTree([string] $Path) {
    $item = Get-Item -LiteralPath $Path -Force
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        ($item.PSIsContainer -and (Get-ChildItem -LiteralPath $Path -Attributes ReparsePoint -Recurse -Force | Select-Object -First 1))) {
        throw "Refusing to follow links in $Path"
    }
}
function Read-SessionLog([string] $Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        $file = [IO.File]::Open($Path, 'Open', 'Read', 'ReadWrite')
        try {
            $reader = [IO.StreamReader]::new($file)
            try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
        } finally { $file.Dispose() }
    }
    return ''
}
function Get-SaveInventory {
    $path = Join-Path $env:USERPROFILE 'AppData\LocalLow\Amistech\My Winter Car'
    if (Test-Path -LiteralPath $path) {
        Get-ChildItem -LiteralPath $path -File -Force | Sort-Object Name |
            ForEach-Object { "$($_.Name) $($_.LastWriteTimeUtc.Ticks) $((Get-FileHash -LiteralPath $_.FullName).Hash)" }
    }
}
function Start-IsolatedProcess($Instance, [string] $File, [string] $Arguments) {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $File
    $info.WorkingDirectory = $Instance.Dir
    $info.UseShellExecute = $false
    $info.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    $info.CreateNoWindow = $true
    $info.Arguments = $Arguments
    $info.EnvironmentVariables['USERPROFILE'] = $Instance.User
    $info.EnvironmentVariables['APPDATA'] = Join-Path $Instance.User 'AppData\Roaming'
    $info.EnvironmentVariables['LOCALAPPDATA'] = Join-Path $Instance.User 'AppData\Local'
    if ($Probe) { $info.EnvironmentVariables['WT_TEST_PROFILE'] = $Instance.Id }
    if ($Auction) { $info.EnvironmentVariables['WT_TEST_AUCTION'] = $Instance.Id }
    if ($Gameplay) { $info.EnvironmentVariables['WT_GAMEPLAY_PROFILE'] = $Instance.Id }
    if ($Peers) { $info.EnvironmentVariables['WT_TEST_PEERS'] = $Instance.Id }
    return [Diagnostics.Process]::Start($info)
}
function Build-ProgressProbe {
    $managed = Join-Path $Game 'mywintercar_Data\Managed'
    $refs = foreach ($lib in 'mscorlib','System','System.Core','UnityEngine','PlayMaker','Assembly-CSharp','Assembly-CSharp-firstpass','Assembly-UnityScript','Assembly-UnityScript-firstpass') {
        "/reference:$managed\$lib.dll"
    }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /noconfig /target:library /nostdlib+ /warnaserror+ @refs "/reference:$tools\msc\managed\MSCLoader.dll" "/out:$run\ProgressProbe.dll" "$PSScriptRoot\ProgressProbe.cs" "$PSScriptRoot\FieldProbe.cs"
    if ($LASTEXITCODE) { throw 'Progress probe compilation failed.' }
}
function Wait-Session([string] $Description, [scriptblock] $Check, [int] $Seconds = 45) {
    $until = [DateTime]::UtcNow.AddSeconds($Seconds)
    do {
        foreach ($running in $instances) {
            if ($running.Process -and $running.Process.HasExited) { throw "$($running.Role) exited during $Description." }
            if ($Peers -and (Read-SessionLog "$($running.Log)\FieldProbe.log") -match 'FAILED .+') { throw $Matches[0] }
        }
        if (& $Check) { return }
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $deadline -and [DateTime]::UtcNow -lt $until)
    throw "Timed out waiting for $Description."
}
function Start-SessionPlayer($Player) {
    $arguments = "-screen-fullscreen 0 -screen-width 640 -screen-height 360 -show-screen-selector 0 -mwcoop-profil $($Player.Id) -mwcoop-arriereplan"
    $Player.Isolated = $false
    $Player.Process = Start-IsolatedProcess $Player "$($Player.Dir)\mywintercar.exe" $arguments
    Wait-Session "$($Player.Role) profile verification" {
        $log = Read-SessionLog "$($Player.Log)\mwcoop.log"
        if ($log -notmatch 'sauvegardes : ([^\r\n]+)') { return $false }
        if ($Matches[1].Trim().Replace('/','\').TrimEnd('\') -ne $Player.Save) { throw 'Unity save profile isolation failed.' }
        $Player.Isolated = $true
        return $true
    } 30
    Write-Host "Verified $($Player.Role) save profile $($Player.Id)."
}
function Stop-SessionPlayer($Player) {
    if (!$Player.Process) { return }
    if (!$Player.Process.HasExited) {
        $Player.Process.Kill()
        if (!$Player.Process.WaitForExit(10000)) { throw "Unable to stop $($Player.Role)." }
    }
    $Player.Process.Dispose()
    $Player.Process = $null
}
function Archive-SessionPlayer($Player, [string] $Name) {
    $archive = Join-Path $run "$($Player.Role)\$Name"
    [void][IO.Directory]::CreateDirectory($archive)
    foreach ($src in $Player.Dir, $Player.Log) {
        if (!(Test-Path -LiteralPath $src -PathType Container)) { continue }
        Get-ChildItem -LiteralPath $src -File | Where-Object { $_.Name -match '\.log$|^(output_log|MSCLoader_Preloader)\.txt$' } |
            Copy-Item -Destination $archive
    }
}
function Join-SessionGuest($Guest, [switch] $Returning) {
    $hostLog = $instances[0].Log
    $offset = (Read-SessionLog "$hostLog\mwcoop.log").Length
    $pluginOffset = (Read-SessionLog "$hostLog\WinterTogether.log").Length
    Start-SessionPlayer $Guest
    Wait-Session "$($Guest.Role) host save and gameplay" {
        $c = Read-SessionLog "$($Guest.Log)\mwcoop.log"
        if ($c -notmatch "accepte par l'hote, numero (\d+)") { return $false }
        $Guest.Peer = [int]$Matches[1]
        $h = Read-SessionLog "$hostLog\mwcoop.log"
        return ($h.Substring($offset) -match "sauvegarde envoyee a #$($Guest.Peer) 127\.0\.0\.1:" -and
            $c -match "sauvegarde de l'hote ecrite" -and $c -match 'niveau charge : \d+ GAME' -and $h -match 'niveau charge : \d+ GAME')
    } $TimeoutSeconds
    if ($Probe) {
        Wait-Session "$($Guest.Role) initial snapshot" {
            $hostEvents = (Read-SessionLog "$hostLog\WinterTogether.log").Substring($pluginOffset)
            return (($Returning -or $hostEvents -match "Snapshot acknowledged by #$($Guest.Peer)\b") -and
                (Read-SessionLog "$($Guest.Log)\WinterTogether.log") -match 'Snapshot received from host, matched [1-9]' -and
                (Read-SessionLog "$($Guest.Log)\ProgressProbe.log") -match 'Initial \d+' -and
                (Read-SessionLog "$hostLog\ProgressProbe.log") -match 'Initial \d+')
        }
        if ($Returning) {
            # The host still has both initialized lists. The fresh guest must
            # withhold its acknowledgment until it also binds all 22 slots.
            $events = Read-SessionLog "$($Guest.Log)\WinterTogether.log"
            if ($events -notmatch 'Snapshot received from host, matched (\d+)/(\d+) fields' -or
                [int]$Matches[2] - [int]$Matches[1] -ne 22) { throw 'Expected 22 dormant auction slots on rejoin.' }
            $received = [DateTime]::UtcNow
            Wait-Session 'partial acknowledgment check' {
                if ((Read-SessionLog "$hostLog\WinterTogether.log").Substring($pluginOffset) -match "Snapshot acknowledged by #$($Guest.Peer)\b") {
                    throw 'The returning guest acknowledged an incomplete snapshot.'
                }
                return ([DateTime]::UtcNow - $received).TotalSeconds -ge 2
            } 5
            Write-Host "Guest #$($Guest.Peer) withheld acknowledgment while 22 auction fields were unavailable."
        }
    }
    Write-Host "$($Guest.Role) #$($Guest.Peer) entered GAME after host save transfer."
    foreach ($file in 'carparts.txt','items2.txt','meshsave.txt') {
        $source = (Get-FileHash -LiteralPath (Join-Path $instances[0].Save $file)).Hash
        if ($source -ne (Get-FileHash -LiteralPath (Join-Path $Guest.Save $file)).Hash) {
            throw "Different host and $($Guest.Role) $file"
        }
    }
    Write-Host 'Verified matching vehicle parts, items and mesh files.'
}
function Invoke-ProgressProbe {
    $hostLog = $instances[0].Log
    $guests = @($instances | Where-Object Role -ne host)
    $markers = @{}
    foreach ($g in $guests) { $markers[$g.Role] = (Read-SessionLog "$($g.Log)\ProgressProbe.log").Length }
    [IO.File]::WriteAllText("$hostLog\probe.begin", '')
    $pattern = 'Changed (\d+ (?:True|False)) (\d+ (?:True|False))'
    Wait-Session 'host change to inactive fields' { (Read-SessionLog "$hostLog\ProgressProbe.log") -match $pattern } 10
    $change = [regex]::Match((Read-SessionLog "$hostLog\ProgressProbe.log"), $pattern)
    $old = $change.Groups[1].Value
    $new = $change.Groups[2].Value
    Wait-Session 'all guests observing host change' {
        foreach ($g in $guests) {
            if ((Read-SessionLog "$($g.Log)\ProgressProbe.log").Substring($markers[$g.Role]) -notmatch "Observed $new\b") { return $false }
        }
        return $true
    } 10
    foreach ($g in $guests) { $markers[$g.Role] = (Read-SessionLog "$($g.Log)\ProgressProbe.log").Length }
    [IO.File]::WriteAllText("$hostLog\probe.restore", '')
    Wait-Session 'restored inactive fields' {
        if ((Read-SessionLog "$hostLog\ProgressProbe.log") -notmatch "Restored $old\b") { return $false }
        foreach ($g in $guests) {
            if ((Read-SessionLog "$($g.Log)\ProgressProbe.log").Substring($markers[$g.Role]) -notmatch "Observed $old\b") { return $false }
        }
        return $true
    } 10
    Write-Host "$($guests.Count) guest(s) observed Bidder1.Budget and Uncle Speak.Mother ($old) -> ($new) -> ($old)."
}
function Invoke-AuctionProbe($Participants) {
    $hostLog = $instances[0].Log
    $start = (Read-SessionLog "$hostLog\WinterTogether.log").Length
    foreach ($i in $Participants) { [IO.File]::WriteAllText("$($i.Log)\probe.auction", '') }
    Wait-Session 'auction list bindings and full snapshot acknowledgments' {
        $h = Read-SessionLog "$hostLog\WinterTogether.log"
        if ($h -notmatch 'Bound (\d+)/\1 fields') { return $false }
        $count = $Matches[1]
        foreach ($guest in $Participants) {
            if ($guest.Role -eq 'host') { continue }
            $id = $guest.Peer
            $events = Read-SessionLog "$($guest.Log)\WinterTogether.log"
            if ($h.Substring($start) -notmatch "(?s)Snapshot sent to #$id with $count fields.*Snapshot acknowledged by #$id\b" -or
                $events -notmatch "Bound $count/$count fields" -or
                $events -notmatch "Snapshot received from host, matched $count/$count fields") { return $false }
            if ($Peers -and (Read-SessionLog "$($guest.Log)\FieldProbe.log") -notmatch "Snapshot verified $count/$count native fields") { return $false }
        }
        return $true
    } 32
    foreach ($i in $Participants) { [IO.File]::WriteAllText("$($i.Log)\probe.close", '') }
    Wait-Session 'closing test auction' {
        foreach ($i in $Participants) {
            if ((Read-SessionLog "$($i.Log)\ProgressProbe.log") -notmatch 'Closed AuctionDB') { return $false }
        }
        return $true
    } 5
    Write-Host 'Verified all catalog fields and acknowledgments. Reverted test list activation.'
}
function Invoke-DriftProbe($Guest) {
    $hostEvents = "$($instances[0].Log)\WinterTogether.log"
    $offset = (Read-SessionLog $hostEvents).Length
    $id = $Guest.Peer
    [IO.File]::WriteAllText("$($Guest.Log)\probe.resync", '')
    Wait-Session "resync and fresh acknowledgment from #$id" {
        return ((Read-SessionLog "$($Guest.Log)\FieldProbe.log") -match 'Resync restored 71 local fields' -and
            (Read-SessionLog $hostEvents).Substring($offset) -match "(?s)Snapshot sent to #$id with \d+ fields.*Snapshot acknowledged by #$id\b")
    } 15
    Write-Host "Guest #$id restored 71 deliberately changed inactive fields via resync."
}
function Invoke-PeerProbe {
    $late = $instances[2]
    $hostLog = $instances[0].Log
    Wait-Session 'two subscribed guests' { (Read-SessionLog "$hostLog\FieldProbe.log") -match 'Subscribed guests 2' }
    Invoke-DriftProbe $late
    $offset = (Read-SessionLog "$hostLog\FieldProbe.log").Length
    Stop-SessionPlayer $late
    Archive-SessionPlayer $late 'first-visit'
    Write-Host "Dropped #$($late.Peer). Waiting for the host to retire its subscription."
    Wait-Session 'dropped guest leaving host session' {
        return ((Read-SessionLog "$hostLog\mwcoop.log") -match 'late est parti \(' -and
            (Read-SessionLog "$hostLog\FieldProbe.log").Substring($offset) -match 'Subscribed guests 1')
    } 160 # Base mod permits 120 seconds of silence after a save transfer plus a 15 second timeout.
    Invoke-DriftProbe $instances[1]
    # Reuse exactly the same disposable profile. Do not carry the previous
    # connection's probe markers, logs or success messages into this attempt.
    Assert-PhysicalTree $late.Dir
    Get-ChildItem -LiteralPath $late.Log -File | Where-Object { $_.Name -match '\.log$|^probe\.' } |
        ForEach-Object { Remove-Item -LiteralPath $_.FullName }
    $offset = (Read-SessionLog "$hostLog\FieldProbe.log").Length
    Join-SessionGuest $late -Returning
    Wait-Session 'second guest subscription after reconnect' {
        (Read-SessionLog "$hostLog\FieldProbe.log").Substring($offset) -match 'Subscribed guests 2'
    }
    Invoke-AuctionProbe @($late)
    Invoke-DriftProbe $late
    Write-Host 'Verified late join, ungraceful exit, recovery on the remaining guest and rejoin with the same profile.'
}
function New-SessionPlayer([string] $Role) {
    $id = "WT$token$Role"
    # MSCLoader identifies MWC by the case-sensitive game directory segment.
    $d = Join-Path $run "$Role\My Winter Car"
    $p = Join-Path $d "MWCoop\profils\$id"
    $reg = "HKCU:\Software\MWCoop-Profils\$id"
    if (Test-Path -LiteralPath $reg) { throw 'Test profile already exists.' }
    $obj = [pscustomobject]@{
        Dir=$d; Role=$Role; Id=$id; User=(Join-Path $d 'user'); Registry=$reg
        Save=(Join-Path $p 'LocalLow\Amistech\My Winter Car'); Log=(Join-Path $p 'logs')
        Process=$null; Isolated=$false; Peer=0
    }
    [void][IO.Directory]::CreateDirectory($d)
    $instances.Add($obj)
    foreach ($name in 'mywintercar.exe','steam_api64.dll','changelog.txt','mywintercar_Data','Extra','Images','CD1','CD2','CD3','Radio') {
        $src = Join-Path $Game $name
        if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination $d -Recurse }
    }
    Copy-Item -LiteralPath "$tools\MWC\MWCoop" -Destination $d -Recurse
    Copy-Item -LiteralPath "$tools\msc\mods" -Destination "$d\Mods" -Recurse
    $settings = "$d\Mods\Config\Mod Settings\MSCLoader_Settings"
    foreach ($path in $obj.Save,$obj.Log,"$d\Mods\References",$settings,"$d\user\AppData\Roaming","$d\user\AppData\Local") {
        [void][IO.Directory]::CreateDirectory($path)
    }
    # Keep the loader from checking mod updates on each isolated first run.
    $opts = @(
        @{ ID='MSCLoader_checkOnLaunch'; Value=$false }
        @{ ID='MSCLoader_checkEveryDay'; Value=$false }
        @{ ID='MSCLoader_checkEveryWeek'; Value=$true }
        @{ ID='MSCLoader_forbidExternal'; Value=$true }
    )
    @{isDisabled=$false; settings=$opts} | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath "$settings\settings.json" -Encoding Ascii
    [IO.File]::WriteAllText("$settings\lastCheck", (Get-Date).ToString())
    if (!$Baseline) { Copy-Item -LiteralPath "$run\WinterTogether.dll" -Destination "$d\Mods" }
    if ($Probe) { Copy-Item -LiteralPath "$run\ProgressProbe.dll" -Destination "$d\Mods" }
    if ($Gameplay) { Copy-Item -LiteralPath "$run\GameplayProbe.dll" -Destination "$d\Mods" }
    Copy-Item -LiteralPath "$tools\msc\core\winhttp.dll" -Destination $d
    # The loader's UI reads file versions in Managed even with a search override.
    Get-ChildItem -LiteralPath "$tools\msc\managed" -Filter '*.dll' -File |
        Copy-Item -Destination "$d\mywintercar_Data\Managed" -Force
    Copy-Item -LiteralPath "$tools\msc\managed" -Destination "$d\Loader" -Recurse
    [IO.File]::WriteAllText("$d\steam_appid.txt", '4164420')
    $config = @"
[General]
enabled=true
target_assembly=Loader\MSCLoader.Preloader.dll
redirect_output_log=true
ignore_disable_switch=true
[UnityMono]
dll_search_path_override=$d\Loader
[MSCLoader]
mods=GF
skipIntro=false
skipConfigScreen=true
"@
    [IO.File]::WriteAllText("$d\doorstop_config.ini", $config)
    # Use NouvellePartie instead of Partie=nouvelle. Only the former checks the
    # actual Unity save path for the isolated profile before requesting a new game.
    @"
[Coop]
Pseudo=$Role
Mode=$(if ($Role -eq 'host') { 'host' } else { 'client' })
Reseau=ip
Adresse=127.0.0.1
Port=$port
[Test]
Profil=$id
PasserIntro=1
NouvellePartie=$(if ($Role -eq 'host') { 1 } else { 0 })
ArrierePlan=1
Muet=1
FenetreX=-20000
FenetreY=-20000
"@ | Set-Content -LiteralPath "$d\MWCoop\mwcoop.ini" -Encoding Ascii
    if (Test-Path -LiteralPath "$d\MWCoop\lancement.ini") { throw 'Unexpected launch override in base mod.' }
    $setup = Start-IsolatedProcess $obj $launcher "/chargeur `"$d`" `"$d\prepare.log`""
    try {
        if (!$setup.WaitForExit(20000)) { $setup.Kill(); throw 'Multiplayer loader setup timed out.' }
        if ($setup.ExitCode -ne 0 -or (Get-Item -LiteralPath "$d\version.dll").VersionInfo.InternalName -ne 'MWCoopLoader') {
            throw 'Missing multiplayer loader. The game was not started.'
        }
    } finally { $setup.Dispose() }
}

foreach ($other in Get-Process -Name mywintercar,MWCoop -ErrorAction SilentlyContinue) {
    if ($other.HasExited -or $other.Path -eq $launcher) { continue }
    if ($other.Path -notmatch ('^' + [regex]::Escape($tools) + '\\(gameplay|session)\\[0-9a-f]{10}\\(host|client|late)\\My Winter Car\\mywintercar\.exe$')) {
        throw 'Close the game and base launcher before testing.'
    }
}
foreach ($path in $Game,"$tools\MWC\MWCoop","$tools\msc",$launcher) { Assert-PhysicalTree $path }
if (!(Test-Path -LiteralPath "$Game\mywintercar_Data\Managed\Assembly-CSharp.dll") -or !(Test-Path -LiteralPath "$Game\mywintercar.exe")) {
    throw 'My Winter Car game files were not found.'
}
$root = Join-Path $tools $(if ($Gameplay) { 'gameplay' } else { 'session' })
[void][IO.Directory]::CreateDirectory($root)
foreach ($path in $tools,$root) {
    if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Refusing to follow a link in $path"
    }
}
$token = [Guid]::NewGuid().ToString('N').Substring(0,10)
$run = Join-Path $root $token
if (Test-Path -LiteralPath $run) { throw 'Test workspace already exists.' }
[void][IO.Directory]::CreateDirectory($run)
$udp = New-Object Net.Sockets.UdpClient(0)
try { $port = $udp.Client.LocalEndPoint.Port } finally { $udp.Dispose() }
$before = @(Get-SaveInventory)
$instances = [Collections.Generic.List[object]]::new()
Write-Host "Temporary test session on UDP $port. Logs in $run"
try {
    if (!$Baseline) {
        Copy-Item -LiteralPath $Plugin -Destination "$run\WinterTogether.dll"
        $digest = (Get-FileHash -LiteralPath "$run\WinterTogether.dll").Hash
        Write-Host "Winter Together SHA-256 $digest"
        [IO.File]::WriteAllText("$run\plugin.sha256", $digest)
    }
    if ($Probe) { Build-ProgressProbe }
    if ($Gameplay) { Build-GameplayProbe }
    foreach ($role in 'host','client') { New-SessionPlayer $role }
    if ($Peers) { New-SessionPlayer 'late' }
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    Start-SessionPlayer $instances[0]
    Join-SessionGuest $instances[1]
    if ($Peers) { Join-SessionGuest $instances[2] }
    $ready = [DateTime]::UtcNow
    if ($Probe) { Invoke-ProgressProbe }
    if ($Auction) { Invoke-AuctionProbe $instances }
    if ($Gameplay) { Invoke-GameplayProbe }
    if ($Peers) {
        Invoke-PeerProbe
        $ready = [DateTime]::UtcNow
    }
    Wait-Session 'observation interval' { ([DateTime]::UtcNow - $ready).TotalSeconds -ge $ObserveSeconds } ($ObserveSeconds + 2)
    foreach ($i in $instances) {
        if (!(Test-Path -LiteralPath "$($i.Save)\savefile.txt")) { throw "Missing $($i.Role) save." }
        $preloader = Read-SessionLog "$($i.Dir)\MSCLoader_Preloader.txt"
        if ($preloader -notmatch 'Game: My Winter Car' -or $preloader -match 'PRELOADER CRASH') { throw "Preloader failed for $($i.Role)." }
        if (!$Baseline) {
            $events = Read-SessionLog "$($i.Log)\WinterTogether.log"
            if (!$events) { throw "Plugin did not log on $($i.Role)." }
            Write-Host $events.Trim()
            if ($events -match 'Disabled after error|Ignored invalid packet') { throw "Plugin error on $($i.Role)." }
            if ($i.Role -eq 'host') {
                foreach ($guest in $instances | Where-Object Role -ne host) {
                    if ($events -notmatch "Snapshot acknowledged by #$($guest.Peer)\b") { throw "Missing acknowledgment from $($guest.Role)." }
                }
            } elseif ($events -notmatch 'Snapshot received from host, matched [1-9]\d*/[1-9]\d* fields') { throw "No fields applied on $($i.Role)." }
        }
    }
} finally {
    foreach ($i in $instances) { Stop-SessionPlayer $i }
    if (!$Baseline -and (Test-Path -LiteralPath "$run\WinterTogether.dll")) { Remove-Item -LiteralPath "$run\WinterTogether.dll" }
    if ($Probe -and (Test-Path -LiteralPath "$run\ProgressProbe.dll")) { Remove-Item -LiteralPath "$run\ProgressProbe.dll" }
    if ($Gameplay -and (Test-Path -LiteralPath "$run\GameplayProbe.dll")) { Remove-Item -LiteralPath "$run\GameplayProbe.dll" }
    foreach ($i in $instances) {
        if ($i.Registry -eq "HKCU:\Software\MWCoop-Profils\WT$token$($i.Role)" -and (Test-Path -LiteralPath $i.Registry)) {
            Remove-Item -LiteralPath $i.Registry -Recurse -Force
        }
    }
    if (($before -join "`n") -cne (@(Get-SaveInventory) -join "`n")) { throw 'Vanilla save files changed during the test.' }
    Write-Host 'Verified original save files unchanged.'
    # Keep diagnostics, never a second install or a redistributable game tree.
    foreach ($i in $instances) {
        Archive-SessionPlayer $i 'diagnostics'
        Assert-PhysicalTree $i.Dir
        $physical = (Resolve-Path -LiteralPath $i.Dir).ProviderPath
        if ($physical -eq "$root\$token\$($i.Role)\My Winter Car") {
            Remove-Item -LiteralPath $physical -Recurse -Force
        }
    }
}
& "$PSScriptRoot\Diagnostics.ps1" -Run $run -Baseline:$Baseline
