[CmdletBinding()]
param(
    [string]$Game = "${env:ProgramFiles(x86)}\Steam\steamapps\common\My Winter Car",
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '0.2.0',
    [switch]$ModOnly,
    [string]$Feed = 'https://github.com/Marq-Dev/WinterTogether/releases/latest/download'
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $managed = Join-Path $Game 'mywintercar_Data\Managed'
    if (!(Test-Path -LiteralPath "$managed\PlayMaker.dll")) { throw 'Pass -Game with the path of your Steam My Winter Car folder.' }
    & .\scripts\Dependencies.ps1
    foreach ($dir in 'dist','artifacts','.local') { [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot $dir)) }
    $metadata = '[assembly:System.Reflection.AssemblyVersion("' + $Version + '.0")][assembly:System.Reflection.AssemblyProduct("Winter Together")]'
    $metadata | Set-Content -LiteralPath artifacts\Version.cs -Encoding Ascii
    $refs = foreach ($lib in 'mscorlib','System','System.Core','UnityEngine','PlayMaker','ES2','Assembly-CSharp','Assembly-CSharp-firstpass','Assembly-UnityScript','Assembly-UnityScript-firstpass') {
        "/reference:$managed\$lib.dll"
    }
    $common = @('/nologo','/noconfig','/optimize+','/warnaserror+','/utf8output','/codepage:65001')
    & $csc @common /target:library /nostdlib+ @refs /reference:.tools\msc\managed\MSCLoader.dll /reference:.tools\msc\managed\0Harmony.dll /out:dist\WinterTogether.dll artifacts\Version.cs src\Sync\*.cs
    if ($LASTEXITCODE) { throw 'Mod build failed' }
    Write-Host "Built WinterTogether.dll $Version"
    if ($ModOnly) { return }
    & .\scripts\Release.ps1 -Version $Version -Feed $Feed -Compiler $csc -Common $common
} finally { Pop-Location }
