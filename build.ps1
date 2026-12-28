# LCBridge build script -- uses only Windows built-in .NET Framework csc.exe (no .NET SDK / VS / npm)
# Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $dist 'payload\sensor') -Force | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }

# 1) Bridge/service exe: LCBridge.exe
$bridgeExe = Join-Path $dist 'LCBridge.exe'
$a1 = @(
    '-nologo', '-optimize+', '-target:exe', ('-out:' + $bridgeExe),
    ('-r:' + (Join-Path $root 'vendor\Newtonsoft.Json.dll')),
    '-r:System.ServiceProcess.dll',
    (Join-Path $root 'src\LCBridge\Frame.cs'),
    (Join-Path $root 'src\LCBridge\Program.cs')
)
& $csc @a1
if ($LASTEXITCODE -ne 0) { throw 'LCBridge compile failed' }

# 2) Build payload: LCBridge.exe + Newtonsoft.Json.dll + sensor\*
Copy-Item $bridgeExe (Join-Path $dist 'payload\LCBridge.exe') -Force
Copy-Item (Join-Path $root 'vendor\Newtonsoft.Json.dll') (Join-Path $dist 'payload\Newtonsoft.Json.dll') -Force
Copy-Item (Join-Path $root 'vendor\sensor\*') (Join-Path $dist 'payload\sensor\') -Force
$zip = Join-Path $dist 'payload.zip'
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $dist 'payload'), $zip)

# 3) One-click installer: LCBridgeSetup.exe (embeds payload.zip + requireAdministrator manifest)
$setupExe = Join-Path $dist 'LCBridgeSetup.exe'
$a2 = @(
    '-nologo', '-optimize+', '-target:winexe', '-codepage:65001', ('-out:' + $setupExe),
    '-r:System.IO.Compression.dll', '-r:System.IO.Compression.FileSystem.dll',
    '-r:System.Windows.Forms.dll', '-r:System.dll', '-r:System.Core.dll',
    ('-resource:' + $zip + ',payload.zip'),
    ('-win32manifest:' + (Join-Path $root 'src\LCBridge.Setup\app.manifest')),
    (Join-Path $root 'src\LCBridge.Setup\Setup.cs')
)
& $csc @a2
if ($LASTEXITCODE -ne 0) { throw 'Setup compile failed' }

Write-Host ''
Write-Host ('Built: ' + $bridgeExe)
Write-Host ('Built: ' + $setupExe)
Write-Host ('  LCBridge.exe      = ' + (Get-Item $bridgeExe).Length + ' bytes')
Write-Host ('  LCBridgeSetup.exe = ' + (Get-Item $setupExe).Length + ' bytes')
