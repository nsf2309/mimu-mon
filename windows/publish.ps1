#Requires -Version 5.1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root "dist"

New-Item -ItemType Directory -Force -Path $out | Out-Null

Write-Host "==> Publishing MimuMon.Service (Native AOT)"
dotnet publish (Join-Path $root "MimuMon.Service\MimuMon.Service.csproj") `
  -c Release -r win-x64 --self-contained true `
  -o (Join-Path $out "service") `
  /p:PublishAot=true `
  /p:StripSymbols=true

Write-Host "==> Publishing MimuMon.Settings"
dotnet publish (Join-Path $root "MimuMon.Settings\MimuMon.Settings.csproj") `
  -c Release -r win-x64 --self-contained true `
  -o (Join-Path $out "settings")

Write-Host "Output: $out"
Write-Host "1) Run settings\MimuMon.Settings.exe as Administrator"
Write-Host "2) Browse to service\MimuMon.Service.exe and click Install"
