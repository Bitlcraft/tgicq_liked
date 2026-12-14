<div align="center">

# ICQ 6 — 原生 Windows Telegram 桌面客户端

[English](README.md) · [Русский](README.ru.md) · **简体中文** · [Español](README.es.md)

[![.NET 10](https://img.shields.io/badge/.NET-10.0--windows-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![WPF](https://img.shields.io/badge/UI-Pure%20WPF%20%2B%20Boxely-2EA44F)](#技术栈与架构)
[![WTelegramClient](https://img.shields.io/badge/MTProto-WTelegramClient%204.4-0088CC)](https://github.com/wiz0u/WTelegramClient)

基于原版 **ICQ 6** 窗口边框、`.box`/`.dtd` 界面描述、矢量 SWF 花朵图标与经典提示音方案 (`Default/Scheme.xml`) 打造的原生 Windows Telegram 客户端——**100% 纯 C# (.NET 10 + WPF + Win32 / Media Foundation)**，**零 WebView2 / Electron / Chromium / 外部 FFmpeg 依赖**。

</div>

---

## 📸 界面截图

| 联系人列表与全局搜索 | 聊天窗口、聚合相册与语音录制 | 极简无边框图片/视频查看器 |
| :---: | :---: | :---: |
| ![联系人列表](docs/screenshots/01_main_contacts.png) | ![聚合相册与语音按钮](docs/screenshots/02_chat_album_voice.png) | ![极简媒体查看器](docs/screenshots/03_lightbox_viewer.png) |

| ICQ 6 风格设置窗口 | 二维码与两步验证登录 |
| :---: | :---: |
| ![设置界面](docs/screenshots/04_preferences_icq6.png) | ![二维码登录](docs/screenshots/05_login_qr.png) |

---

## ✨ 核心功能

- **原汁原味的 ICQ 6 多窗口界面**: `MainWindow`（支持屏幕边缘停靠）、多标签可拆分的 `MsgSessionWindow`、经典右下角气泡弹窗 `ToasterWindow`、音视频通话窗口 `AvSessionWindow`、群成员详情 `ChatInfoWindow` 与系统托盘图标 `DesktopTrayController`。
- **持久化 Telegram 全局搜索**: 支持本地对话过滤与全局搜索未订阅的公开频道、超级群组和机器人（`Contacts_Search` + `Contacts_ResolveUsername`），实时推送不会覆盖搜索结果，并提供一键 `+ Вступить`（加入/订阅）按钮。
- **消息相册分组 (`grouped_id`)**: 同一组发送的多张图片或视频自动合并为单条拼图消息，支持实时合并、整组转发/删除以及相册内左右切换预览。
- **极简图片与视频查看器 (`MediaLightboxWindow`)**:
  - 纯净无冗余界面，仅展示图片/视频本身：
  - **`空格键`** 或 **左键点击视频本体** — 暂停 / 恢复播放
  - **`Escape`** 或 **左键点击图像/视频外的空白背景** — 退出查看器
  - **`←` / `→` 方向键** — 在相册多个媒体间切换
- **语音录制与原生 `.ogg` (Opus) 播放**: 发送按钮正上方内置 `🎙 Голос` 录音按钮（WinMM `waveIn` 44.1 kHz 16-bit PCM WAV + 63 字节波形），配合纯 C# `OggOpusToWebmRemuxer` 与 Windows Media Foundation 在选定输出设备上播放。
- **原生动画迷你引擎**: 自研矢量 `.tgs` Lottie 渲染器 (`LottieTgsControl`) 与基于 Media Foundation (`IMFSourceReader`) / WIC 的 `.mp4` GIF / `.webm` 视频贴纸播放器 (`AnimatedVideoControl`)。
- **ICQ 6 设置与网络**: Windows 开机自启 (`--minimized`)、**SOCKS5 / HTTP CONNECT / MTProto** 代理与连通性测试、麦克风实时电平测试、输入输出音箱与 DirectShow 摄像头选择、隐身已读模式。
- **单实例会话保护**: 通过 `Mutex` 与 `EventWaitHandle` 防止多开竞争损坏 `WTelegram.session`。

---

## 🛠️ 技术栈与架构

| 模块 | 实现技术 |
| :--- | :--- |
| **桌面框架** | .NET 10 (`net10.0-windows`)、WPF、Windows Forms (`NotifyIcon`) |
| **Telegram 协议** | WTelegramClient (`4.4.13`) + `UpdateManager` |
| **皮肤与图标** | `BoxelyEngine`、`BoxelyNinePatch`、`SwfFlowerControl` (`icq6_flower.swf`) |
| **多媒体与动画** | `LottieTgsControl`、`AnimatedVideoControl`、`MediaFoundationInterop`、`OggOpusToWebmRemuxer`、`VoiceRecorderService` |
| **设备与网络** | `MediaDevicesHelper` (WASAPI / WinMM / DirectShow)、`ProxyConnector` (SOCKS5 / HTTP CONNECT / MTProto) |

---

## 🚀 本地构建与运行

```powershell
Copy-Item .env.example .env
# 在 .env 中填入 TG_API_ID 和 TG_API_HASH
dotnet test tests\ICQ6Telegram.Tests\ICQ6Telegram.Tests.csproj
dotnet publish src\ICQ6Telegram\ICQ6Telegram.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
.\dist\ICQ6Telegram.exe --smoke-test
```
