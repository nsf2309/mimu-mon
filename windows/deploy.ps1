#Requires -RunAsAdministrator
# Build Release binaries into the installed service path, then restart MimuMon.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $root "windows"))) { $root = $PSScriptRoot }
$svcProj = Join-Path $root "windows\MimuMon.Service\MimuMon.Service.csproj"
$log = Join-Path $root "windows\_deploy.log"

function Log([string]$m) {
    $line = "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $m"
    Add-Content -Path $log -Value $line -Encoding UTF8
    Write-Host $line
}

Log "=== deploy begin ==="
Log "Stopping MimuMon"
try { & sc.exe stop MimuMon | Out-Null } catch { }
$deadline = (Get-Date).AddSeconds(45)
while ((Get-Date) -lt $deadline) {
    $st = (Get-Service -Name MimuMon -ErrorAction SilentlyContinue).Status
    if ($st -eq "Stopped" -or $null -eq $st) { break }
    Start-Sleep -Milliseconds 400
}
Log "Service state: $((Get-Service MimuMon -ErrorAction SilentlyContinue).Status)"

Log "Building Service (Release)"
Push-Location $root
& dotnet build $svcProj -c Release --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }
Pop-Location

Log "Starting MimuMon"
& sc.exe start MimuMon | Out-Null
Start-Sleep -Seconds 2
$final = (Get-Service MimuMon).Status
Log "Final state: $final"
if ($final -ne "Running") { throw "service not running" }
Log "=== deploy done ==="
