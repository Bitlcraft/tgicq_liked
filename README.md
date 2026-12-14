<div align="center">

# ICQ 6 — Native Telegram Desktop Client

**English** · [Русский](README.ru.md) · [简体中文](README.zh-CN.md) · [Español](README.es.md)

[![.NET 10](https://img.shields.io/badge/.NET-10.0--windows-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![WPF](https://img.shields.io/badge/UI-Pure%20WPF%20%2B%20Boxely-2EA44F)](#architecture--tech-stack)
[![WTelegramClient](https://img.shields.io/badge/MTProto-WTelegramClient%204.4-0088CC)](https://github.com/wiz0u/WTelegramClient)
[![License](https://img.shields.io/badge/Zero%20Browser-No%20WebView2%20%2F%20Electron-blue)](#architecture--tech-stack)

A full-featured native Windows Telegram desktop client dressed in authentic **ICQ 6** windows, skins, vector SWF flowers, Boxely `.box`/`.dtd` themes, and sound schemes (`Default/Scheme.xml`) — written completely in **pure C# (.NET 10 + WPF + Win32/Media Foundation)** with **no embedded Chromium/WebView2 or external FFmpeg binaries**.

</div>

---

## 📸 Interface Screenshots

| Contact List & Search | Chat, Grouped Albums & Voice Recording | Minimalist Photo/Video Lightbox |
| :---: | :---: | :---: |
| ![ICQ 6 Contact List](docs/screenshots/01_main_contacts.png) | ![Chat Window with Grouped Album & Voice](docs/screenshots/02_chat_album_voice.png) | ![Minimalist Media Viewer](docs/screenshots/03_lightbox_viewer.png) |

| Authentic ICQ 6 Preferences | QR & 2FA Authentication |
| :---: | :---: |
| ![ICQ 6 Preferences](docs/screenshots/04_preferences_icq6.png) | ![QR Code Login](docs/screenshots/05_login_qr.png) |

---

## ✨ Key Features

- **Authentic Multi-Window ICQ 6 Desktop UI**:
  - `MainWindow` (`268×610`, left/right edge docking), tabbed & detachable `MsgSessionWindow` chat windows, classic `ToasterDlg` popup notifications, `AvSessionWindow` for audio/video calls, `ChatInfoWindow` for members & channel info, and a pulsing system tray icon (`DesktopTrayController`).
  - Uses original ICQ 6 `.png` chrome/borders (`BoxelyNinePatch`) with matte halo cleanup, `.dtd` localization strings, `.box` window geometry, classic Kolobok emoticon packs, and classic ICQ sound notifications (`IncomingIM`, `IncomingChat`, `IncomingCall`, `UserSignIn`, `OutgoingIM`, `FileTransferDone`) with smart mute suppression for muted chats/channels.
- **Persistent Global Telegram Search**:
  - Instant local filtering plus full Telegram global search (`Contacts_Search` + `Contacts_ResolveUsername`) showing unsubscribed public channels, supergroups, users, and bots — preserved cleanly across incoming live updates, with one-click `+ Вступить` (`Join`) when opening unsubscribed public chats.
- **Grouped Albums (`grouped_id`)**:
  - Multi-photo and video albums collapse into a single Telegram-style mosaic post (2-column, 3-tile hero layout, or 3-column grid), including live incoming album merging, full-album forwarding/deletion, and album lightbox navigation.
- **Distraction-Free Photo & Video Viewer (`MediaLightboxWindow`)**:
  - Clean full-screen translucent backdrop displaying only the photo or video itself:
    - **`Space`** or **Left-Click directly on the video** — Pause / Resume playback
    - **`Escape`** or **Left-Click on empty space outside the media** — Close viewer
    - **`Left` / `Right` arrows** — Browse items inside grouped albums
- **Voice Message Recording & Native Ogg/Opus Playback**:
  - Dedicated `🎙 Голос` recording button directly above `Отправить` using WinMM `waveIn` (44.1 kHz 16-bit PCM WAV + 63-byte Telegram waveform), paired with `OggOpusToWebmRemuxer` + Windows Media Foundation playback to your chosen output device.
- **Native Animated Stickers & GIF Engine**:
  - Custom GPU-accelerated WPF vector Lottie renderer (`LottieTgsControl`) for `.tgs` stickers & custom emojis (Precomps, Bezier paths, Ellipses, Polystars, TrimPaths, Repeaters, Linear/Radial gradients, cubic Bezier easing).
  - Native Windows Media Foundation (`IMFSourceReader`) + WIC frame engine (`AnimatedVideoControl`) for `.mp4` GIFs and transparent `.webm` video stickers.
- **ICQ 6 Preferences Window (`PreferencesWindow`)**:
  - Windows startup autostart (`--minimized` tray option), **SOCKS5 / HTTP CONNECT / MTProto** proxy configuration with connection test, microphone VU monitor, audio input/output & camera selection (WASAPI + WinMM + DirectShow), stealth read mode, and live font/sound customization.
- **Reliable Session & Single-Instance Protection**:
  - Single-instance `Mutex` + `EventWaitHandle` wakes the existing window instead of racing on `WTelegram.session`, with transient reconnect retries on startup and encrypted credential loading via `.env`.

---

## 🛠️ Architecture & Technologies Used

| Layer / File | Technology & Role |
| :--- | :--- |
| **Runtime & UI** | **.NET 10 (`net10.0-windows`)**, **WPF** (`PresentationFramework`), **WinForms** (`NotifyIcon`), C# 13 |
| **Telegram MTProto** | **[WTelegramClient](https://github.com/wiz0u/WTelegramClient)** (`4.4.13`) + `UpdateManager` (`TelegramService`, `MediaPipeline`, `CallService`) |
| **ICQ 6 Skin Engine** | Custom **`BoxelyEngine`** & **`BoxelyNinePatch`** parsing ICQ `.box` XML specs, `.dtd` strings, and `Scheme.xml` sound sets |
| **Vector SWF Flower** | **`SwfFlowerControl`** converting `icq6_flower.swf` vector shapes natively into WPF geometries |
| **Lottie `.tgs` Engine** | **`LottieTgsControl`** — pure C# GZip + Lottie JSON compiler supporting precomps, trim paths, gradients, and Bezier easing |
| **Video/GIF Mini Engine** | **`AnimatedVideoControl`** + **`MediaFoundationInterop`** (`mfplat.dll` / `mfreadwrite.dll` `IMFSourceReader` COM interop + WIC `GifBitmapDecoder`) |
| **Audio & Voice Notes** | **`VoiceRecorderService`**, **`AudioPlaybackEngine`**, **`OggOpusToWebmRemuxer`** (RFC 3533/7845 `OggS` -> `A_OPUS` WebM), WinMM `waveIn`/`waveOut` |
| **Hardware Discovery** | **`MediaDevicesHelper`** — native WASAPI (`IMMDeviceEnumerator`) + WinMM audio + DirectShow (`ICreateDevEnum`) camera enumeration |
| **Networking / Proxy** | **`ProxyConnector`** — raw C# SOCKS5 (RFC 1929 auth), HTTP `CONNECT` tunnel, and Telegram MTProto URL connector |
| **Media & Helpers** | **`MediaLightboxWindow`**, **`QrSvgEncoder`** & **`QrMatrixControl`**, **`StrippedThumbDecoder`**, **`ClipboardMediaHelper`**, **`AutoStartHelper`** |

> The evolution from early prototypes (**v1** Python/Telethon/PySide6 and **v2** C#/WebView2/React) is preserved in [`archive/`](archive/).

---

## 🚀 Building & Running from Source

### Prerequisites
- Windows 10 / 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Telegram API credentials (`TG_API_ID` and `TG_API_HASH` from [my.telegram.org](https://my.telegram.org))

### Setup

```powershell
# 1. Configure Telegram API credentials
Copy-Item .env.example .env
# Edit .env and set TG_API_ID and TG_API_HASH

# 2. Run unit & WPF UI verification tests
dotnet test tests\ICQ6Telegram.Tests\ICQ6Telegram.Tests.csproj

# 3. Publish standalone single-file Release executable to dist\
dotnet publish src\ICQ6Telegram\ICQ6Telegram.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist

# 4. Run offline smoke check
.\dist\ICQ6Telegram.exe --smoke-test

# 5. Launch client (add --minimized to start in system tray)
.\dist\ICQ6Telegram.exe
```

---

## ⚖️ Disclaimer

This project is an educational third-party Telegram client inspired by classic ICQ 6 aesthetics. Original ICQ trademarks and visual/audio skin assets belong to their respective owners.
