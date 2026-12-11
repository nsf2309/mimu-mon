$ErrorActionPreference = "Stop"
$svcDir = "C:\Code\A\mimu-mon\windows\MimuMon.Service\bin\Release\net8.0-windows"
$buildOut = "C:\Code\A\mimu-mon\windows\_build_out"
$log = "C:\Code\A\mimu-mon\windows\_deploy.log"

function Log($m) { "$(Get-Date -Format o) $m" | Tee-Object -FilePath $log -Append }

try {
  Log "Stopping MimuMon..."
  & sc.exe stop MimuMon | Out-String | ForEach-Object { Log $_.Trim() }
  Start-Sleep -Seconds 2
  $deadline = (Get-Date).AddSeconds(20)
  do {
    $st = (Get-CimInstance Win32_Service -Filter "Name='MimuMon'").State
    Log "State=$st"
    if ($st -eq "Stopped") { break }
    Start-Sleep -Seconds 1
  } while ((Get-Date) -lt $deadline)

  Log "Building..."
  Push-Location C:\Code\A\mimu-mon
  & dotnet build windows\MimuMon.Service\MimuMon.Service.csproj -c Release --verbosity minimal
  if ($LASTEXITCODE -ne 0) { throw "build failed: $LASTEXITCODE" }
  Pop-Location

  if (Test-Path $buildOut) {
    Log "Copying from _build_out fallback if needed"
    Copy-Item "$buildOut\MimuMon.Service.exe" $svcDir -Force -ErrorAction SilentlyContinue
    Copy-Item "$buildOut\MimuMon.Service.dll" $svcDir -Force -ErrorAction SilentlyContinue
    Copy-Item "$buildOut\MimuMon.Core.dll" $svcDir -Force -ErrorAction SilentlyContinue
  }

  Log "Starting MimuMon..."
  & sc.exe start MimuMon | Out-String | ForEach-Object { Log $_.Trim() }
  Start-Sleep -Seconds 2
  $st = (Get-CimInstance Win32_Service -Filter "Name='MimuMon'").State
  Log "FinalState=$st"
  Log "DONE"
} catch {
  Log "ERROR: $_"
  exit 1
}
