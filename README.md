<p align="center">
  <a href="README.md"><img src="https://img.shields.io/badge/Русский-16a34a?style=flat-square" alt="Русский"></a>
  <a href="README.en.md"><img src="https://img.shields.io/badge/English-1b1b29?style=flat-square" alt="English"></a>
</p>

<p align="center">
  <img src="assets/readme-banner.png" alt="Android PC Deck: мониторинг ПК и макропад по USB" width="100%">
</p>

<p align="center"><strong>Превращает старый Android-смартфон в полноэкранную SensorPanel и StreamDeck-макропад по USB через ADB.</strong></p>
<p align="center">Мониторинг железа 1 Гц, FPS через PresentMon, управление медиа, поприложенческий микшер Windows и программируемые кнопки без облака.</p>

<p align="center">
  <a href="https://github.com/Faferer/android-pc-deck/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Faferer/android-pc-deck/ci.yml?branch=main&style=for-the-badge&logo=github&label=CI&labelColor=14141f&color=16a34a" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-1b1b29?style=for-the-badge&labelColor=14141f" alt="MIT License"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-1b1b29?style=for-the-badge&logo=windows&logoColor=white&labelColor=14141f" alt="Windows 10 / 11">
  <img src="https://img.shields.io/badge/Android-ADB%20%2B%20Kiosk-1b1b29?style=for-the-badge&logo=android&logoColor=white&labelColor=14141f" alt="Android">
  <img src="https://img.shields.io/badge/C%23-.NET%20Framework-1b1b29?style=for-the-badge&logo=dotnet&logoColor=white&labelColor=14141f" alt="C# .NET">
  <img src="https://img.shields.io/badge/PWA-offline-16a34a?style=for-the-badge&labelColor=14141f" alt="Offline PWA">
  <a href="https://github.com/Faferer/android-pc-deck/issues/new/choose"><img src="https://img.shields.io/badge/Issues-open-1b1b29?style=for-the-badge&logo=github&logoColor=white&labelColor=14141f" alt="Issue"></a>
  <a href="https://boosty.to/faferer"><img src="https://img.shields.io/badge/Boosty-поддержать-1b1b29?style=for-the-badge&logo=boosty&logoColor=white&labelColor=14141f" alt="Boosty"></a>
</p>

> Проверено на OnePlus Nord CE 5G (`LineageOS 24`, Android 17, `2400×1080`) и Windows 11 (`Ryzen 7 9800X3D`, `RTX 4080`, `ASRock X870`).

<p align="center">
  <img src="assets/screenshot-overview.png" alt="Обзор Android PC Deck" width="100%">
</p>

## Содержание

- [Возможности](#возможности)
- [Требования](#требования)
- [Структура репозитория](#структура-репозитория)
- [Быстрый старт](#быстрый-старт)
- [Настройка кнопок макропада](#настройка-кнопок-макропада)
- [Благодарности и внешние компоненты](#благодарности-и-внешние-компоненты)
- [Лицензия и поддержка](#лицензия-и-поддержка)

## Возможности

Телефон стоит на кабеле у монитора, заряжается и получает данные по одному USB-проводу без нагрузки на Wi-Fi. Сервер опрашивает датчики раз в секунду: загрузку CPU по потокам, температуры `Tctl/Tdie` и `CCD1`, датчики GPU (`Core`, `Hot Spot`, `Memory Junction`, `VRAM`, кулеры), RAM с DIMM-датчиками, диски S.M.A.R.T., сеть, обороты вентиляторов платы и список активных процессов.

Отдельно подключается Intel PresentMon (ETW), поэтому панель показывает текущий FPS, `1% Low`, `0.1% Low`, время кадра и активный графический API (`DX12`, `Vulkan`, `DXGI`) без оверлеев вроде RTSS. Во вкладке «Железо» отфильтрованы залипающие PWM-регистры (`50%` на `Nuvoton NCT6686D`), пустые пины (`-40°C`, `PCIe x1`, `M2 #1`), битые делители (`+12V = 40.32V`) и шумные счётчики `D3D`.

Экран листается горизонтальным свайпом по кругу (`Обзор`, `Железо`, `Диски и Сеть`, `Процессы`, `Макропад`). Для главной вкладки «Обзор» есть три режима, которые сохраняются в `localStorage`:

1. **Стандарт**: графики CPU и GPU, 16 потоков, VRAM, RAM, сеть и сводка системы.
2. **Игровой (FPS)**: крупный блок FPS (`1%` / `0.1% Low` / `Frametime`), график кадров, температуры и горячий SSD.
3. **Кольца**: четыре круговых индикатора (`CPU`, `GPU`, `RAM`, `VRAM`), основные температуры, FPS и реальные обороты кулеров.

Вкладка «Медиа» работает через SMTC и CoreAudio: выводит обложку, трек, интерактивную полосу перемотки, кнопки управления плеером, время и реальный заряд/температуру батареи телефона по ADB. Внутри открывается микшер с громкостью и mute для каждого запущенного окна Windows. Скрипт [pc-deck-yt.user.js](SensorServer/pc-deck-yt.user.js) для Violentmonkey или Tampermonkey добавляет отдельный ползунок громкости только для вкладки YouTube / YT Music и кнопки лайка и дизлайка.

Макропад вмещает 18 частых кнопок на первом экране и прокручивается дальше к ссылкам, запуску Android-приложений на самом телефоне (`kind: "adb_app"`), записи монитора через FFmpeg NVENC, системному mute микрофона, скриншотам и выключению монитора. Изменения в `macro-actions.json` применяются на лету без перезапуска сервера. При уходе ПК в сон телефон автоматически гасит экран (`KEYCODE_SLEEP`), а при пробуждении возвращается в полноэкранный kiosk-режим.

## Требования

- **ПК:** Windows 10 или 11 x64, .NET Framework 4.x (встроен в систему), права администратора для датчиков и ETW PresentMon.
- **Телефон:** Android с включённой отладкой по USB и Chromium WebView (для полноэкранного режима без рамок используется [Webview Kiosk](https://github.com/nktnet1/webview-kiosk)).
- **Зависимости:** Android Platform Tools (`adb`), [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), [PresentMon](https://github.com/GameTechDev/PresentMon). По желанию: [Qalculate!](https://github.com/Qalculate/qalculate-qt), [FFmpeg](https://github.com/BtbN/FFmpeg-Builds), [GeoGebra](https://github.com/geogebra/geogebra).

> [!NOTE]
> Скрипты в `startup/` и пути внутри `SensorServer.cs` рассчитаны на раскладку автора (`E:\Android\...`). Если складываете проект в другую папку (например, `C:\pc-deck`), поправьте пути `$adb`, `$server`, `$dir` и константы `AdbExe` / `_outDir` под себя.

## Структура репозитория

```text
SensorServer/
  SensorServer.cs       C#-сервер (датчики, CoreAudio, SMTC, PresentMon, HTTP API)
  index.html            главный интерфейс SensorPanel (Обзор, Медиа, Железо, Диски, Процессы)
  macro.html            режим макропада
  macro-actions.json    раскладка кнопок макропада
  pc-deck-yt.user.js    пользовательский скрипт для громкости и лайков YouTube / YT Music
  manifest.json, sw.js  PWA-манифест и service worker
startup/
  elevate.cmd, .ps1     создание задачи планировщика с повышенными правами
  rebuild.cmd           сборка SensorServer.exe через csc.exe и перезапуск задачи
  watchdog.ps1, .vbs    автопроброс adb reverse tcp:8090 и контроль процесса
apk/
  kiosk-settings.json   пресет настроек для Webview Kiosk
assets/                 баннер, скриншот интерфейса
```

## Быстрый старт

1. **Подготовьте папки на ПК** (внешние бинарники в git не хранятся):
   - Распакуйте релиз [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases) в рабочую папку `LibreHardwareMonitor\`.
   - Положите `PresentMon-*-x64.exe` из [PresentMon Releases](https://github.com/GameTechDev/PresentMon/releases) как `LibreHardwareMonitor\PresentMon.exe`.
   - При необходимости распакуйте портативный [Qalculate!](https://github.com/Qalculate/qalculate-qt/releases) в `Qalculate\qalculate\qalculate-qt.exe`.
   - Установите [Android Platform Tools (`adb`)](https://developer.android.com/tools/releases/platform-tools).

2. **Соберите и запустите сервер на Windows:**
   - Проверьте пути в `startup\` и `SensorServer\SensorServer.cs`.
   - Запустите `startup\elevate.cmd`, чтобы создать задачу планировщика `"PC Monitor Sensors"` с правами администратора.
   - Выполните `startup\rebuild.cmd` для компиляции `SensorServer.exe`.
   - Запустите `startup\start-watchdog.vbs`: он следит за сервером и пробрасывает `adb reverse tcp:8090 tcp:8090` при подключении телефона.

3. **Настройте телефон:**
   - Включите отладку по USB (по желанию отключите гашение экрана на зарядке: `adb shell settings put global stay_on_while_plugged_in 7`).
   - Установите APK [Webview Kiosk](https://github.com/nktnet1/webview-kiosk/releases).
   - На новых версиях Android разрешите локальную сеть: `adb shell pm grant uk.nktnet.webviewkiosk android.permission.ACCESS_LOCAL_NETWORK`.
   - Импортируйте `apk/kiosk-settings.json` в **Webview Kiosk → Settings → Import** или откройте `http://127.0.0.1:8090/` и нажмите **Lock**.

Проверка на ПК в браузере: `http://127.0.0.1:8090/`, сырые метрики: `http://127.0.0.1:8090/data.json`.

## Настройка кнопок макропада

В `SensorServer/macro-actions.json` поддерживаются такие типы действий:

| Тип `kind` | Что делает | Пример значения |
|---|---|---|
| `key` | Нажимает сочетание клавиш | `"Win+Shift+S"`, `"MediaPlayPause"`, `"F13"` |
| `run` | Запускает программу или системный URI | `"taskmgr.exe"`, `"ms-settings:apps-volume"` |
| `cmd` | Выполняет скрытую консольную команду | команда Windows без окна |
| `vol` / `mic` | Регулирует громкость и mute микрофона через CoreAudio | шаг громкости или mute |
| `adb_app` | Открывает приложение на самом смартфоне по ADB | `"all.in.one.calculator"`, `"com.microblink.photomath"` |
| `monoff` | Гасит монитор ПК через `SC_MONITORPOWER` без ухода в сон | без параметров |
| `screenshot` / `lock` / `sleep` | Скриншот, блокировка или сон Windows | без параметров |

## Благодарности и внешние компоненты

Проект объединяет готовые open-source инструменты и UX-идеи других проектов с GitHub:

| Компонент | Репозиторий | Лицензия | Назначение |
|---|---|---|---|
| **LibreHardwareMonitorLib** | [LibreHardwareMonitor/LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | MPL-2.0 | Аппаратные сенсоры CPU, GPU, RAM, SuperIO, NVMe/SATA и сети |
| **Intel PresentMon** | [GameTechDev/PresentMon](https://github.com/GameTechDev/PresentMon) | MIT | ETW-захват кадров, FPS, `1%`/`0.1% Low` и время кадра |
| **Webview Kiosk** | [nktnet1/webview-kiosk](https://github.com/nktnet1/webview-kiosk) | AGPL-3.0 | Полноэкранный Android-клиент без системных рамок |
| **GeoGebra Classic 5** | [geogebra/geogebra](https://github.com/geogebra/geogebra) | GPL / Freeware | Ввод формул, 2D/3D-графики и символьная алгебра |
| **Qalculate!** | [Qalculate/qalculate-qt](https://github.com/Qalculate/qalculate-qt) | GPL-2.0+ | Калькулятор с формулами, валютами и единицами измерения |
| **FFmpeg** | [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds) | GPL-3.0 | Захват экрана (`gdigrab` + `h264_nvenc`) с макропада |

Идеи раскладки и функций: [SpareScreen](https://github.com/gustacassel/SpareScreen) (таблица процессов и веб-телеметрия), [MoBro](https://github.com/ModBros) и [InfoPanel](https://github.com/habibrehmansg/infopanel) (переключаемые режимы обзора), [TilePad](https://github.com/TilePad/tilepad-desktop) и [DroidDeck](https://github.com/ggfto/DroidDeck) (StreamDeck по USB), [Hardware-status-on-mobile](https://github.com/CrisWorking/Hardware-status-on-mobile) и [LibreHardwareMonitor-custom-web-templates](https://github.com/jarekmachaj/LibreHardwareMonitor-custom-web-templates).

## Лицензия и поддержка

Код проекта распространяется под лицензией **MIT** (см. [LICENSE](LICENSE)). Сторонние компоненты сохраняют свои лицензии.

Участие в проекте описано в [CONTRIBUTING.md](CONTRIBUTING.md), политика безопасности в [SECURITY.md](SECURITY.md). Вопросы и ошибки: [GitHub Issues](https://github.com/Faferer/android-pc-deck/issues). Поддержать: [Boosty](https://boosty.to/faferer).
