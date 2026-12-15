$exe = 'E:\Android\tools\LibreHardwareMonitor\SensorServer.exe'
$task = 'PC Monitor Sensors'

schtasks /create /tn $task /tr "`"`"$exe`"`"" /sc onlogon /rl highest /f | Out-Null
Start-Sleep -Seconds 1
Stop-Process -Name SensorServer -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 1
schtasks /run /tn $task | Out-Null
Start-Sleep -Seconds 6

$ok = $false
try {
    $r = Invoke-WebRequest 'http://127.0.0.1:8090/data.json' -UseBasicParsing -TimeoutSec 5
    $ok = $r.StatusCode -eq 200
} catch { }

$elevated = $false
$p = Get-Process SensorServer -ErrorAction SilentlyContinue
if ($p) {
    try {
        $elevated = (Get-CimInstance Win32_Process -Filter "ProcessId=$($p.Id)").GetOwner().User -ne $null
    } catch { }
}

$null = schtasks /query /tn $task 2>$null
$taskExists = ($LASTEXITCODE -eq 0)
$log = @(
    "task_created=" + $taskExists
    "server_http=" + $ok
    "pid=" + ($(if ($p) { $p.Id } else { 0 }))
) -join "`n"
Set-Content -Path 'E:\Android\tools\startup\elevate-result.txt' -Value $log -Encoding UTF8
