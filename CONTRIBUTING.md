# Contributing

Pull requests for UI layouts, sensor filters, macropad actions, and docs are welcome.

1. Keep `SensorServer.cs` compatible with .NET Framework 4.x (`csc.exe` build in `startup/rebuild.cmd`).
2. Validate JSON files (`SensorServer/macro-actions.json`, `SensorServer/manifest.json`, `apk/kiosk-settings.json`) and PowerShell scripts (`startup/*.ps1`).
3. Keep personal paths documented as defaults rather than silently breaking local setups.
