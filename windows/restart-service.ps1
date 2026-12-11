#Requires -RunAsAdministrator
$ErrorActionPreference = "Stop"
$log = Join-Path $PSScriptRoot "_deploy.log"
function Log([string]$m) {
    $line = "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $m"
    Add-Content -Path $log -Value $line
    Write-Host $line
}

Log "stop"
& sc.exe stop MimuMon | Out-Null
$deadline = (Get-Date).AddSeconds(30)
while ((Get-Date) -lt $deadline) {
    $st = (Get-Service -Name MimuMon -ErrorAction SilentlyContinue).Status
    if ($st -eq "Stopped") { break }
    Start-Sleep -Milliseconds 500
}
Log "state=$((Get-Service MimuMon).Status)"

Log "start"
& sc.exe start MimuMon | Out-Null
Start-Sleep -Seconds 2
Log "final=$((Get-Service MimuMon).Status)"
