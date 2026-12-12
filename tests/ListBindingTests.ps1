[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$out = Join-Path ([IO.Path]::GetTempPath()) ("WinterTogether-ListTests-" + [guid]::NewGuid().ToString('N') + '.exe')
try {
    & $csc /nologo /target:exe "/out:$out" "$root\src\Sync\Catalog.cs" "$root\src\Sync\December.cs" `
        "$root\src\Sync\ListBinding.cs" "$PSScriptRoot\ListBindingTests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'List test compilation failed.' }
    & $out
    if ($LASTEXITCODE -ne 0) { throw 'List tests failed.' }
} finally {
    if (Test-Path -LiteralPath $out -PathType Leaf) { Remove-Item -LiteralPath $out }
}
