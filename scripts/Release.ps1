param([string]$Version, [string]$Feed, [string]$Compiler, [string[]]$Common)
$ErrorActionPreference = 'Stop'
if ($Feed -and $Feed -notmatch '^https://') { throw 'A published release feed must use HTTPS.' }
# The publisher key stays local, encrypted for this Windows account. Only the
# public key goes into distributed binaries. Preserve this file between builds.
Add-Type -AssemblyName System.Security
$keyPath = Join-Path $PWD '.local\publisher.key'
$options = New-Object Security.Cryptography.CspParameters
$options.Flags = [Security.Cryptography.CspProviderFlags]::CreateEphemeralKey
$rsa = New-Object Security.Cryptography.RSACryptoServiceProvider(3072, $options)
try {
    $rsa.PersistKeyInCsp = $false
    if (Test-Path -LiteralPath $keyPath) {
        $bytes = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyPath), $null, 'CurrentUser')
        $rsa.ImportCspBlob($bytes)
    } else {
        $bytes = [Security.Cryptography.ProtectedData]::Protect($rsa.ExportCspBlob($true), $null, 'CurrentUser')
        [IO.File]::WriteAllBytes($keyPath, $bytes)
    }
    [IO.File]::WriteAllText((Join-Path $PWD 'artifacts\public.xml'), $rsa.ToXmlString($false))
    [IO.File]::WriteAllText((Join-Path $PWD 'artifacts\feed.txt'), $Feed)
    $ref = @('/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.IO.Compression.dll','/r:Microsoft.CSharp.dll')
    $assets = @('/resource:dist\WinterTogether.dll,plugin','/resource:artifacts\public.xml,public-key','/resource:artifacts\feed.txt,feed','/resource:dependencies.txt,dependencies')
    & .\scripts\Icon.ps1 -Output (Join-Path $PWD 'artifacts\WinterTogether.ico')
    & $Compiler @Common /target:winexe /platform:x64 @ref @assets /win32icon:artifacts\WinterTogether.ico /out:dist\WinterTogether.exe artifacts\Version.cs src\Loader\*.cs
    if ($LASTEXITCODE) { throw 'Loader build failed' }
    $updates = Join-Path $PWD 'dist\updates'
    [void][IO.Directory]::CreateDirectory($updates)
    $release = Join-Path $updates "WinterTogether-$Version.exe"
    Copy-Item -LiteralPath dist\WinterTogether.exe -Destination $release -Force
    $hash = (Get-FileHash -LiteralPath $release).Hash.ToLowerInvariant()
    $nl = [char]10
    $payload = "WT1$nl$Version$nl$hash$nl"
    $signature = $rsa.SignData([Text.Encoding]::ASCII.GetBytes($payload), 'SHA256')
    [IO.File]::WriteAllText((Join-Path $updates 'latest.txt'), $payload + [Convert]::ToBase64String($signature) + $nl)
    Write-Host "Built dist\WinterTogether.exe and signed update $Version ($hash)"
} finally { $rsa.Dispose() }
