[CmdletBinding()]
param([string]$Game = "${env:ProgramFiles(x86)}\Steam\steamapps\common\My Winter Car")
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$root = Join-Path $env:LOCALAPPDATA 'WinterTogether'
$coopHome = Join-Path $root 'MWCoop'
$ini = Get-Content -LiteralPath "$coopHome\mwcoop-lanceur.ini" -Raw
$version = (Get-Content -LiteralPath "$project\dist\updates\latest.txt")[1]
$copy = [regex]::Match($ini,'(?m)^Jeu=([^\r\n]+)').Groups[1].Value
if (!$copy.StartsWith("$root\Game\", [StringComparison]::OrdinalIgnoreCase)) { throw 'The multiplayer lobby is not targeting a private game copy.' }
if (Get-Process -Name mywintercar,MWCoop -ErrorAction SilentlyContinue) { throw 'Close the lobby and My Winter Car first.' }
$profile = [regex]::Match($ini, '(?m)^Sauvegarde=(partie-\d+)\r?$').Groups[1].Value
if (!$profile -or !(Test-Path -LiteralPath "$coopHome\MWC\MWCoop\profils\$profile")) { throw 'Co-op profile missing.' }
$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut([IO.Path]::Combine([Environment]::GetFolderPath('DesktopDirectory'),'Winter Together.lnk'))
if ($shortcut.TargetPath -ne "$root\WinterTogether-$version.exe") { throw 'Unexpected shortcut target.' }
if ((Get-FileHash -LiteralPath $shortcut.TargetPath).Hash -ne (Get-FileHash -LiteralPath "$project\dist\WinterTogether.exe").Hash) { throw 'Installer does not match the local build.' }
$before = @(Get-ChildItem -LiteralPath $Game -Recurse -File | Get-FileHash)
# Ask the installed lobby executable to prepare its own mirror, without opening a lobby.
$info = [Diagnostics.ProcessStartInfo]::new("$coopHome\MWCoop.exe")
$info.WorkingDirectory = $coopHome
$info.WindowStyle = 'Hidden'
$info.Arguments = '/mscl mwcoop "' + $copy + '" "' + "$root\verify.log" + '"'
$info.UseShellExecute = $false
$info.EnvironmentVariables['LOCALAPPDATA'] = $root
$p = [Diagnostics.Process]::Start($info)
try {
    if (!$p.WaitForExit(20000)) { $p.Kill(); throw 'Lobby verification timed out.' }
    if ($p.ExitCode -ne 0) { throw "Lobby validation failed. See $root\verify.log" }
} finally { $p.Dispose() }
$mirror = "$coopHome\jeu-mscloader\My Winter Car"
foreach ($sub in 'Mods','MWCoop','mywintercar_Data') {
    $link = Get-Item -LiteralPath "$mirror\$sub" -Force
    if (!$link.Target -or !([string]$link.Target).StartsWith("$root\", [StringComparison]::OrdinalIgnoreCase)) { throw "Unexpected game link $sub" }
}
if ((Get-FileHash -LiteralPath "$mirror\Mods\WinterTogether.dll").Hash -ne (Get-FileHash -LiteralPath "$project\dist\WinterTogether.dll").Hash) {
    throw 'The active mod differs from the build.'
}
foreach ($file in Get-ChildItem -LiteralPath "$coopHome\mscloader-mwcoop\Managed" -Filter *.dll) {
    $loaded = "$mirror\mywintercar_Data\Managed\$($file.Name)"
    if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $loaded).Hash) { throw "Incorrect dependency $loaded" }
}
$after = @(Get-ChildItem -LiteralPath $Game -Recurse -File | Get-FileHash)
if (Compare-Object $before $after -Property Path,Hash) { throw 'Steam files changed during verification.' }
Write-Host "Verified $version shortcut, isolated save, multiplayer launch copy and plugin, loader DLLs and $($after.Count) untouched Steam files."
