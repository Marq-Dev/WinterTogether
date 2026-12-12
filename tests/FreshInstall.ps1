# Exercise the packaged installer in a disposable directory, without launching
# the lobby, changing the desktop shortcut, or using a real save profile.
[CmdletBinding()]
param([string] $Game)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
& "$PSScriptRoot\Release.ps1" -Local
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$repo\dist\WinterTogether.exe"))
$type = $assembly.GetType('WinterTogether.Setup.Install', $true)
$flags = [Reflection.BindingFlags]'NonPublic,Instance,Static'
function Invoke-InstallerStep([string] $Method, [object[]] $Values = @()) {
    $type.GetMethod($Method, $flags).Invoke($setup, $Values)
}
$token = [guid]::NewGuid().ToString('N')
$root = [IO.Path]::GetFullPath("$repo\.tools\fresh-$token")
if (Test-Path -LiteralPath $root) { throw 'Temporary root already exists.' }
[void][IO.Directory]::CreateDirectory($root)
try {
    $status = [Action[int,string]]{param($n,$line) Write-Host "$n% $line"}
    $setup = $type.GetConstructors([Reflection.BindingFlags]'NonPublic,Instance')[0]
    $setup = $setup.Invoke(@($root, $status))
    $feed = [Text.Encoding]::UTF8.GetString([byte[]](Invoke-InstallerStep 'Resource' @('feed')))
    if ($feed -cne 'https://github.com/Marq-Dev/WinterTogether/releases/latest/download') { throw 'Unexpected packaged feed.' }
    if (!$Game) { $Game = Invoke-InstallerStep 'Locate' }
    Invoke-InstallerStep 'Detect' @($Game)
    Invoke-InstallerStep 'CopyGame' @($Game)
    Invoke-InstallerStep 'Dependencies'
    Invoke-InstallerStep 'Configure'
    $lobby = "$root\MWCoop"
    $profile = "$lobby\MWC\MWCoop\profils\partie-1"
    $plugin = "$lobby\mods-coop-mwc\WinterTogether.dll"
    if ((Get-FileHash -LiteralPath $plugin).Hash -ne (Get-FileHash -LiteralPath "$repo\dist\WinterTogether.dll").Hash) { throw 'Embedded plugin mismatch.' }
    if ((Get-Content -LiteralPath "$profile\nom.txt" -Raw) -ne 'Winter Together') { throw 'Unexpected save slot.' }
    if ((Invoke-InstallerStep 'LaunchInfo').EnvironmentVariables['LOCALAPPDATA'] -ne $root) { throw 'Incorrect lobby home.' }
    Write-Host 'Verified packaged feed, private game, native dependencies, co-op profile and plugin.'
    $save = "$profile\LocalLow\Amistech\My Winter Car\test.txt"
    [IO.File]::WriteAllText($save, $token)
    $dependency = "$lobby\mscloader-mwcoop\Managed\0Harmony.dll"
    $before = (Get-FileHash -LiteralPath $dependency).Hash
    Remove-Item -LiteralPath $dependency
    [IO.File]::WriteAllText($plugin, 'test damaged plugin')
    Invoke-InstallerStep 'Dependencies'
    Invoke-InstallerStep 'Configure'
    if ((Get-FileHash -LiteralPath $dependency).Hash -ne $before) { throw 'Missing dependency not repaired.' }
    if ((Get-FileHash -LiteralPath $plugin).Hash -ne (Get-FileHash -LiteralPath "$repo\dist\WinterTogether.dll").Hash) { throw 'Damaged plugin not repaired.' }
    if ([IO.File]::ReadAllText($save) -ne $token) { throw 'Test save changed.' }
    Write-Host 'Verified missing dependency and damaged plugin repair with saved data intact.'
} finally {
    $actual = (Resolve-Path -LiteralPath $root).Path
    if ($actual -ne "$repo\.tools\fresh-$token" -or ((Get-Item -LiteralPath $actual).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected temporary directory.'
    }
    Remove-Item -LiteralPath $actual -Recurse -Force
}
