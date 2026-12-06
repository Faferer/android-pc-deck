@echo off
set LOG=E:\Android\tools\startup\elevate.log
echo ==== %DATE% %TIME% ==== > "%LOG%"
schtasks /create /tn "PC Monitor Sensors" /tr "E:\Android\tools\LibreHardwareMonitor\SensorServer.exe" /sc onlogon /rl highest /f >> "%LOG%" 2>&1
echo create_exit=%ERRORLEVEL% >> "%LOG%"
taskkill /IM SensorServer.exe /F >> "%LOG%" 2>&1
timeout /t 2 /nobreak >nul
schtasks /run /tn "PC Monitor Sensors" >> "%LOG%" 2>&1
echo run_exit=%ERRORLEVEL% >> "%LOG%"
timeout /t 6 /nobreak >nul
schtasks /query /tn "PC Monitor Sensors" >> "%LOG%" 2>&1
echo ==== END ==== >> "%LOG%"
