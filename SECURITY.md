# Security Policy

`SensorServer.exe` binds locally and uses `adb reverse tcp:8090` over USB. Do not expose port `8090` directly to untrusted public networks, as the HTTP API allows launching configured actions in `macro-actions.json`.

Report vulnerabilities privately via GitHub security advisories or open a minimal issue without sensitive host details.
