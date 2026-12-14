<div align="center">

# ICQ 6 — Нативный клиент Telegram для Windows

[English](README.md) · **Русский** · [简体中文](README.zh-CN.md) · [Español](README.es.md)

[![.NET 10](https://img.shields.io/badge/.NET-10.0--windows-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![WPF](https://img.shields.io/badge/UI-Pure%20WPF%20%2B%20Boxely-2EA44F)](#стек-и-архитектура)
[![WTelegramClient](https://img.shields.io/badge/MTProto-WTelegramClient%204.4-0088CC)](https://github.com/wiz0u/WTelegramClient)

Полноценный десктопный клиент Telegram с аутентичным интерфейсом **ICQ 6** (оригинальные окна, 9-slice рамки, векторный цветок SWF, `.box`/`.dtd` разметка и звуковые схемы `Default/Scheme.xml`), написанный **полностью на чистом C# (.NET 10 + WPF + Win32/Media Foundation)** — **без WebView2, браузеров, Node.js и внешних бинарников FFmpeg**.

</div>

---

## 📸 Скриншоты интерфейса

| Список контактов и поиск | Чат, группировка альбомов и запись голоса | Минималистичный просмотр фото и видео |
| :---: | :---: | :---: |
| ![Список контактов ICQ 6](docs/screenshots/01_main_contacts.png) | ![Окно чата с альбомом и записью голоса](docs/screenshots/02_chat_album_voice.png) | ![Просмотрщик фото и видео](docs/screenshots/03_lightbox_viewer.png) |

| Настройки в стиле ICQ 6 | Вход по QR-коду и 2FA |
| :---: | :---: |
| ![Настройки ICQ 6](docs/screenshots/04_preferences_icq6.png) | ![Авторизация по QR](docs/screenshots/05_login_qr.png) |

---

## ✨ Основные возможности

- **Многооконный нативный интерфейс ICQ 6**:
  - Главное окно списка контактов `MainWindow` (`268×610` с прикреплением к краю экрана), многовкладочный и открепляемый чат `MsgSessionWindow`, всплывающие уведомления `ToasterWindow`, окно звонков `AvSessionWindow`, карточка участников и информации `ChatInfoWindow`, мигающая иконка в трее Windows (`DesktopTrayController`).
  - Оригинальные 9-slice границы с очисткой ореолов (`BoxelyNinePatch`), словари `.dtd`, звуковая схема `Scheme.xml` (`IncomingIM`, `IncomingChat`, `IncomingCall`, `UserSignIn`, `OutgoingIM`, `FileTransferDone`) с подавлением уведомлений в замученных чатах/каналах, наборы смайликов «Колобки ICQ».
- **Глобальный поиск Telegram без потери результатов**:
  - Локальная фильтрация + глобальный поиск (`Contacts_Search` и `Contacts_ResolveUsername`) с отображением каналов, групп и ботов, на которые вы ещё не подписаны. Найденные результаты не сбрасываются при фоновых обновлениях чатов, а при открытии нового канала/группы доступна кнопка `+ Вступить`.
- **Группировка медиа-альбомов (`grouped_id`)**:
  - Несколько фото и видео из одного поста объединяются в единую плитку-мозаику (2 колонки, макет 1+2 для 3 вложений, 3 колонки для 5–10 вложений) внутри одного сообщения с общим текстом, реакциями, просмотрами, пересылкой и удалением всего альбома целиком.
- **Минималистичный просмотрщик фото и видео (`MediaLightboxWindow`)**:
  - Никакого лишнего UI — только само изображение или видео на тёмном полупрозрачном фоне:
    - **`Пробел`** или **ЛКМ по самому видео** — пауза / продолжение воспроизведения
    - **`Escape`** или **ЛКМ по пустой области вокруг изображения/видео** — мгновенный выход
    - **Стрелки `←` / `→`** — перелистывание внутри группового альбома
- **Запись и проигрывание голосовых сообщений**:
  - Кнопка `🎙 Голос` прямо над `Отправить` записывает звук с выбранного микрофона через WinMM `waveIn` (44.1 кГц 16-bit PCM WAV + 63-байтная волна Telegram).
  - Встроенное декодирование голосовых `.ogg` (Opus) выполняется собственным ремуксером `OggOpusToWebmRemuxer` + Windows Media Foundation прямо на выбранное устройство вывода.
- **Движок анимированных стикеров и GIF**:
  - Векторный Lottie-движок на WPF (`LottieTgsControl`) для `.tgs` и кастомных эмодзи (прекомпозиции, кривые Безье, `Polystar`, `TrimPaths`, `Repeaters`, линейные и радиальные градиенты, кубический easing).
  - Декодер `AnimatedVideoControl` (Windows Media Foundation `IMFSourceReader` + WIC GIF) для `.mp4` GIF и `.webm` стикеров.
- **Классические настройки ICQ 6 (`PreferencesWindow`)**:
  - Автозапуск при старте Windows (с опцией запуска свёрнутым в трей `--minimized`), **SOCKS5 / HTTP CONNECT / MTProto** прокси с проверкой связи, выбор микрофона (с индикатором уровня VU), динамиков и камеры, режим скрытого чтения (`Stealth`).
- **Надёжная защита сессии**:
  - Контроль единственного экземпляра (`Mutex` + `EventWaitHandle`) предотвращает повреждение `WTelegram.session` при повторном запуске и активирует уже открытое окно, а запуск делает 3 попытки возобновления сессии при сетевых сбоях.

---

## 🛠️ Стек и архитектура

| Модуль / Файл | Используемые технологии |
| :--- | :--- |
| **Платформа и UI** | **.NET 10 (`net10.0-windows`)**, **WPF**, **Windows Forms** (`NotifyIcon`), C# 13 |
| **Telegram MTProto** | **[WTelegramClient](https://github.com/wiz0u/WTelegramClient)** (`4.4.13`) + `UpdateManager` (`TelegramService`, `MediaPipeline`, `CallService`) |
| **Движок скина ICQ 6** | **`BoxelyEngine`**, **`BoxelyNinePatch`** (парсинг `.box`, `.dtd`, `Scheme.xml`, обрезка матовых ореолов) |
| **Векторный цветок** | **`SwfFlowerControl`** — конвертация фигур `icq6_flower.swf` в WPF `GeometryGroup` |
| **Движок `.tgs` (Lottie)** | **`LottieTgsControl`** — нативный C#-компилятор gzip/Lottie JSON с рендерингом на `DrawingContext` |
| **Видео и GIF движок** | **`AnimatedVideoControl`**, **`MediaFoundationInterop`** (`mfplat.dll` / `mfreadwrite.dll` COM `IMFSourceReader` + WIC) |
| **Звук и голос** | **`VoiceRecorderService`**, **`AudioPlaybackEngine`**, **`OggOpusToWebmRemuxer`** (`OggS` -> WebM `A_OPUS`), WinMM `waveIn`/`waveOut` |
| **Оборудование** | **`MediaDevicesHelper`** — WASAPI (`IMMDeviceEnumerator`), WinMM и DirectShow (`ICreateDevEnum`) |
| **Сеть и прокси** | **`ProxyConnector`** — чистая C#-реализация SOCKS5 (RFC 1929), HTTP `CONNECT` и MTProto |
| **Прочие утилиты** | **`MediaLightboxWindow`**, **`QrSvgEncoder`**, **`StrippedThumbDecoder`**, **`ClipboardMediaHelper`**, **`AutoStartHelper`** |

> Предыдущие прототипы (**v1** Python/Telethon/PySide6 и **v2** C#/WebView2/React) сохранены в папке [`archive/`](archive/).

---

## 🚀 Сборка и запуск

```powershell
# 1. Скопируйте шаблон переменных и впишите ключи с my.telegram.org
Copy-Item .env.example .env

# 2. Запуск автотестов
dotnet test tests\ICQ6Telegram.Tests\ICQ6Telegram.Tests.csproj

# 3. Сборка автономного однофайлового Release .exe в папку dist\
dotnet publish src\ICQ6Telegram\ICQ6Telegram.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist

# 4. Проверка офлайн-готовности (smoke test)
.\dist\ICQ6Telegram.exe --smoke-test

# 5. Запуск клиента (--minimized для запуска сразу в трей)
.\dist\ICQ6Telegram.exe
```

---

## ⚖️ Примечание

Клиент создан в ознакомительных и ностальгических целях как альтернативный клиент Telegram. Все оригинальные торговые марки и ресурсы оформления ICQ 6 принадлежат их правообладателям.
