[CmdletBinding()]
param(
    [ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')][string] $Tag,
    [switch] $Local
)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    [void][IO.Directory]::CreateDirectory("$PWD\artifacts")
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $csc /nologo /warnaserror+ /codepage:65001 /out:artifacts\ReleaseTests.exe /r:System.IO.Compression.dll /resource:release\public.xml,public-key tests\ReleaseTests.cs src\Loader\Install.cs src\Loader\Updates.cs
    if ($LASTEXITCODE) { throw 'Release test build failed' }
    $source = 'https://github.com/Marq-Dev/WinterTogether/releases/latest/download'
    if ($Tag) { $source = "https://github.com/Marq-Dev/WinterTogether/releases/download/$Tag" }
    if ($Local) { $source = "$PWD\dist" }
    $attempts = if ($Local) { 1 } else { 4 }
    for ($i = 1; $i -le $attempts; $i++) {
        & .\artifacts\ReleaseTests.exe $source $Tag
        if (!$LASTEXITCODE) { return }
        if ($i -lt $attempts) { Start-Sleep -Seconds 5 }
    }
    throw 'Release validation failed'
} finally { Pop-Location }
