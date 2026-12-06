$adb = 'E:\Android\platform-tools\adb.exe'
$server = 'E:\Android\tools\LibreHardwareMonitor\SensorServer.exe'
$dir = 'E:\Android\tools\LibreHardwareMonitor'
$task = 'PC Monitor Sensors'
$lockFile = 'E:\Android\tools\startup\.building'

while ($true) {
    try {
        if (-not (Test-Path $lockFile)) {
            if (-not (Get-Process SensorServer -ErrorAction SilentlyContinue)) {
                & schtasks /query /tn $task 2>$null | Out-Null
                if ($LASTEXITCODE -eq 0) {
                    & schtasks /run /tn $task 2>$null | Out-Null
                } else {
                    Start-Process -FilePath $server -WorkingDirectory $dir -WindowStyle Hidden
                }
                Start-Sleep -Seconds 3
            }
        }
        $online = & $adb devices 2>$null | Select-String -Pattern 'device\s*$'
        if ($online) {
            & $adb reverse tcp:8090 tcp:8090 2>$null | Out-Null
        }
    } catch {
    }
    Start-Sleep -Seconds 5
}
