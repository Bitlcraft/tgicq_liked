<div align="center">

# ICQ 6 — Cliente Nativo de Telegram para Windows

[English](README.md) · [Русский](README.ru.md) · [简体中文](README.zh-CN.md) · **Español**

[![.NET 10](https://img.shields.io/badge/.NET-10.0--windows-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![WPF](https://img.shields.io/badge/UI-Pure%20WPF%20%2B%20Boxely-2EA44F)](#arquitectura-y-tecnologías)
[![WTelegramClient](https://img.shields.io/badge/MTProto-WTelegramClient%204.4-0088CC)](https://github.com/wiz0u/WTelegramClient)

Cliente de escritorio nativo de Telegram para Windows con la interfaz clásica de **ICQ 6** (ventanas multiforma, bordes 9-slice, flor vectorial SWF, recursos `.box`/`.dtd` y sonidos `Default/Scheme.xml`) desarrollado en **C# puro (.NET 10 + WPF + Win32/Media Foundation)**, **sin WebView2, Electron ni ejecutables FFmpeg externos**.

</div>

---

## 📸 Capturas de Pantalla

| Lista de Contactos y Búsqueda | Chat, Álbumes Agrupados y Voz | Visor Minimalista de Foto/Video |
| :---: | :---: | :---: |
| ![Lista de Contactos](docs/screenshots/01_main_contacts.png) | ![Chat con Álbum y Voz](docs/screenshots/02_chat_album_voice.png) | ![Visor Minimalista](docs/screenshots/03_lightbox_viewer.png) |

| Preferencias Clásicas ICQ 6 | Inicio de Sesión QR y 2FA |
| :---: | :---: |
| ![Preferencias ICQ 6](docs/screenshots/04_preferences_icq6.png) | ![Login QR](docs/screenshots/05_login_qr.png) |

---

## ✨ Características Principales

- **Interfaz Multiventana Auténtica ICQ 6**: Ventana principal `MainWindow` con acoplamiento lateral, pestañas separables `MsgSessionWindow`, notificaciones emergentes `ToasterWindow`, llamadas `AvSessionWindow` e icono en la bandeja del sistema (`DesktopTrayController`).
- **Búsqueda Global Persistente**: Encuentra canales públicos, grupos y bots no suscritos en Telegram (`Contacts_Search` + `Contacts_ResolveUsername`) manteniendo los resultados intactos frente a eventos en tiempo real, con botón `+ Вступить` para suscribirse al instante.
- **Mensajes Agrupados (`grouped_id`)**: Agrupa álbumes multimedia de Telegram en una sola burbuja en cuadrícula con texto compartido, reacciones, reenvío y eliminación conjunta.
- **Visor Minimalista de Fotos y Videos (`MediaLightboxWindow`)**:
  - **`Espacio`** o **Clic izquierdo sobre el video** — Pausar / Reanudar
  - **`Escape`** o **Clic izquierdo en el área vacía exterior** — Cerrar visor
  - **`Flechas Izquierda/Derecha`** — Navegar entre elementos del álbum
- **Notas de Voz y Reproducción `.ogg` (Opus)**: Grabación directa con WinMM `waveIn` sobre el botón Enviar y decodificación nativa mediante `OggOpusToWebmRemuxer` + Windows Media Foundation hacia el dispositivo elegido.
- **Motor Nativo de Stickers y GIF**: Renderizador vectorial Lottie (`LottieTgsControl`) para `.tgs` y decodificador de video/GIF (`AnimatedVideoControl`) para `.mp4` / `.webm` / `.gif`.
- **Preferencias ICQ 6, Proxy y Autoinicio**: Soporte para arranque con Windows (`--minimized`), proxies **SOCKS5 / HTTP CONNECT / MTProto**, monitor de micrófono, altavoces y cámara web.

---

## 🛠️ Arquitectura y Tecnologías

- **.NET 10 (`net10.0-windows`)**, **WPF**, **Windows Forms (`NotifyIcon`)**, **WTelegramClient (`4.4.13`)**
- **BoxelyRuntime** (`BoxelyEngine`, `BoxelyNinePatch`, `SwfFlowerControl`, `LottieTgsControl`, `QrMatrixControl`)
- **Multimedia Windows** (`MediaFoundationInterop`, `AnimatedVideoControl`, `OggOpusToWebmRemuxer`, `VoiceRecorderService`, `MediaDevicesHelper` con WASAPI / WinMM / DirectShow)
- **Red y Sistema** (`ProxyConnector`, `AutoStartHelper`, protección de instancia única con `Mutex` + `EventWaitHandle`)

---

## 🚀 Compilación y Uso

```powershell
Copy-Item .env.example .env
# Configurar TG_API_ID y TG_API_HASH desde my.telegram.org
dotnet test tests\ICQ6Telegram.Tests\ICQ6Telegram.Tests.csproj
dotnet publish src\ICQ6Telegram\ICQ6Telegram.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
.\dist\ICQ6Telegram.exe --smoke-test
```
