<p align="center">
  <img src="assets/readme-banner.png" alt="Android PC Deck: USB PC monitoring and macropad" width="100%">
</p>

<p align="center">
  <a href="README.md">Русский</a> · <strong>English</strong> · <a href="https://github.com/Faferer/android-pc-deck/issues">Issues</a> · <a href="https://boosty.to/faferer">Boosty</a>
</p>

<p align="center">
  <a href="https://github.com/Faferer/android-pc-deck/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Faferer/android-pc-deck/ci.yml?branch=main&style=flat-square&label=ci&labelColor=080d0b&color=16a34a" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-0d1612?style=flat-square&labelColor=080d0b" alt="MIT License"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20%2B%20Android%20ADB-0d1612?style=flat-square&labelColor=080d0b" alt="Platform">
</p>

Turns an old Android phone connected over USB into a fullscreen SensorPanel and StreamDeck-style macropad. Telemetry and commands travel over `adb reverse` without Wi-Fi congestion or cloud dependencies.

> Tested on OnePlus Nord CE 5G (`LineageOS 24`, `2400×1080`) + Windows 11 (`Ryzen 7 9800X3D`, `RTX 4080`, `ASRock X870`).

<p align="center">
  <img src="assets/screenshot-overview.png" alt="Android PC Deck Overview" width="100%">
</p>

## Features

The C# server polls sensors every second: per-thread CPU load, `Tctl/Tdie` and `CCD1` temps, GPU core/hotspot/memory junction/VRAM/fans, RAM and DIMM sensors, SMART drives, network throughput, board fans, and top processes. Intel PresentMon (ETW) adds live FPS, `1% Low`, `0.1% Low`, frametime, and active API (`DX12`, `Vulkan`, `DXGI`) without an in-game overlay. The Hardware tab filters out stuck PWM registers, disconnected pins, and noisy `D3D` counters.

Swipe horizontally in a loop across Overview, Hardware, Disks & Network, Processes, and Macropad, with three saved Overview layouts (`Standard`, `Gaming (FPS)`, `Rings`). The Media tab renders SMTC artwork, seek timeline, phone battery via ADB, a per-app Windows CoreAudio mixer, and an optional UserScript (`pc-deck-yt.user.js`) for YouTube / YT Music tab volume and like/dislike buttons.

The macropad fits 18 quick buttons on the first screen plus scrollable links, ADB phone app launchers (`kind: "adb_app"`), FFmpeg NVENC screen capture, mic mute, and monitor power-off. Edits to `macro-actions.json` apply live, and sleeping/waking Windows sleeps (`KEYCODE_SLEEP`) and wakes the phone automatically.

## Requirements and setup

Requires Windows 10/11 x64, .NET Framework 4.x, Administrator rights for sensors and ETW PresentMon, an Android phone with USB debugging, and [Webview Kiosk](https://github.com/nktnet1/webview-kiosk).

1. Download [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases), `PresentMon-*-x64.exe` saved as `LibreHardwareMonitor\PresentMon.exe` ([PresentMon](https://github.com/GameTechDev/PresentMon/releases)), [Android Platform Tools (`adb`)](https://developer.android.com/tools/releases/platform-tools), and optionally [Qalculate!](https://github.com/Qalculate/qalculate-qt/releases) / [FFmpeg](https://github.com/BtbN/FFmpeg-Builds).
2. Update folder paths in `startup\` and `SensorServer\SensorServer.cs` (defaulting to the author's `E:\Android\...`), run `startup\elevate.cmd`, build with `startup\rebuild.cmd`, and start `startup\start-watchdog.vbs`.
3. Install Webview Kiosk on the phone, grant `adb shell pm grant uk.nktnet.webviewkiosk android.permission.ACCESS_LOCAL_NETWORK` on newer Android versions, and import `apk/kiosk-settings.json` (or open `http://127.0.0.1:8090/` and tap **Lock**).

Verify locally at `http://127.0.0.1:8090/` and `http://127.0.0.1:8090/data.json`.

<details>
<summary>Repository layout and macro-actions.json reference</summary>

```text
SensorServer/
  SensorServer.cs       C# server (sensors, CoreAudio, SMTC, PresentMon, HTTP)
  index.html            SensorPanel UI
  macro.html            macropad view
  macro-actions.json    button configuration
  pc-deck-yt.user.js    YouTube / YT Music UserScript bridge
  manifest.json, sw.js  PWA files
startup/                elevate.cmd/.ps1, rebuild.cmd, watchdog.ps1/.vbs
apk/kiosk-settings.json Webview Kiosk preset
assets/                 banner and screenshot
```

| `kind` | Action | Example |
|---|---|---|
| `key` | Key combination | `"Win+Shift+S"`, `"MediaPlayPause"`, `"F13"` |
| `run` | Launch app or URI | `"taskmgr.exe"`, `"ms-settings:apps-volume"` |
| `cmd` | Hidden shell command | Windows CLI command |
| `vol` / `mic` | Master volume / mic mute | CoreAudio |
| `adb_app` | Launch Android app via ADB | `"all.in.one.calculator"`, `"com.microblink.photomath"` |
| `monoff` | Power off monitor (`SC_MONITORPOWER`) | no extra args |
| `screenshot` / `lock` / `sleep` | Capture, lock, or sleep PC | no extra args |

</details>

## Credits and license

Built with [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0), [Intel PresentMon](https://github.com/GameTechDev/PresentMon) (MIT), [Webview Kiosk](https://github.com/nktnet1/webview-kiosk) (AGPL-3.0), [GeoGebra Classic 5](https://github.com/geogebra/geogebra) (GPL/Freeware), [Qalculate!](https://github.com/Qalculate/qalculate-qt) (GPL-2.0+), and [FFmpeg](https://github.com/BtbN/FFmpeg-Builds) (GPL-3.0). UI concepts inspired by [SpareScreen](https://github.com/gustacassel/SpareScreen), [MoBro](https://github.com/ModBros), [InfoPanel](https://github.com/habibrehmansg/infopanel), [TilePad](https://github.com/TilePad/tilepad-desktop), [DroidDeck](https://github.com/ggfto/DroidDeck), and [Hardware-status-on-mobile](https://github.com/CrisWorking/Hardware-status-on-mobile).

MIT License ([LICENSE](LICENSE)). Contributing in [CONTRIBUTING.md](CONTRIBUTING.md), security in [SECURITY.md](SECURITY.md).
