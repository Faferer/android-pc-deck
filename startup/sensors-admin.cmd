@echo off
taskkill /IM SensorServer.exe /F >nul 2>&1
timeout /t 1 /nobreak >nul
powershell -NoProfile -Command "Start-Process -FilePath 'E:\Android\tools\LibreHardwareMonitor\SensorServer.exe' -WorkingDirectory 'E:\Android\tools\LibreHardwareMonitor' -Verb RunAs"
