<p align="center">
  <img src="assets/readme-banner.png" alt="Android PC Deck: мониторинг ПК и макропад по USB" width="100%">
</p>

<p align="center">
  <strong>Русский</strong> · <a href="README.en.md">English</a> · <a href="https://github.com/Faferer/android-pc-deck/issues">Issues</a> · <a href="https://boosty.to/faferer">Boosty</a>
</p>

<p align="center">
  <a href="https://github.com/Faferer/android-pc-deck/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Faferer/android-pc-deck/ci.yml?branch=main&style=flat-square&label=ci&labelColor=080d0b&color=16a34a" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-0d1612?style=flat-square&labelColor=080d0b" alt="MIT License"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20%2B%20Android%20ADB-0d1612?style=flat-square&labelColor=080d0b" alt="Platform">
</p>

Превращает старый Android-смартфон на USB-кабеле в полноэкранную SensorPanel и StreamDeck-макропад. Данные идут через `adb reverse` без нагрузки на Wi-Fi и без стороннего облака.

> Проверено на OnePlus Nord CE 5G (`LineageOS 24`, `2400×1080`) и Windows 11 (`Ryzen 7 9800X3D`, `RTX 4080`, `ASRock X870`).

<p align="center">
  <img src="assets/screenshot-overview.png" alt="Обзор Android PC Deck" width="100%">
</p>

## Возможности

C#-сервер опрашивает датчики каждую секунду: загрузку CPU по потокам, температуры `Tctl/Tdie` и `CCD1`, датчики GPU (`Core`, `Hot Spot`, `Memory Junction`, `VRAM`, кулеры), RAM с DIMM-датчиками, диски S.M.A.R.T., сеть, обороты вентиляторов платы и топ процессов. Поддержка Intel PresentMon (ETW) выводит реальный FPS, `1% Low`, `0.1% Low`, время кадра и графический API (`DX12`, `Vulkan`, `DXGI`) без оверлея на экране игры. Во вкладке «Железо» отфильтрованы залипающие PWM-регистры (`50%` на `Nuvoton NCT6686D`), пустые пины (`-40°C`, `PCIe x1`, `M2 #1`) и шумные счётчики `D3D`.

Вкладки переключаются горизонтальным свайпом по кругу (`Обзор`, `Железо`, `Диски и Сеть`, `Процессы`, `Макропад`). Для «Обзора» есть три режима (`Стандарт`, `Игровой (FPS)`, `Кольца`), которые сохраняются в `localStorage`.

Вкладка «Медиа» работает через SMTC и CoreAudio: обложка, перемотка, управление плеером, реальный заряд и температура батареи телефона, плюс поприложенческий микшер громкости Windows. Пользовательский скрипт [pc-deck-yt.user.js](SensorServer/pc-deck-yt.user.js) для Violentmonkey или Tampermonkey добавляет отдельный ползунок громкости только для вкладки YouTube / YT Music и кнопки лайка/дизлайка.

Макропад вмещает 18 кнопок на первом экране и прокручивается к ссылкам, запуску Android-приложений по ADB (`kind: "adb_app"`), записи экрана через FFmpeg NVENC, mute микрофона и выключению монитора. Правки в `macro-actions.json` подхватываются без перезапуска, а при уходе ПК в сон смартфон гасит экран (`KEYCODE_SLEEP`) и просыпается вместе с компьютером.

## Требования и запуск

Нужны Windows 10/11 x64, .NET Framework 4.x, права администратора для сенсоров и ETW PresentMon, Android с отладкой по USB и [Webview Kiosk](https://github.com/nktnet1/webview-kiosk) для полноэкранного режима.

1. Скачайте и распакуйте в рабочую папку [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases), `PresentMon-*-x64.exe` как `LibreHardwareMonitor\PresentMon.exe` ([PresentMon](https://github.com/GameTechDev/PresentMon/releases)), [Android Platform Tools (`adb`)](https://developer.android.com/tools/releases/platform-tools) и при необходимости [Qalculate!](https://github.com/Qalculate/qalculate-qt/releases) / [FFmpeg](https://github.com/BtbN/FFmpeg-Builds).
2. Поправьте пути в `startup\` и `SensorServer\SensorServer.cs` (по умолчанию там раскладка автора `E:\Android\...`), запустите `startup\elevate.cmd` (создаст задачу планировщика `"PC Monitor Sensors"`), соберите сервер через `startup\rebuild.cmd` и включите `startup\start-watchdog.vbs`.
3. На телефоне установите Webview Kiosk, выдайте разрешение `adb shell pm grant uk.nktnet.webviewkiosk android.permission.ACCESS_LOCAL_NETWORK` (на новых версиях Android) и импортируйте `apk/kiosk-settings.json` (или откройте `http://127.0.0.1:8090/` и нажмите **Lock**).

Проверка на ПК: `http://127.0.0.1:8090/` и `http://127.0.0.1:8090/data.json`.

<details>
<summary>Структура файлов и типы кнопок macro-actions.json</summary>

```text
SensorServer/
  SensorServer.cs       C#-сервер (датчики, CoreAudio, SMTC, PresentMon, HTTP)
  index.html            SensorPanel UI
  macro.html            макропад
  macro-actions.json    конфигурация кнопок
  pc-deck-yt.user.js    мост громкости и лайков YouTube / YT Music
  manifest.json, sw.js  PWA
startup/                elevate.cmd/.ps1, rebuild.cmd, watchdog.ps1/.vbs
apk/kiosk-settings.json пресет Webview Kiosk
assets/                 баннер и скриншот
```

| `kind` | Действие | Пример |
|---|---|---|
| `key` | Сочетание клавиш | `"Win+Shift+S"`, `"MediaPlayPause"`, `"F13"` |
| `run` | Запуск программы или URI | `"taskmgr.exe"`, `"ms-settings:apps-volume"` |
| `cmd` | Скрытая команда Windows | CLI-утилита |
| `vol` / `mic` | Громкость и mute микрофона | CoreAudio |
| `adb_app` | Запуск приложения на телефоне | `"all.in.one.calculator"`, `"com.microblink.photomath"` |
| `monoff` | Выключить монитор (`SC_MONITORPOWER`) | без параметров |
| `screenshot` / `lock` / `sleep` | Скриншот, блокировка, сон ПК | без параметров |

</details>

## Внешние компоненты и лицензия

Используются [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0), [Intel PresentMon](https://github.com/GameTechDev/PresentMon) (MIT), [Webview Kiosk](https://github.com/nktnet1/webview-kiosk) (AGPL-3.0), [GeoGebra Classic 5](https://github.com/geogebra/geogebra) (GPL/Freeware), [Qalculate!](https://github.com/Qalculate/qalculate-qt) (GPL-2.0+) и [FFmpeg](https://github.com/BtbN/FFmpeg-Builds) (GPL-3.0). Идеи интерфейса взяты из [SpareScreen](https://github.com/gustacassel/SpareScreen), [MoBro](https://github.com/ModBros), [InfoPanel](https://github.com/habibrehmansg/infopanel), [TilePad](https://github.com/TilePad/tilepad-desktop), [DroidDeck](https://github.com/ggfto/DroidDeck) и [Hardware-status-on-mobile](https://github.com/CrisWorking/Hardware-status-on-mobile).

Код проекта под лицензией **MIT** ([LICENSE](LICENSE)), правила участия в [CONTRIBUTING.md](CONTRIBUTING.md), безопасность в [SECURITY.md](SECURITY.md).
