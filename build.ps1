#requires -Version 5.1
<#
    Builds the Remote File Manager server and agent.
    Usage:
        powershell -ExecutionPolicy Bypass -File .\build.ps1
        powershell -ExecutionPolicy Bypass -File .\build.ps1 -RegenerateSecrets
#>
param(
    [switch]$RegenerateSecrets,
    [switch]$SkipPackage
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$dist = Join-Path $root 'dist'

function Get-SourceFiles([string]$folder) {
    return @(Get-ChildItem -LiteralPath (Join-Path $src $folder) -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
}

function New-RandomHex([int]$byteCount) {
    $bytes = New-Object byte[] $byteCount
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return (-join ($bytes | ForEach-Object { $_.ToString('x2') }))
}

$csc = @(
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe',
    'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $csc) { throw 'The .NET Framework C# compiler (csc.exe) was not found.' }

New-Item -ItemType Directory -Force -Path $dist | Out-Null

$sharedFiles = Get-SourceFiles 'Shared'
$agentFiles = @($sharedFiles) + (Get-SourceFiles 'Agent')
$serverFiles = @($sharedFiles) + (Get-SourceFiles 'Server')

$manifest = Join-Path $src 'app.manifest'
$commonCsc = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', '/warn:4')
if (Test-Path -LiteralPath $manifest) { $commonCsc += "/win32manifest:$manifest" }

# Optional: Windows 10+ built-in PDF renderer (Windows.Data.Pdf) for the in-memory
# preview dialog. When the Windows SDK WinRT metadata is not available at build
# time the server still compiles and PDF preview shows a clear unsupported message.
$pdfDefine = @()
$pdfRefs = @()
$winRuntimeDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $winRuntimeDir 'System.Runtime.WindowsRuntime.dll'))) {
    $winRuntimeDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$winRuntime = Join-Path $winRuntimeDir 'System.Runtime.dll'
$winRuntimeWindows = Join-Path $winRuntimeDir 'System.Runtime.WindowsRuntime.dll'
$winmd = $null
$kitRoots = @(${env:ProgramFiles(x86)}, $env:ProgramFiles) |
    Where-Object { $_ } |
    ForEach-Object { Join-Path $_ 'Windows Kits\10\UnionMetadata' } |
    Where-Object { Test-Path -LiteralPath $_ }
foreach ($kitRoot in $kitRoots) {
    $candidate = Get-ChildItem -LiteralPath $kitRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^\d+\.' } |
        Sort-Object { [version]($_.Name -replace '[^0-9.].*$', '') } -Descending |
        ForEach-Object { Join-Path $_.FullName 'Windows.winmd' } |
        Where-Object { Test-Path -LiteralPath $_ } |
        Select-Object -First 1
    if ($candidate) { $winmd = $candidate; break }
}
if ($winmd -and (Test-Path -LiteralPath $winRuntime) -and (Test-Path -LiteralPath $winRuntimeWindows)) {
    $pdfDefine = @('/define:RFM_WINRT_PDF')
    $pdfRefs = @("/r:$winRuntime", "/r:$winRuntimeWindows", "/r:$winmd")
    Write-Host 'PDF preview renderer: Windows.Data.Pdf (Windows 10+), in-memory.'
} else {
    Write-Host 'PDF preview renderer: fallback mode (WinRT metadata not found; PDF preview needs Windows 10+).'
}
$iconPath = Join-Path $root 'assets\app.ico'
if (Test-Path -LiteralPath $iconPath) { $commonCsc += "/win32icon:$iconPath" }

$serverExe = Join-Path $dist 'FileManagerServer.exe'
$agentExe = Join-Path $dist 'FileManagerAgent.exe'

Write-Host 'Compiling FileManagerAgent.exe ...'
$agentArgs = $commonCsc + @(
    "/out:$agentExe",
    '/r:System.dll', '/r:System.Core.dll'
) + $agentFiles
& $csc @agentArgs
if ($LASTEXITCODE -ne 0) { throw 'Agent compilation failed.' }

$serverResources = @(
    @{ Path = (Join-Path $root 'assets\fonts\FluentSystemIcons-Regular.ttf'); Name = 'RemoteFileManager.Resources.FluentRegular.ttf' },
    @{ Path = (Join-Path $root 'assets\fonts\FluentSystemIcons-Filled.ttf'); Name = 'RemoteFileManager.Resources.FluentFilled.ttf' },
    @{ Path = (Join-Path $root 'assets\logo.png'); Name = 'RemoteFileManager.Resources.logo.png' },
    @{ Path = $agentExe; Name = 'RemoteFileManager.Resources.FileManagerAgent.exe' }
)
$resourceArgs = @()
foreach ($res in $serverResources) {
    if (-not (Test-Path -LiteralPath $res.Path)) { throw "Missing build asset: $($res.Path)" }
    $resourceArgs += ("/resource:{0},{1}" -f $res.Path, $res.Name)
}

Write-Host 'Compiling FileManagerServer.exe ...'
$serverArgs = $commonCsc + $pdfDefine + $resourceArgs + @(
    "/out:$serverExe",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
    '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll'
) + $pdfRefs + $serverFiles
& $csc @serverArgs
if ($LASTEXITCODE -ne 0) { throw 'Server compilation failed.' }

$serverIni = Join-Path $dist 'server.ini'
$agentIni = Join-Path $dist 'agent.ini'
$pfx = Join-Path $dist 'server.pfx'

if ($RegenerateSecrets -or -not (Test-Path -LiteralPath $pfx) -or -not (Test-Path -LiteralPath $serverIni) -or -not (Test-Path -LiteralPath $agentIni)) {
    Write-Host 'Generating a fresh self-signed certificate, shared token, and configuration files ...'
    $token = New-RandomHex 32
    $certPassword = New-RandomHex 24

    $cert = New-SelfSignedCertificate `
        -Type Custom `
        -Subject 'CN=RemoteFileManager' `
        -KeyAlgorithm RSA `
        -KeyLength 3072 `
        -HashAlgorithm SHA256 `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -NotAfter (Get-Date).AddYears(10) `
        -KeyExportPolicy Exportable `
        -KeyUsage DigitalSignature, KeyEncipherment `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.1')
    try {
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try {
            $fingerprint = -join ($sha.ComputeHash($cert.RawData) | ForEach-Object { $_.ToString('X2') })
        } finally { $sha.Dispose() }

        $pfxBytes = $cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $certPassword)
        [System.IO.File]::WriteAllBytes($pfx, $pfxBytes)
    } finally {
        Remove-Item -LiteralPath ("Cert:\CurrentUser\My\" + $cert.Thumbprint) -Force -ErrorAction SilentlyContinue
    }

    @(
        '# Remote File Manager - server configuration',
        '# Keep this file private: it contains the token and certificate password.',
        'ListenAddress=0.0.0.0',
        'Port=4545',
        'CertificateFile=server.pfx',
        "CertificatePassword=$certPassword",
        "Token=$token"
    ) | Set-Content -LiteralPath $serverIni -Encoding UTF8

    @(
        '# Remote File Manager - agent configuration',
        '# Copy this file only to computers you are authorised to manage.',
        'Host=127.0.0.1',
        'Port=4545',
        "Token=$token",
        "CertSha256=$fingerprint",
        'SharedFolder=%USERPROFILE%\RemoteFileManagerShared',
        'DisplayName=',
        'ReconnectSeconds=5',
        'AllowSystemPaths=true'
    ) | Set-Content -LiteralPath $agentIni -Encoding UTF8
} else {
    Write-Host 'Keeping the existing certificate and configuration files (use -RegenerateSecrets to replace them).'
}

$agentBat = @'
@echo off
setlocal
cd /d "%~dp0"
if not exist "FileManagerAgent.exe" (
  echo FileManagerAgent.exe was not found next to this script.
  pause
  exit /b 1
)
start "" "%~dp0FileManagerAgent.exe" %*
endlocal
'@
Set-Content -LiteralPath (Join-Path $dist 'agent.bat') -Value $agentBat -Encoding ASCII

$agentVbs = @'
Option Explicit
Dim fso, shell, dir, exePath
Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
exePath = fso.BuildPath(dir, "FileManagerAgent.exe")
If Not fso.FileExists(exePath) Then
  MsgBox "FileManagerAgent.exe was not found next to this script.", vbCritical, "Remote File Manager"
  WScript.Quit 1
End If
shell.CurrentDirectory = dir
shell.Run """" & exePath & """", 1, False
'@
Set-Content -LiteralPath (Join-Path $dist 'agent.vbs') -Value $agentVbs -Encoding ASCII

$readmeSource = Join-Path $root 'README_AR.md'
if (Test-Path -LiteralPath $readmeSource) { Copy-Item -LiteralPath $readmeSource -Destination (Join-Path $dist 'README_AR.md') -Force }
$fontLicense = Join-Path $root 'assets\fonts\LICENSE-FluentSystemIcons.txt'
if (Test-Path -LiteralPath $fontLicense) { Copy-Item -LiteralPath $fontLicense -Destination (Join-Path $dist 'THIRD-PARTY-NOTICES.txt') -Force }
$screenshots = @('screenshot.png', 'screenshot-preview.png', 'screenshot-builder.png', 'screenshot-listen.png')
foreach ($shot in $screenshots) {
    $screenshot = Join-Path $root ('docs\' + $shot)
    if (Test-Path -LiteralPath $screenshot) {
        New-Item -ItemType Directory -Force -Path (Join-Path $dist 'docs') | Out-Null
        Copy-Item -LiteralPath $screenshot -Destination (Join-Path $dist ('docs\' + $shot)) -Force
    }
}

if (-not $SkipPackage) {
    $zip = Join-Path $root 'RemoteFileManager-dist.zip'
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    Compress-Archive -Path (Join-Path $dist '*') -DestinationPath $zip -Force
    Write-Host "Package: $zip"
}

Write-Host ''
Write-Host 'Build complete.'
Write-Host "  Server : $serverExe"
Write-Host "  Agent  : $agentExe"
Write-Host "  Config : $serverIni , $agentIni , $pfx"
Write-Host 'Next: edit Host in dist\agent.ini for remote machines (127.0.0.1 works only on the same computer).'
