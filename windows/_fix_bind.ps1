$ErrorActionPreference = "Continue"
$log = "C:\Code\A\mimu-mon\windows\_bind_fix.log"
function L($m){ Add-Content $log "$(Get-Date -Format o) $m" }

Remove-Item $log -ErrorAction SilentlyContinue
L "delete old urlacls"
netsh http delete urlacl url=http://127.0.0.1:18888/ | Out-String | ForEach-Object { L $_.Trim() }
netsh http delete urlacl url=http://+:18888/ | Out-String | ForEach-Object { L $_.Trim() }
L "add + urlacl"
netsh http add urlacl url=http://+:18888/ user=Everyone | Out-String | ForEach-Object { L $_.Trim() }
L "firewall"
netsh advfirewall firewall delete rule name="mimu-mon" | Out-Null
netsh advfirewall firewall add rule name="mimu-mon" dir=in action=allow protocol=TCP localport=18888 | Out-String | ForEach-Object { L $_.Trim() }
L "restart service"
sc.exe stop MimuMon | Out-Null
$deadline = (Get-Date).AddSeconds(30)
while ((Get-Date) -lt $deadline) {
  if ((Get-Service MimuMon).Status -eq "Stopped") { break }
  Start-Sleep -Milliseconds 400
}
sc.exe start MimuMon | Out-Null
Start-Sleep -Seconds 2
L "service=$((Get-Service MimuMon).Status)"
L "done"
