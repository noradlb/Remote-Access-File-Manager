#requires -Version 5.1
<#
    Runs the protocol test harness and, unless -SkipGui is passed, the GUI smoke test.
    Build first with: powershell -ExecutionPolicy Bypass -File .\build.ps1
#>
param(
    [switch]$SkipGui
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csc = @(
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe',
    'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $csc) { throw 'csc.exe was not found.' }

# The agent is single-instance per user session, so stop any running copies first.
Get-Process -Name FileManagerAgent, FileManagerServer -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

$bin = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
$harnessExe = Join-Path $bin 'TestHarness.exe'

$files = @()
$files += (Get-ChildItem -LiteralPath (Join-Path $root 'src\Shared') -Filter '*.cs' | ForEach-Object { $_.FullName })
foreach ($name in @('ServerConfig.cs', 'ServerLog.cs', 'ClientSession.cs', 'ServerEngine.cs', 'AgentBuilder.cs', 'ListenAddressPolicy.cs')) {
    $files += (Join-Path $root ('src\Server\' + $name))
}
$files += (Join-Path $PSScriptRoot 'TestHarness.cs')

Write-Host 'Compiling protocol test harness ...'
& $csc /nologo /target:exe /platform:anycpu /codepage:65001 "/out:$harnessExe" /r:System.dll /r:System.Core.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll @files
if ($LASTEXITCODE -ne 0) { throw 'Test harness compilation failed.' }

Write-Host 'Running protocol tests ...'
& $harnessExe (Join-Path $root 'dist')
if ($LASTEXITCODE -ne 0) { throw 'Protocol tests failed.' }

if (-not $SkipGui) {
    Write-Host ''
    Write-Host 'Running GUI smoke test ...'
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'gui_smoke.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'GUI smoke test failed.' }
}

Write-Host ''
Write-Host 'All tests passed.'
