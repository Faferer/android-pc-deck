@echo off
set OUT=E:\Android\tools\startup\build.log
set SRC=E:\Android\tools\SensorServer
set DST=E:\Android\tools\LibreHardwareMonitor
set LOCK=E:\Android\tools\startup\.building
echo building > "%LOCK%"
echo ==== %TIME% ==== > "%OUT%"
schtasks /end /tn "PC Monitor Sensors" >> "%OUT%" 2>&1
ping -n 3 127.0.0.1 >nul
for %%F in (index.html macro.html manifest.json sw.js icon.svg) do (
  if exist "%SRC%\%%F" copy /Y "%SRC%\%%F" "%DST%\%%F" >> "%OUT%" 2>&1
)
if not exist "%DST%\macro-actions.json" if exist "%SRC%\macro-actions.json" copy /Y "%SRC%\macro-actions.json" "%DST%\macro-actions.json" >> "%OUT%" 2>&1
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /out:"%DST%\SensorServer.exe" /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll" /r:"C:\Windows\System32\WinMetadata\Windows.Media.winmd" /r:"C:\Windows\System32\WinMetadata\Windows.Foundation.winmd" /r:"C:\Windows\System32\WinMetadata\Windows.Storage.winmd" /r:"%DST%\LibreHardwareMonitorLib.dll" "%SRC%\SensorServer.cs" >> "%OUT%" 2>&1
echo build_exit=%ERRORLEVEL% >> "%OUT%"
del /F /Q "%LOCK%" >nul 2>&1
schtasks /run /tn "PC Monitor Sensors" >> "%OUT%" 2>&1
ping -n 4 127.0.0.1 >nul
tasklist /FI "IMAGENAME eq SensorServer.exe" >> "%OUT%" 2>&1
echo ==== END ==== >> "%OUT%"
