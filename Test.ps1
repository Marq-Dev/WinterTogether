[CmdletBinding()]
param([switch]$Portable)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    [void][IO.Directory]::CreateDirectory((Join-Path $PWD 'artifacts'))
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $csc /nologo /warnaserror+ /codepage:65001 /out:artifacts\ProtocolTests.exe tests\ProtocolTests.cs tests\StressTests.cs src\Sync\Catalog.cs src\Sync\Story.cs src\Sync\December.cs src\Sync\Wire.cs src\Sync\Session.cs
    if ($LASTEXITCODE) { throw 'Protocol test build failed' }
    & .\artifacts\ProtocolTests.exe
    if ($LASTEXITCODE) { throw 'Protocol tests failed' }
    & .\tests\ListBindingTests.ps1
    $folder = "$PWD\dist\updates"
    $public = "$PWD\artifacts\public.xml"
    $mode = 'Steam'
    if ($Portable) {
        $mode = 'Portable'
        $folder = "$PWD\artifacts\fixture"
        $public = "$folder\public.xml"
        [void][IO.Directory]::CreateDirectory($folder)
        # Independent signing fixture. No repository secrets or game files needed.
        $rsa = [Security.Cryptography.RSACryptoServiceProvider]::new(2048)
        try {
            $rsa.PersistKeyInCsp = $false
            [IO.File]::WriteAllText($public, $rsa.ToXmlString($false))
            $binary = "$folder\WinterTogether-1.2.3.exe"
            [IO.File]::WriteAllText($binary, 'test payload')
            $hash = (Get-FileHash -LiteralPath $binary).Hash.ToLowerInvariant()
            $nl = [char]10
            $payload = "WT1$nl" + "1.2.3$nl$hash$nl"
            $signature = $rsa.SignData([Text.Encoding]::ASCII.GetBytes($payload), 'SHA256')
            [IO.File]::WriteAllText("$folder\latest.txt", $payload + [Convert]::ToBase64String($signature) + $nl)
        } finally { $rsa.Dispose() }
    } elseif (!(Test-Path -LiteralPath "$folder\latest.txt")) { throw 'Build the release first with .\Build.ps1.' }
    [IO.File]::WriteAllText("$PWD\artifacts\test-feed.txt", 'https://github.com/Marq-Dev/WinterTogether/releases/latest/download')
    & $csc /nologo /warnaserror+ /codepage:65001 /out:artifacts\LoaderTests.exe /main:LoaderTests /r:System.IO.Compression.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll "/resource:$public,public-key" /resource:artifacts\test-feed.txt,feed tests\LoaderTests.cs src\Loader\*.cs
    if ($LASTEXITCODE) { throw 'Loader test build failed' }
    & .\artifacts\LoaderTests.exe $folder $mode
    if ($LASTEXITCODE) { throw 'Loader tests failed' }
} finally { Pop-Location }
