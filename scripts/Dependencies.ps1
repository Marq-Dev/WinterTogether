[CmdletBinding()]
param([switch]$Full)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tools = Join-Path $root '.tools'
[void][IO.Directory]::CreateDirectory($tools)
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
function Expand-Dependency([string] $Name, [string] $Destination) {
    $dir = Join-Path $tools $Destination
    $archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $tools $Name))
    try {
        foreach ($entry in $archive.Entries) {
            $path = [IO.Path]::GetFullPath((Join-Path $dir $entry.FullName))
            if (!$path.StartsWith($dir + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Invalid archive path $path" }
            if (!$entry.Name) { continue }
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $true)
        }
    } finally { $archive.Dispose() }
}
foreach ($line in Get-Content -LiteralPath (Join-Path $root 'dependencies.txt')) {
    $name, $hash, $url = $line.Split('|')
    if (!$Full -and $name -ne 'MSCLoader.zip') { continue }
    $path = Join-Path $tools $name
    if (!(Test-Path -LiteralPath $path)) { Invoke-WebRequest -Uri $url -OutFile $path -UseBasicParsing }
    if ((Get-FileHash -LiteralPath $path).Hash -ne $hash) { throw "SHA-256 mismatch for $path" }
    if ($name -eq 'MSCLoader.zip') {
        Expand-Dependency $name 'msc'
        Expand-Dependency 'msc/main_mwc.pack' 'msc/game'
        Expand-Dependency 'msc/game/Managed.zip' 'msc/managed'
        Expand-Dependency 'msc/main_ref.pack' 'msc/managed'
        Expand-Dependency 'msc/core64.pack' 'msc/core'
        Expand-Dependency 'msc/game/Mods.zip' 'msc/mods'
    } elseif ($name.EndsWith('.lanceur')) { Expand-Dependency $name 'launcher' }
    else { Expand-Dependency $name 'MWC' }
}
