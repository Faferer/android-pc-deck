<p align="center">
  <a href="README.md"><img src="https://img.shields.io/badge/Русский-1b1b29?style=flat-square" alt="Русский"></a>
  <a href="README.en.md"><img src="https://img.shields.io/badge/English-16a34a?style=flat-square" alt="English"></a>
</p>

<p align="center">
  <img src="assets/readme-banner.png" alt="Android PC Deck: USB PC monitoring and macropad" width="100%">
</p>

<p align="center"><strong>Turns an old Android phone into a fullscreen USB/ADB SensorPanel and StreamDeck macropad.</strong></p>
<p align="center">1 Hz hardware telemetry, PresentMon FPS metrics, SMTC media controls, per-app Windows audio mixer, and custom buttons with zero cloud dependencies.</p>

<p align="center">
  <a href="https://github.com/Faferer/android-pc-deck/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Faferer/android-pc-deck/ci.yml?branch=main&style=for-the-badge&logo=github&label=CI&labelColor=14141f&color=16a34a" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-1b1b29?style=for-the-badge&labelColor=14141f" alt="MIT License"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-1b1b29?style=for-the-badge&logo=windows&logoColor=white&labelColor=14141f" alt="Windows 10 / 11">
  <img src="https://img.shields.io/badge/Android-ADB%20%2B%20Kiosk-1b1b29?style=for-the-badge&logo=android&logoColor=white&labelColor=14141f" alt="Android">
  <img src="https://img.shields.io/badge/C%23-.NET%20Framework-1b1b29?style=for-the-badge&logo=dotnet&logoColor=white&labelColor=14141f" alt="C# .NET">
  <img src="https://img.shields.io/badge/PWA-offline-16a34a?style=for-the-badge&labelColor=14141f" alt="Offline PWA">
  <a href="https://github.com/Faferer/android-pc-deck/issues/new/choose"><img src="https://img.shields.io/badge/Issues-open-1b1b29?style=for-the-badge&logo=github&logoColor=white&labelColor=14141f" alt="Issue"></a>
  <a href="https://boosty.to/faferer"><img src="https://img.shields.io/badge/Boosty-support-1b1b29?style=for-the-badge&logo=boosty&logoColor=white&labelColor=14141f" alt="Boosty"></a>
</p>

> Tested on OnePlus Nord CE 5G (`LineageOS 24`, Android 17, `2400×1080`) + Windows 11 (`Ryzen 7 9800X3D`, `RTX 4080`, `ASRock X870`).

<p align="center">
  <img src="assets/screenshot-overview.png" alt="Android PC Deck Overview" width="100%">
</p>

## Contents

- [Features](#features)
- [Requirements](#requirements)
- [Repository structure](#repository-structure)
- [Quick start](#quick-start)
- [Macropad actions](#macropad-actions)
- [Credits and external components](#credits-and-external-components)
- [License and support](#license-and-support)

## Features

The phone stays wired beside your monitor, charging and streaming telemetry over a single USB cable with zero Wi-Fi overhead. The server polls sensors every second: per-thread CPU load, `Tctl/Tdie` and `CCD1` temps, GPU core/hotspot/memory junction/VRAM/fans, RAM and DIMM sensors, SMART disks, network throughput, motherboard fans, and top processes.

Intel PresentMon ETW tracking adds live FPS, `1% Low`, `0.1% Low`, frametime, and active graphics API (`DX12`, `Vulkan`, `DXGI`) without an RTSS overlay. The Hardware tab filters out stuck PWM registers, disconnected sensor pins, invalid voltage dividers, and noisy `D3D` counters.

Pages wrap in a horizontal swipe loop (`Overview`, `Hardware`, `Disks & Network`, `Processes`, `Macropad`), with three saved Overview layouts: **Standard**, **Gaming (FPS)**, and **Rings**. The Media tab exposes SMTC album art, timeline seek, per-app Windows CoreAudio sliders, ADB phone battery telemetry, and an optional Violentmonkey/Tampermonkey bridge (`pc-deck-yt.user.js`) for per-tab YouTube / YT Music volume and like/dislike buttons.

The macropad ships 18 primary tiles plus scrollable links, Windows shortcuts, FFmpeg NVENC screen recording, and ADB Android app launchers (`kind: "adb_app"`). Edits to `macro-actions.json` reload live. Sleeping or shutting down the PC puts the phone screen to sleep (`KEYCODE_SLEEP`) and wakes it back into kiosk mode on resume.

## Requirements

- **PC:** Windows 10 or 11 x64, .NET Framework 4.x (built into Windows), Administrator rights for hardware sensors and ETW PresentMon.
- **Phone:** Android with USB debugging and Chromium WebView ([Webview Kiosk](https://github.com/nktnet1/webview-kiosk) for borderless fullscreen).
- **Tools:** Android Platform Tools (`adb`), [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), [PresentMon](https://github.com/GameTechDev/PresentMon). Optional: [Qalculate!](https://github.com/Qalculate/qalculate-qt), [FFmpeg](https://github.com/BtbN/FFmpeg-Builds), [GeoGebra](https://github.com/geogebra/geogebra).

> [!NOTE]
> Scripts in `startup/` and path constants in `SensorServer.cs` default to the author's local layout (`E:\Android\...`). Update `$adb`, `$server`, `$dir`, and `AdbExe` / `_outDir` if you place the project elsewhere.

## Repository structure

```text
SensorServer/
  SensorServer.cs       C# HTTP server (sensors, CoreAudio, SMTC, PresentMon)
  index.html            SensorPanel UI (Overview, Media, Hardware, Disks, Processes)
  macro.html            Macropad view
  macro-actions.json    Macropad button configuration
  pc-deck-yt.user.js    UserScript bridge for YouTube / YT Music controls
  manifest.json, sw.js  PWA manifest and service worker
startup/
  elevate.cmd, .ps1     Scheduled task setup with elevated privileges
  rebuild.cmd           csc.exe build and service restart
  watchdog.ps1, .vbs    adb reverse tcp:8090 watchdog
apk/
  kiosk-settings.json   Webview Kiosk JSON preset
assets/                 README banner and UI screenshot
```

## Quick start

1. Place [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases), `PresentMon.exe` ([PresentMon](https://github.com/GameTechDev/PresentMon/releases)), `adb` ([Platform Tools](https://developer.android.com/tools/releases/platform-tools)), and optionally [Qalculate!](https://github.com/Qalculate/qalculate-qt/releases) in your local tools folder.
2. Adjust paths in `startup\` and `SensorServer\SensorServer.cs`, run `startup\elevate.cmd` once, compile with `startup\rebuild.cmd`, and launch `startup\start-watchdog.vbs`.
3. Install [Webview Kiosk](https://github.com/nktnet1/webview-kiosk/releases) on your phone, grant `ACCESS_LOCAL_NETWORK` on newer Android builds, and import `apk/kiosk-settings.json` (or open `http://127.0.0.1:8090/` and tap Lock).

Verify locally at `http://127.0.0.1:8090/` and `http://127.0.0.1:8090/data.json`.

## Macropad actions

| `kind` | Action | Example |
|---|---|---|
| `key` | Emulate shortcut | `"Win+Shift+S"`, `"MediaPlayPause"`, `"F13"` |
| `run` | Launch executable or URI | `"taskmgr.exe"`, `"ms-settings:apps-volume"` |
| `cmd` | Run hidden shell command | Windows CLI command |
| `vol` / `mic` | CoreAudio master volume / mic mute | volume step or mute |
| `adb_app` | Launch Android app over ADB | `"all.in.one.calculator"`, `"com.microblink.photomath"` |
| `monoff` | Turn off monitor (`SC_MONITORPOWER`) | no extra args |
| `screenshot` / `lock` / `sleep` | Capture, lock, or sleep Windows | no extra args |

## Credits and external components

| Component | Repository | License | Role |
|---|---|---|---|
| **LibreHardwareMonitorLib** | [LibreHardwareMonitor/LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | MPL-2.0 | CPU, GPU, RAM, SuperIO, NVMe/SATA, and network sensors |
| **Intel PresentMon** | [GameTechDev/PresentMon](https://github.com/GameTechDev/PresentMon) | MIT | ETW frame capture, FPS, `1%`/`0.1% Low`, frametime |
| **Webview Kiosk** | [nktnet1/webview-kiosk](https://github.com/nktnet1/webview-kiosk) | AGPL-3.0 | Fullscreen immersive Android WebView shell |
| **GeoGebra Classic 5** | [geogebra/geogebra](https://github.com/geogebra/geogebra) | GPL / Freeware | Math formula editor, 2D/3D plots, CAS |
| **Qalculate!** | [Qalculate/qalculate-qt](https://github.com/Qalculate/qalculate-qt) | GPL-2.0+ | Formula calculator, currency and unit converter |
| **FFmpeg** | [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds) | GPL-3.0 | Screen capture (`gdigrab` + `h264_nvenc`) |

Inspired by [SpareScreen](https://github.com/gustacassel/SpareScreen), [MoBro](https://github.com/ModBros), [InfoPanel](https://github.com/habibrehmansg/infopanel), [TilePad](https://github.com/TilePad/tilepad-desktop), [DroidDeck](https://github.com/ggfto/DroidDeck), [Hardware-status-on-mobile](https://github.com/CrisWorking/Hardware-status-on-mobile), and [LibreHardwareMonitor-custom-web-templates](https://github.com/jarekmachaj/LibreHardwareMonitor-custom-web-templates).

## License and support

Licensed under **MIT** (see [LICENSE](LICENSE)). Third-party tools keep their respective licenses.

See [CONTRIBUTING.md](CONTRIBUTING.md) and [SECURITY.md](SECURITY.md). Issues: [GitHub Issues](https://github.com/Faferer/android-pc-deck/issues). Support: [Boosty](https://boosty.to/faferer).
