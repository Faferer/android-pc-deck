<p align="center">
  <img src="assets/readme-banner.png" alt="Android PC Deck — мониторинг ПК и макропад по USB" width="100%">
</p>

<p align="center"><strong>Превращает старый Android-смартфон в полноэкранную SensorPanel и StreamDeck / Макропад по обычному USB-кабелю через ADB.</strong></p>
<p align="center">100% бесплатно и open-source · без подписок и облака · мониторинг железа 1 Гц · реальный FPS через PresentMon · медиаплеер и микшер Windows.</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-3b82f6?style=for-the-badge" alt="MIT License"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078d4?style=for-the-badge&logo=windows&logoColor=white" alt="Windows 10 / 11">
  <img src="https://img.shields.io/badge/Android-17%2B-3ddc84?style=for-the-badge&logo=android&logoColor=white" alt="Android">
  <img src="https://img.shields.io/badge/C%23-.NET%20Framework-512bd4?style=for-the-badge&logo=dotnet&logoColor=white" alt="C# .NET">
  <img src="https://img.shields.io/badge/Transport-USB%20%2F%20ADB-0ea5e9?style=for-the-badge" alt="USB / ADB">
  <img src="https://img.shields.io/badge/PWA-offline-16a34a?style=for-the-badge" alt="Offline PWA">
</p>

<p align="center">
  <a href="https://boosty.to/faferer"><img src="https://img.shields.io/badge/Boosty-%D0%9F%D0%BE%D0%B4%D0%B4%D0%B5%D1%80%D0%B6%D0%B0%D1%82%D1%8C-F15F2C?style=for-the-badge&logo=boosty&logoColor=white" alt="Boosty"></a>
  <a href="https://github.com/Faferer/android-pc-deck/issues/new/choose"><img src="https://img.shields.io/badge/%F0%9F%90%9B_Issue-334155?style=for-the-badge&logo=github&logoColor=white" alt="Issue"></a>
</p>

> **Создано и протестировано** на OnePlus Nord CE 5G (LineageOS 24 / Android 17, 2400×1080) + Windows 11 (`Ryzen 7 9800X3D`, `RTX 4080`, `ASRock X870`).

## Содержание

- [Для чего это годится](#для-чего-это-годится)
- [Основные возможности](#основные-возможности)
- [Требования](#требования)
- [Структура репозитория](#структура-репозитория)
- [Быстрый старт](#быстрый-старт)
- [Настройка кнопок макропада](#настройка-кнопок-макропада-macro-actionsjson)
- [Что откуда взято и на чём базируется](#что-откуда-взято-и-на-чём-базируется-credits--inspiration)
- [Лицензия](#лицензия)

## Для чего это годится

- **Настольная док-станция 24/7 у монитора:** телефон всегда на проводе (питание + данные по одному USB-кабелю без нагрузки на Wi-Fi).
- **Мониторинг железа в реальном времени (1 Гц):** CPU (общая загрузка, по потокам, `Tctl/Tdie`, `CCD1`, питание, частота), GPU (загрузка, `Core`/`Hot Spot`/`Memory Junction`, питание, частоты, VRAM, кулеры), RAM и DIMM-температуры, диски (S.M.A.R.T., температура, ресурс Life %, чтение/запись), сеть, обороты вентиляторов платы и живые процессы.
- **Игровой режим с реальным FPS (ETW):** текущий **FPS**, **1% Low**, **0.1% Low**, **Frametime (ms)** и имя активного приложения/API (`DX12`, `Vulkan`, `DXGI`) через **Intel PresentMon** — работает без оверлеев вроде RTSS.
- **Сенсорный макропад (StreamDeck):** 18 настраиваемых кнопок с группами, виброоткликом (`navigator.vibrate`), живым ползунком громкости Windows, системным mute микрофона, запуском умного калькулятора с конвертером валют **Qalculate!**, скриншотами, ножницами и выключением монитора в 1 тап.

## Основные возможности

- **Медиа-плеер + поприложенческий аудио-микшер (SMTC + CoreAudio):**
  - Вкладка **«Медиа»** показывает обложку альбома, название трека, исполнителя, источник (`Spotify`, `LibreWolf`, `Chrome` и др.), интерактивную полосу перемотки, управление `⏮ ▶/⏸ ⏭`, дату/время и реальный % и температуру батареи телефона по ADB.
  - Переключатель **🎛️ Микшер** прямо внутри вкладки открывает индивидуальные ползунки громкости и кнопки Mute для каждого открытого приложения в Windows (`IAudioSessionManager2`).
- **Скрипт для LibreWolf / Chrome ([pc-deck-yt.user.js](SensorServer/pc-deck-yt.user.js)):**
  - Подключается к `http://127.0.0.1:8090/api/yt` через **Violentmonkey / Tampermonkey** и добавляет на экран «Медиа» **отдельную громкость только вкладки YouTube / YT Music** (не трогая остальные вкладки браузера) и живые кнопки **👍 Лайк / 👎 Дизлайк**.
- **Управление телефоном и синхронный сон:**
  - При уходе ПК в сон или выключении (`SystemEvents.PowerModeChanged` / `SessionEnding`) телефон автоматически гасит экран (`KEYCODE_SLEEP`), а при включении/пробуждении ПК — просыпается (`KEYCODE_WAKEUP`) и возвращает панель.
  - В макропад можно выносить запуск любых Android-приложений на самом телефоне (`kind: "adb_app"`, например `All-in-One Calculator` и `Photomath`).
- **Запись экрана с телефона (FFmpeg NVENC):** кнопка **Запись экрана** позволяет выбрать любой из мониторов или все экраны сразу (`gdigrab` + `h264_nvenc` на RTX), а индикатор `● REC` в шапке останавливает запись с корректной финализацией `.mp4`.
- **Скроллящийся макропад (30+ кнопок):** первые 18 частых кнопок умещаются на первом экране, а ниже прокручиваются ссылки (`GitHub`, `YouTube`, `YT Music`, автоматический расчёт недели **Расписания ТПУ**, `Gmail`, маркетплейсы) и редкие команды (`Сон ПК`, `Микшер Windows`).
- **Настоящий Fullscreen (Kiosk):** работает внутри **Webview Kiosk** без адресной строки Chrome, статус-бара и кнопок навигации Android, с удержанием экрана включённым и автопереподключением.
- **Круговой горизонтальный свайп:** страницы пролистываются по кругу без тупиков (`Обзор ↔ Железо ↔ Диски и Сеть ↔ Процессы ↔ Макропад ↔ Обзор`).
- **3 переключаемых стиля вкладки «Обзор»** (сохраняются в `localStorage`):
  1. **Стандарт** — CPU (график + 16 потоков) + GPU (график + VRAM) + RAM + Сеть + Система.
  2. **Игровой (FPS)** — без сети и лишних процессов: крупный блок **FPS / 1% / 0.1% Low / Frametime** + график FPS + CPU/GPU загрузки и температуры + VRAM + RAM + самый горячий SSD.
  3. **Кольца** — 4 крупных круговых индикатора (`CPU`, `GPU`, `RAM`, `VRAM`) + сводка ключевых температур, FPS и реальных оборотов кулеров (`RPM`).
- **Честная фильтрация датчиков во вкладке «Железо»:** убраны залипающие PWM-регистры (`50%` на `Nuvoton NCT6686D`), неподключённые/зависшие пины (`-40°C`, `PCIe x1`, `M2 #1`), некорректные делители напряжений (`+12V = 40.32V`) и скачущие системные счётчики `D3D *`. Показываются только живые, проверенные датчики и реальные RPM вентиляторов.
- **Без перезапуска при настройке макросов:** изменения в `macro-actions.json` подхватываются автоматически.

## Требования

- **ПК:** Windows 10 / 11 x64, .NET Framework 4.x (в комплекте с Windows), права администратора для чтения сенсоров и ETW PresentMon.
- **Телефон:** Android с включённой отладкой по USB, браузер на Chromium WebView (для kiosk-режима — [Webview Kiosk](https://github.com/nktnet1/webview-kiosk)).
- **Платформенные инструменты:** Android Platform Tools (`adb`), [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), [PresentMon](https://github.com/GameTechDev/PresentMon). Опционально: [Qalculate!](https://github.com/Qalculate/qalculate-qt), [FFmpeg](https://github.com/BtbN/FFmpeg-Builds) (NVENC), [GeoGebra](https://github.com/geogebra/geogebra).

> [!NOTE]
> Скрипты в `startup/` содержат пути текущей установки (`E:\Android\tools\...`). Если у вас другая раскладка папок, поправьте `$adb`, `$server`, `$dir` и `%SRC%`/`%DST%` в `startup\*.cmd` / `*.ps1`.

## Структура репозитория

- `SensorServer/` — исходный код C#-сервера (`SensorServer.cs`), веб-интерфейс (`index.html`, `macro.html`), PWA-манифест (`manifest.json`, `sw.js`, `icon.svg`) и дефолтный конфиг кнопок (`macro-actions.json`).
- `startup/` — скрипты сборки, запуска с повышенными правами (нужны LHM и PresentMon) и USB-watchdog (`rebuild.cmd`, `elevate.cmd`, `elevate.ps1`, `watchdog.ps1`, `start-watchdog.vbs`).
- `apk/kiosk-settings.json` — готовый JSON-пресет настроек для **Webview Kiosk** (тёмная тема, скрытая адресная строка, `ALWAYS_ON` immersive, ландшафт `ROTATION_90`, `keep_screen_on`, вибрация).
- `assets/readme-banner.png` — баннер для README.

## Быстрый старт

1. **Зависимости на ПК** (кладутся в локальные папки, в git не коммитятся):
   - Скачайте релиз [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases) и распакуйте в `LibreHardwareMonitor\`.
   - Скачайте `PresentMon-*-x64.exe` из [PresentMon Releases](https://github.com/GameTechDev/PresentMon/releases) и положите как `LibreHardwareMonitor\PresentMon.exe`.
   - *(Опционально для кнопки калькулятора)* Распакуйте портативный [Qalculate!](https://github.com/Qalculate/qalculate-qt/releases) в `Qalculate\qalculate\qalculate-qt.exe`.
   - Установите [Android Platform Tools (`adb`)](https://developer.android.com/tools/releases/platform-tools) (в скриптах по умолчанию `E:\Android\platform-tools\adb.exe`).

2. **Сборка и автозапуск на Windows:**
   - Запустите `startup\elevate.cmd` (создаст задачу планировщика `"PC Monitor Sensors"` с правами администратора — нужно для датчиков CPU и ETW PresentMon).
   - Соберите и перезапустите сервер: `startup\rebuild.cmd`.
   - Запустите `startup\start-watchdog.vbs` — он следит за сервером и автоматически пробрасывает `adb reverse tcp:8090 tcp:8090` при подключении телефона.

3. **Настройка Android-телефона:**
   - Включите **Отладку по USB** (и при желании *Не выключать экран при зарядке*: `adb shell settings put global stay_on_while_plugged_in 7`).
   - Установите APK **Webview Kiosk** с [GitHub Releases](https://github.com/nktnet1/webview-kiosk/releases).
   - На Android 17+ разрешите локальную сеть: `adb shell pm grant uk.nktnet.webviewkiosk android.permission.ACCESS_LOCAL_NETWORK`.
   - Загрузите `apk/kiosk-settings.json` на телефон и импортируйте его в **Webview Kiosk → Settings → Import** (или откройте `http://127.0.0.1:8090/` и нажмите **Lock** в меню).

Проверить сервер в браузере ПК: `http://127.0.0.1:8090/`, сырые данные: `http://127.0.0.1:8090/data.json`.

## Настройка кнопок макропада (`macro-actions.json`)

Пример элементов:
- `"kind": "key"` — эмуляция комбинаций клавиш (`"Win+Shift+S"`, `"MediaPlayPause"`, `"Win+V"`, `"Ctrl+Shift+M"`, `"F13"` и т.д.);
- `"kind": "run"` — запуск программ и URI (`"taskmgr.exe"`, `"ms-settings:apps-volume"`, `"E:\\Android\\tools\\Qalculate\\qalculate\\qalculate-qt.exe"`);
- `"kind": "cmd"` — скрытый запуск консольной команды;
- `"kind": "vol"` / `"mic"` — управление громкостью и системным mute микрофона через CoreAudio;
- `"kind": "adb_app"` — запуск Android-приложения на телефоне по имени пакета (`"all.in.one.calculator"`, `"com.microblink.photomath"`);
- `"kind": "monoff"` — мгновенное выключение монитора ПК без ухода в сон (`SC_MONITORPOWER`);
- `"kind": "screenshot"` / `"lock"` / `"sleep"`.

## Что откуда взято и на чём базируется (Credits & Inspiration)

Проект не пытается заново изобретать драйверы и системные утилиты — он объединяет проверенные open-source компоненты и лучшие UX-идеи сообщества.

### Внешние open-source компоненты

| Компонент | Автор / Репозиторий | Лицензия | Зачем используется |
|---|---|---|---|
| **LibreHardwareMonitorLib** | [LibreHardwareMonitor/LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | MPL-2.0 | Чтение аппаратных сенсоров CPU, GPU, RAM, SuperIO, NVMe/SATA и сети на Windows (включая `PawnIOLib` для Ryzen). |
| **Intel PresentMon** | [GameTechDev/PresentMon](https://github.com/GameTechDev/PresentMon) | MIT | Захват ETW-событий кадров на Windows и расчёт реального **FPS**, **1% Low**, **0.1% Low** и **Frametime** без оверлеев. |
| **Webview Kiosk** | [nktnet1/webview-kiosk](https://github.com/nktnet1/webview-kiosk) | AGPL-3.0 | Полноэкранный Android-клиент поверх Chromium WebView с Immersive Mode, блокировкой ориентации и `Keep Screen On`. |
| **GeoGebra Classic 5** | [geogebra/geogebra](https://github.com/geogebra/geogebra) | GPL / Freeware | Бесплатный (без подписок) математический пакет с визуальным вводом формул/дробей, графиками 2D/3D и символьной алгеброй (CAS). |
| **Qalculate!** | [Qalculate/qalculate-qt](https://github.com/Qalculate/qalculate-qt) | GPL-2.0+ | Умный калькулятор с естественным вводом формул, конвертером валют и единиц измерения (доступен в группе `Редкое`). |
| **FFmpeg** | [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds) | GPL-3.0 | Захват и аппаратное кодирование записи экрана (`gdigrab` + `h264_nvenc`) по кнопкам с макропада. |

### Идеи UX и архитектуры из GitHub-проектов

- **[SpareScreen](https://github.com/gustacassel/SpareScreen)** — идея вывода живой таблицы топ-процессов (CPU/RAM) и веб-телеметрии поверх LibreHardwareMonitor на старый смартфон.
- **[MoBro (ModBros)](https://github.com/ModBros)** и **[InfoPanel](https://github.com/habibrehmansg/infopanel)** — концепция переключаемых тем/режимов обзора (карточки со спарклайнами, отдельный игровой FPS-вид, кольцевые индикаторы).
- **[TilePad](https://github.com/TilePad/tilepad-desktop)** и **[DroidDeck](https://github.com/ggfto/DroidDeck)** — тактильный StreamDeck по USB/ADB с группировкой кнопок, цветовой кодировкой и ползунком громкости.
- **[Hardware-status-on-mobile](https://github.com/CrisWorking/Hardware-status-on-mobile)** и **[LibreHardwareMonitor-custom-web-templates](https://github.com/jarekmachaj/LibreHardwareMonitor-custom-web-templates)** — подходы к компактной горизонтальной вёрстке под экраны смартфонов.

## Лицензия

Код проекта распространяется по лицензии **MIT** — см. [LICENSE](LICENSE).
Сторонние компоненты распространяются под своими лицензиями (см. таблицу выше).
