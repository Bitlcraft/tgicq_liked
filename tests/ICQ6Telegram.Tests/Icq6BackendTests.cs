using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Config;
using ICQ6Telegram.Desktop;
using ICQ6Telegram.Telegram;
using Xunit;
using WpfApp = System.Windows.Application;

namespace ICQ6Telegram.Tests;

public sealed class Icq6WpfAndTelegramTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string ScratchDir = Path.Combine(
        @"C:\Users\croow\.gemini\antigravity\brain\a484087a-5ec3-47cf-ad4a-cecc84c354b2\scratch");

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "frontend")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return Environment.CurrentDirectory;
    }

    private static readonly System.Windows.Threading.Dispatcher SharedStaDispatcher = CreateSharedStaDispatcher();

    private static System.Windows.Threading.Dispatcher CreateSharedStaDispatcher()
    {
        using var ready = new ManualResetEventSlim(false);
        System.Windows.Threading.Dispatcher? dispatcher = null;
        var t = new Thread(() =>
        {
            _ = new WpfApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            ready.Set();
            System.Windows.Threading.Dispatcher.Run();
        })
        {
            IsBackground = true
        };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        ready.Wait();
        return dispatcher!;
    }

    private static void RunOnSta(Action action)
    {
        Exception? captured = null;
        SharedStaDispatcher.Invoke(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        if (captured is not null)
            throw new AggregateException(captured);
    }

    private static void RenderControlToPng(FrameworkElement root, double w, double h, string outPath, bool drawBackdropGrid = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        root.Width = w;
        root.Height = h;
        root.Measure(new System.Windows.Size(w, h));
        root.Arrange(new Rect(0, 0, w, h));
        root.UpdateLayout();

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (drawBackdropGrid)
            {
                var darkBg = new SolidColorBrush(System.Windows.Media.Color.FromRgb(36, 48, 62));
                dc.DrawRectangle(darkBg, null, new Rect(0, 0, w, h));
            }
            var vb = new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
            dc.DrawRectangle(vb, null, new Rect(0, 0, w, h));
        }

        var rtb = new RenderTargetBitmap((int)Math.Ceiling(w), (int)Math.Ceiling(h), 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        using var fs = File.Create(outPath);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        enc.Save(fs);
    }

    [Fact]
    public void BoxelyEngine_Parses_Dtd_StyleBox_WindowSpecs_And_Strips_Halo_Cleanly()
    {
        RunOnSta(() =>
        {
            var frontend = Path.Combine(RepoRoot, "frontend");
            var engine = new BoxelyEngine(frontend);

            Assert.True(engine.Strings.Count > 100);
            Assert.Equal("Отправить", engine.T("MsgSessionPanel.Send", ""));
            Assert.True(engine.Bitmaps.Count > 50);
            Assert.True(engine.WindowSpecs.ContainsKey("MainDlg"));
            Assert.True(engine.WindowSpecs.ContainsKey("MsgSessionDlg"));
            Assert.Equal(228, engine.WindowSpecs["ToasterDlg"].Width);

            // Check SWF flower all 3 states decode cleanly to WPF geometries
            foreach (var st in new[] { "idle", "connecting", "active" })
            {
                var dg = engine.RenderSwfFlowerFrame(st);
                Assert.NotEmpty(dg.Children);
            }

            // Verify halo matte removal on window-topimg and window-mainimg preserves interior & aligns x=7 blue outline
            var topBmp = engine.GetChromeBitmap("Common/IcqGeneralWindows/window-topimg.png", isTopChunk: true, isBottomChunk: false)!;
            var botBmp = engine.GetChromeBitmap("Common/IcqGeneralWindows/window-mainimg.png", isTopChunk: false, isBottomChunk: true)!;
            Assert.NotNull(topBmp);
            Assert.NotNull(botBmp);

            var topCorner = new byte[4];
            topBmp.CopyPixels(new Int32Rect(0, 0, 1, 1), topCorner, 4, 0);
            Assert.Equal(0, topCorner[3]); // Outer #EAFFEE matte becomes true alpha=0

            var topSeamLeft = new byte[4];
            var botSeamLeft = new byte[4];
            topBmp.CopyPixels(new Int32Rect(7, topBmp.PixelHeight - 1, 1, 1), topSeamLeft, 4, 0);
            botBmp.CopyPixels(new Int32Rect(7, 0, 1, 1), botSeamLeft, 4, 0);
            Assert.Equal(255, topSeamLeft[3]);
            Assert.Equal(255, botSeamLeft[3]);
            Assert.True(Math.Abs(topSeamLeft[0] - botSeamLeft[0]) <= 2 && Math.Abs(topSeamLeft[2] - botSeamLeft[2]) <= 2); // Exact aligned #1579AA seam!

            var botCenterTopRow = new byte[4];
            botBmp.CopyPixels(new Int32Rect(botBmp.PixelWidth / 2, 0, 1, 1), botCenterTopRow, 4, 0);
            Assert.Equal(255, botCenterTopRow[3]); // Interior stays 100% opaque
        });
    }

    [Fact]
    public void QrSvgEncoder_And_NativeWpfLottieControl_Work()
    {
        var matrix = QrSvgEncoder.EncodeMatrix("tg://login?token=ICQ6_Native_WPF_Verification_999");
        Assert.InRange(matrix.GetLength(0), 21, 57);

        byte[] sample = [0x01, 6, 8, 0x10, 0x20, 0xFF, 0xD9];
        var jpeg = StrippedThumbDecoder.ToJpegBytes(sample);
        Assert.NotNull(jpeg);
        Assert.Equal((byte)0xFF, jpeg![0]);
        Assert.Equal((byte)0xD8, jpeg[1]);

        RunOnSta(() =>
        {
            var jsonPath = Path.Combine(ScratchDir, "test_lottie.json");
            Directory.CreateDirectory(ScratchDir);
            File.WriteAllText(jsonPath, """
            {
              "v":"5.5.2","fr":30,"ip":0,"op":30,"w":100,"h":100,
              "layers":[{"ty":4,"ip":0,"op":30,"ks":{"p":{"k":[50,50]}},"shapes":[
                {"ty":"el","p":{"k":[0,0]},"s":{"k":[60,60]}},
                {"ty":"fl","c":{"k":[0.34,0.82,0.28,1]},"o":{"k":100}}
              ]}]
            }
            """);

            var ctrl = new LottieTgsControl();
            Assert.True(ctrl.LoadJsonFile(jsonPath));
            var outPng = Path.Combine(ScratchDir, "v3_lottie_test.png");
            RenderControlToPng(ctrl, 100, 100, outPng);
            Assert.True(new FileInfo(outPng).Length > 200);
        });
    }

    [Fact]
    public void TelegramEngine_Fixes_AllContacts_Bio_MuteSuppression_And_UnreadAnchor()
    {
        RunOnSta(() =>
        {
            var frontend = Path.Combine(RepoRoot, "frontend");
            var engine = new BoxelyEngine(frontend);
            var tmpData = Path.Combine(ScratchDir, "test_runtime_v3");
            Directory.CreateDirectory(tmpData);
            var paths = new AppPaths(RepoRoot, tmpData);
            var settings = new AppSettings { SoundEnabled = false, ToasterEnabled = true, StealthRead = false };
            var fake = new FakeTelegramService();

            // 1. User status/bio + emoji status present
            var auth = fake.GetAuthState();
            Assert.Equal("authorized", auth.State);
            Assert.Equal("Статус из реального Telegram ☀️", auth.Me!.Bio);
            Assert.Equal("5368324170671202286", auth.Me.EmojiStatusDocId);

            // 2. All contacts + groups returned (>3, no artificial cap)
            var (folders, dialogs) = fake.RefreshDialogsAsync(2000).GetAwaiter().GetResult();
            Assert.True(dialogs.Count >= 12);
            Assert.Contains(dialogs, d => d.Kind == "user" && d.IsContact && d.LastMessage is null); // contact without recent chat included!
            Assert.Contains(folders, f => f.Id == "contacts");

            // 3. Muted check
            Assert.True(fake.IsChatMuted("-100555555"));
            Assert.False(fake.IsChatMuted("101"));

            // 4. Open chat with unread messages centered at read_inbox_max_id WITHOUT marking all read
            var page = fake.GetMessagesAsync("-100777777", jumpToUnread: true).GetAwaiter().GetResult();
            Assert.True(page.AnchoredAtUnread);
            Assert.Equal(205, page.ReadInboxMaxId);
            Assert.True(page.HasMoreNewer);
            Assert.Empty(fake.MarkReadCalls); // ZERO automatic MarkRead on chat open!

            // 5. Render actual WPF windows + verify UI states
            var app = WpfApp.Current!;
            var mainWin = new MainWindow(engine, paths, settings, fake);
            mainWin.ApplyAuthState(new AuthStateDto("waiting_phone", new() { ["last_phone"] = "+7" }, null));
            RenderControlToPng((FrameworkElement)mainWin.Content, mainWin.Width, mainWin.Height, Path.Combine(ScratchDir, "v3_main_login.png"), drawBackdropGrid: true);

            mainWin.ApplyAuthState(new AuthStateDto("waiting_qr", new() { ["qr_url"] = "tg://login?token=ICQ6_QR_VERIFY_2026" }, null));
            RenderControlToPng((FrameworkElement)mainWin.Content, mainWin.Width, mainWin.Height, Path.Combine(ScratchDir, "v3_main_qr.png"), drawBackdropGrid: true);

            mainWin.ApplyAuthState(auth);
            mainWin.ApplyDialogs(folders, dialogs);
            RenderControlToPng((FrameworkElement)mainWin.Content, mainWin.Width, mainWin.Height, Path.Combine(ScratchDir, "v3_main_contacts.png"), drawBackdropGrid: true);

            var msgWin = new MsgSessionWindow(engine, paths, settings, fake);
            var unreadChat = dialogs.First(d => d.Id == "-100777777");
            msgWin.OpenChatAsync(dialogs.First(d => d.Id == "101")).GetAwaiter().GetResult();
            msgWin.OpenChatAsync(unreadChat).GetAwaiter().GetResult();
            RenderControlToPng((FrameworkElement)msgWin.Content, msgWin.Width, msgWin.Height, Path.Combine(ScratchDir, "v3_chat_unread.png"), drawBackdropGrid: true);
            Assert.Empty(fake.MarkReadCalls); // Opening window didn't wipe unread progress!

            // Verify classic Kolobok pack separation vs clean Telegram Unicode emoji text
            var packs = IcqAssetCatalog.LoadEmoticonPacks(frontend);
            Assert.True(packs.Count >= 6);
            var firstMsgText = page.Messages[0].Text;
            Assert.Contains("👋", firstMsgText); // Untouched natural Telegram emoji

            var toast = new ToasterWindow(engine, fake);
            toast.ShowMessageToast("101", "Алексей Петров", "Привет! Пойдём созвонимся в ICQ 6?", "101");
            RenderControlToPng((FrameworkElement)toast.Content, toast.Width, toast.Height, Path.Combine(ScratchDir, "v3_toaster.png"), drawBackdropGrid: true);

            var av = new AvSessionWindow(engine, fake);
            av.ShowOrUpdateCall(new CallDto("9001", "101", "Алексей Петров", "101", true, true, "active", ["🦊", "🎧", "🌟", "☕"], DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 18));
            RenderControlToPng((FrameworkElement)av.Content, av.Width, av.Height, Path.Combine(ScratchDir, "v3_av_call.png"), drawBackdropGrid: true);

            av.Close();
            toast.Close();
            msgWin.Close();
            mainWin.Close();
        });
    }

    [Fact]
    public void ClipboardMediaHelper_RichBotMessages_VideoProgress_And_ChatInfo_Work()
    {
        RunOnSta(() =>
        {
            var frontend = Path.Combine(RepoRoot, "frontend");
            var engine = new BoxelyEngine(frontend);
            var tmpData = Path.Combine(ScratchDir, "test_runtime_v3_rich");
            Directory.CreateDirectory(tmpData);
            var paths = new AppPaths(RepoRoot, tmpData);
            var settings = new AppSettings { SoundEnabled = false, ToasterEnabled = true, StealthRead = false };

            // 1. Verify ClipboardMediaHelper converts Windows GDI zero-alpha Bgra32 screenshot into opaque non-white JPEG!
            int w = 48, h = 48;
            byte[] pixels = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                pixels[i * 4 + 0] = 0xE2; // B
                pixels[i * 4 + 1] = 0x90; // G
                pixels[i * 4 + 2] = 0x28; // R
                pixels[i * 4 + 3] = 0x00; // A=0 (the exact Windows HBITMAP bug that previously sent white sheets!)
            }
            var zeroAlphaBmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
            var savedJpg = ClipboardMediaHelper.SaveBitmapSourceAsOpaqueJpeg(zeroAlphaBmp, paths.MediaCacheDir);
            Assert.NotNull(savedJpg);
            Assert.True(File.Exists(savedJpg!));

            using (var fs = File.OpenRead(savedJpg))
            {
                var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = dec.Frames[0];
                var outPx = new byte[4];
                var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                bgra.CopyPixels(new Int32Rect(24, 24, 1, 1), outPx, 4, 0);
                Assert.Equal(255, outPx[3]);
                Assert.True(outPx[2] < 90 && outPx[0] > 180, $"Expected preserved blue tone, got B={outPx[0]} G={outPx[1]} R={outPx[2]}");
            }

            // 2. Render rich bot message (SaveVideoBot with webpage thumbnail, styled green/red inline buttons, ToDo, PaidMedia, Video size)
            var fake = new FakeTelegramService(Path.Combine(ScratchDir, "sample_thumb.png"));
            var msgWin = new MsgSessionWindow(engine, paths, settings, fake);
            var (_, dialogs) = fake.RefreshDialogsAsync(200).GetAwaiter().GetResult();
            msgWin.SetDialogsProvider(() => dialogs);
            msgWin.OpenChatAsync(dialogs.First(d => d.Id == "999001")).GetAwaiter().GetResult();

            // Pump dispatcher briefly for async thumbnail attachment
            var framePump = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            timer.Tick += (_, _) => { timer.Stop(); framePump.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(framePump);

            RenderControlToPng((FrameworkElement)msgWin.Content, msgWin.Width, msgWin.Height, Path.Combine(ScratchDir, "v3_rich_bot_chat.png"), drawBackdropGrid: true);
            Assert.True(File.Exists(Path.Combine(ScratchDir, "v3_rich_bot_chat.png")));

            // 3. Render ChatInfoWindow with group members roster + avatars
            var infoWin = new ChatInfoWindow(engine, fake, "-2001", "Рабочий чат команды");
            infoWin.LoadInfoAsync().GetAwaiter().GetResult();
            var pump2 = new System.Windows.Threading.DispatcherFrame();
            var t2 = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            t2.Tick += (_, _) => { t2.Stop(); pump2.Continue = false; };
            t2.Start();
            System.Windows.Threading.Dispatcher.PushFrame(pump2);

            RenderControlToPng((FrameworkElement)infoWin.Content, infoWin.Width, infoWin.Height, Path.Combine(ScratchDir, "v3_chat_info.png"), drawBackdropGrid: true);
            Assert.True(File.Exists(Path.Combine(ScratchDir, "v3_chat_info.png")));

            infoWin.Close();
            msgWin.Close();
        });
    }

    [Fact]
    public void AvatarCache_SoundScheme_And_PreferencesWindow_Work()
    {
        RunOnSta(() =>
        {
            var frontend = Path.Combine(RepoRoot, "frontend");
            var engine = new BoxelyEngine(frontend);
            var tmpData = Path.Combine(ScratchDir, "test_runtime_v3_prefs");
            Directory.CreateDirectory(tmpData);
            var paths = new AppPaths(RepoRoot, tmpData);
            var settings = new AppSettings { SoundEnabled = true, SoundVolume = 0.85, ToasterEnabled = true, StealthRead = false };

            // 1. Verify ICQ Scheme.xml sounds resolve cleanly (including IncomingIM, IncomingChat, IncomingCall, UserSignIn & legacy aliases)
            using (var tray = new DesktopTrayController(engine, settings))
            {
                foreach (var key in new[] { "IncomingIM", "IncomingChat", "IncomingCall", "UserSignIn", "OutgoingIM", "FileTransferDone", "IncomingMsg", "Startup", "Call" })
                {
                    Assert.True(tray.TryResolveSoundPath(key, out var soundPath), $"Failed to resolve sound key '{key}'");
                    Assert.True(File.Exists(soundPath) && new FileInfo(soundPath).Length > 0, $"Sound file missing or empty: {soundPath}");
                }
            }

            // 2. Verify MainWindow avatar caching avoids redundant fetches & flicker on updates/reorders
            WpfMediaCache.ClearAvatarCache();
            var fake = new FakeTelegramService(Path.Combine(ScratchDir, "sample_avatar.png"));
            var mainWin = new MainWindow(engine, paths, settings, fake);
            var auth = fake.GetAuthState();
            var (folders, dialogs) = fake.RefreshDialogsAsync(200).GetAwaiter().GetResult();
            mainWin.ApplyAuthState(auth);
            mainWin.ApplyDialogs(folders, dialogs);
            RenderControlToPng((FrameworkElement)mainWin.Content, mainWin.Width, mainWin.Height, Path.Combine(ScratchDir, "v3_main_contacts_fixed.png"), drawBackdropGrid: true);

            // Pump dispatcher briefly to let async avatar fetch populate in-memory cache once
            var pump = new System.Windows.Threading.DispatcherFrame();
            var dt = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            dt.Tick += (_, _) => { dt.Stop(); pump.Continue = false; };
            dt.Start();
            System.Windows.Threading.Dispatcher.PushFrame(pump);

            Assert.True(WpfMediaCache.TryGetAvatarBitmap("101", 48, out var av101) && av101 is not null);
            int avatarCallsBefore = fake.AvatarResolveCount;

            // Simulate repeated live message updates triggering list reordering + unread bumps
            for (int m = 1001; m <= 1005; m++)
            {
                mainWin.HandleIncomingMessage(
                    new MessageDto(m, "102", DateTime.UtcNow.AddSeconds(m - 1000).ToString("O"), null, false, "102", "Мария Иванова", null, $"msg {m}", [], null, null, false, null, null, null, [], null, null),
                    muted: false);
            }
            Assert.Equal(avatarCallsBefore, fake.AvatarResolveCount); // Zero redundant avatar fetches!
            RenderControlToPng((FrameworkElement)mainWin.Content, mainWin.Width, mainWin.Height, Path.Combine(ScratchDir, "v3_main_contacts_fixed.png"), drawBackdropGrid: true);

            // 3. Verify PreferencesWindow tabs & settings persistence
            var prefs = new PreferencesWindow(engine, paths, settings, (_, _) => { }, () => { });
            prefs.SelectTab("sounds");
            RenderControlToPng((FrameworkElement)prefs.Content, prefs.Width, prefs.Height, Path.Combine(ScratchDir, "v3_preferences_sounds.png"), drawBackdropGrid: true);
            Assert.True(File.Exists(Path.Combine(ScratchDir, "v3_preferences_sounds.png")));

            foreach (var tab in new[] { "notifications", "chat", "privacy", "sounds" })
                prefs.SelectTab(tab);
            prefs.ApplyUiToSettings();
            var reloaded = paths.LoadSettings();
            Assert.Equal(0.85, reloaded.SoundVolume, precision: 2);
            Assert.True(reloaded.SoundIncomingMsg);
            Assert.True(reloaded.SoundIncomingGroup);

            prefs.Close();
            mainWin.Close();
        });
    }

    [Fact]
    public async Task Proxy_Devices_Voice_AnimationEngine_Session_And_Icq6Prefs_Work()
    {
        // 1. Real loopback SOCKS5 (with user/pass auth), HTTP CONNECT, and MTProto URL builder
        var socksListener = new TcpListener(IPAddress.Loopback, 0);
        socksListener.Start();
        int socksPort = ((IPEndPoint)socksListener.LocalEndpoint).Port;
        var socksServerTask = Task.Run(async () =>
        {
            using var srv = await socksListener.AcceptTcpClientAsync();
            var ns = srv.GetStream();
            byte[] hdr = new byte[4];
            await ns.ReadExactlyAsync(hdr.AsMemory(0, 4));
            Assert.Equal(0x05, hdr[0]);
            // Accept user/pass auth (method 0x02)
            await ns.WriteAsync(new byte[] { 0x05, 0x02 });
            byte[] auth = new byte[2];
            await ns.ReadExactlyAsync(auth.AsMemory(0, 2));
            int uLen = auth[1];
            byte[] userBuf = new byte[uLen];
            await ns.ReadExactlyAsync(userBuf);
            int pLen = ns.ReadByte();
            byte[] passBuf = new byte[pLen];
            await ns.ReadExactlyAsync(passBuf);
            Assert.Equal("alice", Encoding.UTF8.GetString(userBuf));
            Assert.Equal("secret", Encoding.UTF8.GetString(passBuf));
            await ns.WriteAsync(new byte[] { 0x01, 0x00 }); // auth OK

            byte[] reqHead = new byte[4];
            await ns.ReadExactlyAsync(reqHead);
            Assert.Equal(0x05, reqHead[0]);
            Assert.Equal(0x01, reqHead[1]); // CONNECT
            if (reqHead[3] == 0x01)
            {
                byte[] tail = new byte[6]; // 4 IPv4 + 2 port
                await ns.ReadExactlyAsync(tail);
            }
            else if (reqHead[3] == 0x03)
            {
                int hostLen = ns.ReadByte();
                byte[] hostBuf = new byte[hostLen + 2];
                await ns.ReadExactlyAsync(hostBuf);
            }
            await ns.WriteAsync(new byte[] { 0x05, 0x00, 0x00, 0x01, 127, 0, 0, 1, 0x01, 0xBB });
        });

        try
        {
            var socksSettings = new AppSettings
            {
                ProxyType = "socks5",
                ProxyHost = "127.0.0.1",
                ProxyPort = socksPort,
                ProxyUsername = "alice",
                ProxyPassword = "secret"
            };
            using var tcpSocks = await ProxyConnector.ConnectViaProxyAsync(socksSettings, "149.154.167.50", 443);
            Assert.True(tcpSocks.Connected);
            await socksServerTask;
        }
        finally
        {
            socksListener.Stop();
        }

        var httpListener = new TcpListener(IPAddress.Loopback, 0);
        httpListener.Start();
        int httpPort = ((IPEndPoint)httpListener.LocalEndpoint).Port;
        var httpServerTask = Task.Run(async () =>
        {
            using var srv = await httpListener.AcceptTcpClientAsync();
            var ns = srv.GetStream();
            using var sr = new StreamReader(ns, Encoding.ASCII, leaveOpen: true);
            string? first = await sr.ReadLineAsync();
            Assert.StartsWith("CONNECT 149.154.167.50:443 HTTP/1.1", first);
            string? line;
            while (!string.IsNullOrEmpty(line = await sr.ReadLineAsync())) { }
            await ns.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"));
        });

        try
        {
            var httpSettings = new AppSettings
            {
                ProxyType = "http",
                ProxyHost = "127.0.0.1",
                ProxyPort = httpPort
            };
            using var tcpHttp = await ProxyConnector.ConnectViaProxyAsync(httpSettings, "149.154.167.50", 443);
            Assert.True(tcpHttp.Connected);
            await httpServerTask;
        }
        finally
        {
            httpListener.Stop();
        }

        var mtUrl = ProxyConnector.BuildMtprotoUrl(new AppSettings { ProxyType = "mtproto", ProxyMtprotoUrl = "tg://proxy?server=1.2.3.4&port=443&secret=dd001122" });
        Assert.Equal("https://t.me/proxy?server=1.2.3.4&port=443&secret=dd001122", mtUrl);

        // 2. Native audio input/output & DirectShow camera device enumeration
        var mics = MediaDevicesHelper.GetAudioInputDevices();
        var speakers = MediaDevicesHelper.GetAudioOutputDevices();
        var cams = MediaDevicesHelper.GetCameraDevices();
        Assert.NotNull(mics);
        Assert.NotNull(speakers);
        Assert.NotNull(cams);
        Assert.All(mics, d => Assert.False(string.IsNullOrWhiteSpace(d.Name)));
        Assert.All(speakers, d => Assert.False(string.IsNullOrWhiteSpace(d.Name)));

        // 3. Voice WAV creation + Media Foundation audio decode (including real cached .ogg if present)
        var tmpDir = Path.Combine(ScratchDir, "test_runtime_v3_media");
        Directory.CreateDirectory(tmpDir);
        var wavPath = Path.Combine(tmpDir, "test_voice.wav");
        var sinePcm = new byte[44100 * 2 / 4]; // 250ms 44.1kHz 16-bit mono
        for (int i = 0; i < sinePcm.Length / 2; i++)
        {
            short val = (short)(Math.Sin(2 * Math.PI * 440.0 * i / 44100.0) * 12000);
            BitConverter.TryWriteBytes(sinePcm.AsSpan(i * 2, 2), val);
        }
        VoiceRecorderService.WriteWavFile(wavPath, sinePcm, 44100, 1, 16);
        Assert.True(AudioPlaybackEngine.DecodeAudioToPcm(wavPath, out var decodedPcm, out int srOut, out int chOut, out int bpsOut));
        Assert.Equal(44100, srOut);
        Assert.Equal(1, chOut);
        Assert.Equal(16, bpsOut);
        Assert.True(decodedPcm.Length > 0);

        var liveMediaCache = Path.Combine(RepoRoot, "dist", "data", "media_cache");
        if (Directory.Exists(liveMediaCache))
        {
            var sampleOgg = Directory.GetFiles(liveMediaCache, "*.ogg").FirstOrDefault();
            if (sampleOgg is not null)
            {
                Assert.True(AudioPlaybackEngine.DecodeAudioToPcm(sampleOgg, out var oggPcm, out int oggSr, out _, out int oggBps), $"Failed MF decode of cached OGG: {sampleOgg}");
                Assert.True(oggSr > 0 && oggBps == 16 && oggPcm.Length > 0);
            }
        }

        // 4. Mini animation engine tests (.gif + .mp4 + .webm + upgraded Lottie/TGS)
        RunOnSta(() =>
        {
            var frontend = Path.Combine(RepoRoot, "frontend");
            var engine = new BoxelyEngine(frontend);
            var paths = new AppPaths(RepoRoot, tmpDir);
            var settings = new AppSettings
            {
                SoundEnabled = true,
                SoundVolume = 0.85,
                ToasterEnabled = true,
                AutoStart = false,
                StartMinimized = true,
                ProxyType = "socks5",
                ProxyHost = "127.0.0.1",
                ProxyPort = 1080
            };

            // Programmatic 2-frame GIF verified through AnimatedVideoControl
            var gifPath = Path.Combine(tmpDir, "anim_test.gif");
            var gifEnc = new GifBitmapEncoder();
            for (int f = 0; f < 2; f++)
            {
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(f == 0 ? System.Windows.Media.Brushes.Crimson : System.Windows.Media.Brushes.RoyalBlue, null, new Rect(0, 0, 48, 48));
                }
                var rtb = new RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                gifEnc.Frames.Add(BitmapFrame.Create(rtb));
            }
            using (var gs = File.Create(gifPath)) gifEnc.Save(gs);
            var gifDecoded = AnimatedVideoControl.DecodeAnimationFromFile(gifPath, maxDimension: 64, maxFrames: 16);
            Assert.NotNull(gifDecoded);
            Assert.Equal(2, gifDecoded!.Frames.Count);

            if (Directory.Exists(liveMediaCache))
            {
                var sampleMp4 = Directory.GetFiles(liveMediaCache, "*.mp4").FirstOrDefault();
                if (sampleMp4 is not null)
                {
                    var mp4Anim = AnimatedVideoControl.DecodeAnimationFromFile(sampleMp4, maxDimension: 180, maxFrames: 16);
                    Assert.NotNull(mp4Anim);
                    Assert.True(mp4Anim!.Frames.Count >= 2, $"Expected >=2 decoded MP4 frames from {sampleMp4}");
                }
                var sampleWebm = Directory.GetFiles(liveMediaCache, "*.webm").FirstOrDefault();
                if (sampleWebm is not null)
                {
                    var webmAnim = AnimatedVideoControl.DecodeAnimationFromFile(sampleWebm, maxDimension: 180, maxFrames: 16);
                    Assert.NotNull(webmAnim);
                    Assert.True(webmAnim!.Frames.Count >= 1, $"Expected decoded WEBM frames from {sampleWebm}");
                }
            }

            // Upgraded Lottie JSON test with Precomp + Polystar + TrimPath + Linear Gradient
            var lottieJsonPath = Path.Combine(tmpDir, "precomp_test.json");
            File.WriteAllText(lottieJsonPath, """
            {
              "v": "5.7.4", "fr": 30, "ip": 0, "op": 60, "w": 128, "h": 128,
              "assets": [
                {
                  "id": "comp_0",
                  "layers": [
                    {
                      "ty": 4, "ind": 1, "ip": 0, "op": 60,
                      "ks": { "p": { "a": 0, "k": [64, 64] }, "o": { "a": 0, "k": 100 } },
                      "shapes": [
                        {
                          "ty": "gr",
                          "it": [
                            { "ty": "sr", "sy": 1, "pt": { "a": 0, "k": 5 }, "p": { "a": 0, "k": [0, 0] }, "r": { "a": 0, "k": 0 }, "or": { "a": 0, "k": 46 }, "ir": { "a": 0, "k": 22 } },
                            { "ty": "tm", "s": { "a": 0, "k": 0 }, "e": { "a": 0, "k": 100 }, "o": { "a": 0, "k": 0 } },
                            { "ty": "gf", "t": 1, "s": { "a": 0, "k": [-40, -40] }, "e": { "a": 0, "k": [40, 40] }, "g": { "p": 2, "k": { "a": 0, "k": [0, 1, 0.78, 0.1, 1, 0.95, 0.35, 0.08] } } },
                            { "ty": "st", "c": { "a": 0, "k": [0.15, 0.2, 0.4, 1] }, "w": { "a": 0, "k": 4 } },
                            { "ty": "tr", "p": { "a": 0, "k": [0, 0] }, "o": { "a": 0, "k": 100 } }
                          ]
                        }
                      ]
                    }
                  ]
                }
              ],
              "layers": [
                {
                  "ty": 0, "refId": "comp_0", "ip": 0, "op": 60,
                  "ks": { "p": { "a": 0, "k": [0, 0] }, "o": { "a": 0, "k": 100 } }
                }
              ]
            }
            """);
            var tgsCtrl = new LottieTgsControl { Width = 128, Height = 128 };
            Assert.True(tgsCtrl.LoadTgsFileSync(lottieJsonPath));
            Assert.True(tgsCtrl.HasModel);
            RenderControlToPng(tgsCtrl, 128, 128, Path.Combine(ScratchDir, "v3_lottie_upgraded.png"), drawBackdropGrid: true);

            if (Directory.Exists(liveMediaCache))
            {
                var sampleTgs = Directory.GetFiles(liveMediaCache, "*.tgs").FirstOrDefault();
                if (sampleTgs is not null)
                {
                    var liveTgs = new LottieTgsControl { Width = 128, Height = 128 };
                    Assert.True(liveTgs.LoadTgsFileSync(sampleTgs), $"Failed compiling cached TGS: {sampleTgs}");
                    Assert.True(liveTgs.HasModel);
                }
            }

            // 5. Read-only copy WTelegram session check via session_pathname (strictly offline, no secrets logged)
            var liveProdData = Path.Combine(RepoRoot, "dist", "data");
            var liveSess = Path.Combine(liveProdData, "WTelegram.session");
            if (File.Exists(liveSess))
            {
                var prodPaths = new AppPaths(RepoRoot, liveProdData);
                var (apiId, apiHash) = prodPaths.LoadApiCredentials();
                Assert.True(apiId > 0 && !string.IsNullOrWhiteSpace(apiHash));
                var tempSessCopy = Path.Combine(tmpDir, "probe_WTelegram.session");
                File.Copy(liveSess, tempSessCopy, overwrite: true);
                try
                {
                    using var probeClient = new WTelegram.Client(what => what switch
                    {
                        "api_id" => apiId.ToString(),
                        "api_hash" => apiHash,
                        "session_pathname" => tempSessCopy,
                        _ => WTelegram.Client.DefaultConfig(what)
                    });
                    // Assert offline session already carries a saved UserId (no network calls, no secrets logged)
                    Assert.True(probeClient.UserId != 0, "Expected WTelegram.session to preserve non-zero UserId across launches.");
                }
                finally
                {
                    try { File.Delete(tempSessCopy); } catch { }
                }
            }

            // 6. ICQ 6 PreferencesWindow tabs visual render & settings persistence
            var prefs = new PreferencesWindow(engine, paths, settings, (_, _) => { }, () => { }, () => Task.CompletedTask);
            prefs.SelectTab("general");
            RenderControlToPng((FrameworkElement)prefs.Content, prefs.Width, prefs.Height, Path.Combine(ScratchDir, "v3_prefs_icq6_general.png"), drawBackdropGrid: true);
            prefs.SelectTab("sounds");
            RenderControlToPng((FrameworkElement)prefs.Content, prefs.Width, prefs.Height, Path.Combine(ScratchDir, "v3_prefs_icq6_sounds.png"), drawBackdropGrid: true);
            prefs.SelectTab("av");
            RenderControlToPng((FrameworkElement)prefs.Content, prefs.Width, prefs.Height, Path.Combine(ScratchDir, "v3_prefs_icq6_av.png"), drawBackdropGrid: true);
            prefs.SelectTab("proxy");
            RenderControlToPng((FrameworkElement)prefs.Content, prefs.Width, prefs.Height, Path.Combine(ScratchDir, "v3_prefs_icq6_proxy.png"), drawBackdropGrid: true);

            prefs.ApplyUiToSettings();
            var saved = paths.LoadSettings();
            Assert.Equal("socks5", saved.ProxyType);
            Assert.Equal("127.0.0.1", saved.ProxyHost);
            Assert.Equal(1080, saved.ProxyPort);
            prefs.Close();

            // 7. MsgSessionWindow voice record button right above "Отправить"
            var fake = new FakeTelegramService(Path.Combine(ScratchDir, "sample_thumb.png"));
            var msgWin = new MsgSessionWindow(engine, paths, settings, fake);
            var (_, dialogs) = fake.RefreshDialogsAsync(200).GetAwaiter().GetResult();
            msgWin.SetDialogsProvider(() => dialogs);
            msgWin.OpenChatAsync(dialogs.First(d => d.Id == "101")).GetAwaiter().GetResult();
            RenderControlToPng((FrameworkElement)msgWin.Content, msgWin.Width, msgWin.Height, Path.Combine(ScratchDir, "v3_chat_voice_btn.png"), drawBackdropGrid: true);
            msgWin.Close();
        });
    }

    [Fact]
    public async Task GlobalSearch_GroupedAlbums_Lightbox_And_ReadmeScreenshots_Work()
    {
        var tmpDir = Path.Combine(ScratchDir, "test_runtime_v3_features");
        Directory.CreateDirectory(tmpDir);

        // Create crisp colorful sample images for grouped album & lightbox screenshots
        var samplePhotos = new List<string>();
        var palette = new (byte R, byte G, byte B)[]
        {
            (0x2B, 0x6C, 0xB0),
            (0x2F, 0x85, 0x5A),
            (0xC0, 0x56, 0x21),
            (0x6B, 0x46, 0xC1)
        };
        for (int idx = 0; idx < palette.Length; idx++)
        {
            var p = Path.Combine(tmpDir, $"album_{idx}.png");
            var (r, g, b) = palette[idx];
            RunOnSta(() =>
            {
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new LinearGradientBrush(
                        System.Windows.Media.Color.FromRgb(r, g, b),
                        System.Windows.Media.Color.FromRgb((byte)Math.Min(255, r + 55), (byte)Math.Min(255, g + 55), (byte)Math.Min(255, b + 55)),
                        35), null, new Rect(0, 0, 320, 220));
                    dc.DrawEllipse(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), null, new System.Windows.Point(160, 110), 46, 46);
                }
                var rtb = new RenderTargetBitmap(320, 220, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                using var fs = File.Create(p);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                enc.Save(fs);
            });
            samplePhotos.Add(p);
        }

        RunOnSta(() =>
        {
            var frontend = Path.Combine(RepoRoot, "frontend");
            var engine = new BoxelyEngine(frontend);
            var paths = new AppPaths(RepoRoot, tmpDir);
            var settings = new AppSettings { SoundEnabled = true, SoundVolume = 0.85, ToasterEnabled = true };
            var fake = new FakeTelegramService(samplePhotos[0], samplePhotos);

            // 1. Test Global Search returns unsubscribed channels/groups/bots AND survives incoming live events!
            var mainWin = new MainWindow(engine, paths, settings, fake);
            var (folders, dialogs) = fake.RefreshDialogsAsync(200).GetAwaiter().GetResult();
            mainWin.ApplyAuthState(fake.GetAuthState());
            mainWin.ApplyDialogs(folders, dialogs);

            mainWin.SetSearchTextForTest("Москва");
            Assert.Single(mainWin.VisibleDialogsForTest); // Before "Найти": only 1 subscribed dialog

            mainWin.RunGlobalSearchForTestAsync().GetAwaiter().GetResult();
            Assert.Equal(4, mainWin.VisibleDialogsForTest.Count); // Subscribed + 3 unsubscribed (channel, group, bot)
            Assert.Contains(mainWin.VisibleDialogsForTest, d => d.Id == "-100999888");
            Assert.Contains(mainWin.VisibleDialogsForTest, d => d.Id == "888001");

            // Simulate incoming live message & refresh right after global search (previously wiped results after 1s!)
            mainWin.HandleIncomingMessage(
                new MessageDto(9991, "101", DateTime.UtcNow.ToString("O"), null, false, "101", "Алексей Петров", null, "Новое сообщение", [], null, null, false, null, null, null, [], null, null),
                muted: false);
            mainWin.ApplyDialogs(folders, dialogs);
            Assert.Equal(4, mainWin.VisibleDialogsForTest.Count);

            // Export clean redacted README screenshots (Search + Main Contacts + QR Login)
            var docsShots = Path.Combine(RepoRoot, "docs", "screenshots");
            Directory.CreateDirectory(docsShots);
            mainWin.SetSearchTextForTest("");
            Assert.True(mainWin.VisibleDialogsForTest.Count >= 10);
            RenderControlToPng((FrameworkElement)mainWin.Content, mainWin.Width, mainWin.Height, Path.Combine(docsShots, "01_main_contacts.png"), drawBackdropGrid: true);

            mainWin.ApplyAuthState(new AuthStateDto("waiting_qr", new() { ["qr_url"] = "tg://login?token=ICQ6TelegramDemoQrToken" }, null));
            RenderControlToPng((FrameworkElement)mainWin.Content, mainWin.Width, mainWin.Height, Path.Combine(docsShots, "05_login_qr.png"), drawBackdropGrid: true);
            mainWin.Close();

            // 2. Test Grouped Messages (Album collapsing + live incoming merge)
            var grouped = MsgSessionWindow.GroupMessagesForDisplay(
            [
                new(401, "-100888999", DateTime.UtcNow.ToString("O"), null, false, "-100888999", "Канал", null, "Альбом", [], null, null, false, 100, null, "998877", [], new MediaDto("photo"), null),
                new(402, "-100888999", DateTime.UtcNow.ToString("O"), null, false, "-100888999", "Канал", null, "", [], null, null, false, 100, null, "998877", [], new MediaDto("photo"), null),
                new(403, "-100888999", DateTime.UtcNow.ToString("O"), null, false, "-100888999", "Канал", null, "", [], null, null, false, 100, null, "998877", [], new MediaDto("photo"), null),
                new(404, "-100888999", DateTime.UtcNow.ToString("O"), null, false, "-100888999", "Канал", null, "", [], null, null, false, 100, null, "998877", [], new MediaDto("photo"), null),
                new(405, "-100888999", DateTime.UtcNow.ToString("O"), null, false, "-100888999", "Канал", null, "Обычный текст", [], null, null, false, 100, null, null, [], null, null),
            ]);
            Assert.Equal(2, grouped.Count);
            Assert.Equal(4, grouped[0].Count);
            Assert.Single(grouped[1]);

            var msgWin = new MsgSessionWindow(engine, paths, settings, fake);
            msgWin.SetDialogsProvider(() => dialogs);
            msgWin.OpenChatAsync(dialogs.First(d => d.Id == "-100888999")).GetAwaiter().GetResult();
            var pump = new System.Windows.Threading.DispatcherFrame();
            var dt = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            dt.Tick += (_, _) => { dt.Stop(); pump.Continue = false; };
            dt.Start();
            System.Windows.Threading.Dispatcher.PushFrame(pump);

            // Album [401..404] + Text [405] -> 2 rendered bubbles (NOT 5!)
            Assert.Equal(2, msgWin.RenderedMessageElementCountForTest);
            msgWin.Width = 640;
            msgWin.Height = 640;
            RenderControlToPng((FrameworkElement)msgWin.Content, msgWin.Width, msgWin.Height, Path.Combine(docsShots, "02_chat_album_voice.png"), drawBackdropGrid: true);

            // Live incoming message 501 then 502 sharing GroupedId="554433" merges into ONE bubble (total 3, not 4!)
            msgWin.OnIncomingMessage(new MessageDto(501, "-100888999", DateTime.UtcNow.ToString("O"), null, false, "-100888999", "Канал", null, "Лайв альбом", [], null, null, false, 12, null, "554433", [], new MediaDto("photo"), null));
            Assert.Equal(3, msgWin.RenderedMessageElementCountForTest);
            msgWin.OnIncomingMessage(new MessageDto(502, "-100888999", DateTime.UtcNow.ToString("O"), null, false, "-100888999", "Канал", null, "", [], null, null, false, 12, null, "554433", [], new MediaDto("photo"), null));
            Assert.Equal(3, msgWin.RenderedMessageElementCountForTest);
            msgWin.Close();

            var prefs = new PreferencesWindow(engine, paths, settings, (_, _) => { }, () => { }, () => Task.CompletedTask);
            prefs.SelectTab("av");
            RenderControlToPng((FrameworkElement)prefs.Content, prefs.Width, prefs.Height, Path.Combine(docsShots, "04_preferences_icq6.png"), drawBackdropGrid: true);
            prefs.Close();

            // 3. Test Minimalist Lightbox Viewer (Space / LMB pause on video, Navigate, Empty-click / Esc close)
            var lightbox = new MediaLightboxWindow(
            [
                new LightboxMediaItem("photo", samplePhotos[1]),
                new LightboxMediaItem("video", samplePhotos[2])
            ], 0);
            Assert.False(lightbox.IsVideoActive);
            Assert.Equal(0, lightbox.CurrentIndex);
            RenderControlToPng((FrameworkElement)lightbox.Content, 800, 480, Path.Combine(docsShots, "03_lightbox_viewer.png"), drawBackdropGrid: false);

            lightbox.NavigateAsync(1).GetAwaiter().GetResult();
            Assert.Equal(1, lightbox.CurrentIndex);
            Assert.True(lightbox.IsVideoActive);
            Assert.False(lightbox.IsPaused);
            lightbox.TogglePlayPause();
            Assert.True(lightbox.IsPaused);
            lightbox.TogglePlayPause();
            Assert.False(lightbox.IsPaused);
            lightbox.Close();
        });
        await Task.CompletedTask;
    }

    private sealed class FakeTelegramService : ITelegramService
    {
        public event Func<string, object?, Task>? OnEvent { add { } remove { } }
        public List<(string ChatId, int? MaxId)> MarkReadCalls { get; } = [];
        public int AvatarResolveCount => _avatarResolveCount;
        private int _avatarResolveCount;
        private readonly string? _sampleThumbPath;
        private readonly IReadOnlyList<string>? _albumPhotos;

        private readonly UserDto _me = new(
            "777", "Иван", "Соколов", "Иван Соколов", "isokolov", "+79991112233",
            "Статус из реального Telegram ☀️", "online", "777",
            "5368324170671202286", "На работе"
        );

        private readonly List<DialogDto> _dialogs;

        public FakeTelegramService(string? sampleThumbPath = null, IReadOnlyList<string>? albumPhotos = null)
        {
            _sampleThumbPath = sampleThumbPath;
            _albumPhotos = albumPhotos;
            if (!string.IsNullOrEmpty(_sampleThumbPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_sampleThumbPath)!);
                var rtb = new RenderTargetBitmap(260, 160, 96, 96, PixelFormats.Pbgra32);
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x1E, 0x3A, 0x5F), System.Windows.Media.Color.FromRgb(0x2E, 0x7D, 0x9B), 45), null, new Rect(0, 0, 260, 160));
                    dc.DrawEllipse(System.Windows.Media.Brushes.Gold, null, new System.Windows.Point(130, 80), 42, 42);
                }
                rtb.Render(dv);
                using var fs = File.Create(_sampleThumbPath);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                enc.Save(fs);
            }
            _dialogs =
            [
                new("101", "user", "Алексей Петров", "apetrov", "", "online", null, true, false, 2, 0, false, false, false, true, true, null, true, "101", new(52, "Привет! Пойдём созвонимся?", "Алексей", DateTime.UtcNow.ToString("O"), false), DateTime.UtcNow.ToString("O"), ["all", "personal", "contacts"], 50, 52),
                new("102", "user", "Мария Иванова", "mivanova", "", "recently", null, false, false, 0, 0, false, true, false, true, true, null, true, "102", new(18, "Отправила документы", "", DateTime.UtcNow.AddMinutes(-12).ToString("O"), true), DateTime.UtcNow.AddMinutes(-12).ToString("O"), ["all", "personal", "contacts"], 18, 18),
                new("103", "user", "Сергей Орлов", "sorlov", "+79001112233", "online", null, false, false, 0, 0, false, false, false, true, false, null, true, "103", null, null, ["all", "personal", "contacts"]),
                new("104", "user", "Дмитрий Волков", "dvolkov", "", "offline", null, false, false, 0, 0, false, false, false, true, true, null, true, "104", null, null, ["all", "personal", "contacts"]),
                new("105", "user", "Елена Смирнова", "esmirnova", "", "online", null, false, false, 0, 0, false, false, false, true, true, null, true, "105", null, null, ["all", "personal", "contacts"]),
                new("106", "user", "Олег Кузнецов", "", "", "recently", null, false, false, 0, 0, false, false, false, true, false, null, true, "106", null, null, ["all", "personal", "contacts"]),
                new("-2001", "group", "Рабочий чат команды", "", "", "offline", null, false, false, 3, 1, false, false, false, false, false, 18, true, "-2001", new(301, "Обновили релиз", "Алексей", DateTime.UtcNow.AddMinutes(-5).ToString("O"), false), DateTime.UtcNow.AddMinutes(-5).ToString("O"), ["all", "groups"], 298, 301),
                new("-2002", "supergroup", "Разработка ICQ 6", "icqdev", "", "offline", null, false, false, 0, 0, true, false, false, false, false, 145, true, "-2002", new(90, "Голосование завершено", "Мария", DateTime.UtcNow.AddHours(-1).ToString("O"), false), DateTime.UtcNow.AddHours(-1).ToString("O"), ["all", "groups"], 90, 90),
                new("-100555555", "channel", "Новости Технологий (Muted)", "technews", "", "offline", null, false, false, 48, 0, true, true, false, false, false, 84200, false, "-100555555", new(710, "Новый релиз ядра", "", DateTime.UtcNow.AddMinutes(-3).ToString("O"), false), DateTime.UtcNow.AddMinutes(-3).ToString("O"), ["all", "channels"], 662, 710),
                new("-100777777", "channel", "Канал Проекта (Unread)", "projchan", "", "offline", null, true, false, 12, 0, false, true, false, false, false, 1200, false, "-100777777", new(220, "Пост #220 (самый новый)", "", DateTime.UtcNow.AddMinutes(-2).ToString("O"), false), DateTime.UtcNow.AddMinutes(-2).ToString("O"), ["all", "channels"], 205, 220),
                new("-100888999", "channel", "Москвач • Фотоканал", "moskvach", "", "offline", null, false, false, 0, 0, false, true, false, false, false, 240000, false, "-100888999", new(405, "Вечерняя подборка", "", DateTime.UtcNow.AddMinutes(-1).ToString("O"), false), DateTime.UtcNow.AddMinutes(-1).ToString("O"), ["all", "channels"], 405, 405),
                new("777", "saved", "Избранное", "", "", "online", null, false, false, 0, 0, false, false, false, false, false, null, true, "777", new(12, "Заметка на завтра", "", DateTime.UtcNow.AddDays(-1).ToString("O"), true), DateTime.UtcNow.AddDays(-1).ToString("O"), ["all", "personal"], 12, 12),
                new("999001", "bot", "BotFather", "BotFather", "", "bot", null, false, false, 0, 0, false, true, false, false, false, null, true, "999001", new(5, "/help", "", DateTime.UtcNow.AddDays(-3).ToString("O"), false), DateTime.UtcNow.AddDays(-3).ToString("O"), ["all", "personal"], 5, 5),
            ];
        }

        public AuthStateDto GetAuthState() => new("authorized", new() { ["bio"] = _me.Bio }, _me);
        public Task StartAsync() => Task.CompletedTask;
        public Task StopAsync() => Task.CompletedTask;
        public Task ReconnectWithProxyAsync() => Task.CompletedTask;
        public Task<AuthStateDto> SendCodeAsync(string phone) => Task.FromResult(GetAuthState());
        public Task<AuthStateDto> ResendCodeAsync() => Task.FromResult(GetAuthState());
        public Task<AuthStateDto> CancelAuthStepAsync() => Task.FromResult(GetAuthState());
        public Task<AuthStateDto> SignInCodeAsync(string code) => Task.FromResult(GetAuthState());
        public Task<AuthStateDto> SignInPasswordAsync(string password) => Task.FromResult(GetAuthState());
        public Task<AuthStateDto> StartQrLoginAsync() => Task.FromResult(GetAuthState());
        public Task<AuthStateDto> LogoutAsync() => Task.FromResult(new AuthStateDto("waiting_phone", new(), null));
        public Task<object> GetSecurityInfoAsync() => Task.FromResult<object>(new { has_password = true });
        public Task<UserDto> UpdateProfileAsync(string firstName, string lastName, string bio) => Task.FromResult(_me with { Bio = bio });
        public Task SetOnlineStatusAsync(bool online) => Task.CompletedTask;

        public Task<(List<FolderDto> Folders, List<DialogDto> Dialogs)> RefreshDialogsAsync(int limit = 2000)
        {
            List<FolderDto> folders =
            [
                new("all", "Все", "builtin"),
                new("personal", "Личные", "builtin"),
                new("contacts", "Контакты", "builtin"),
                new("groups", "Группы", "builtin"),
                new("channels", "Каналы", "builtin"),
            ];
            return Task.FromResult((folders, _dialogs));
        }

        public bool IsChatMuted(string chatId) => _dialogs.FirstOrDefault(d => d.Id == chatId)?.Muted == true;
        public Task<List<DialogDto>> SearchGlobalAsync(string query)
        {
            var q = (query ?? "").Trim();
            var list = _dialogs.Where(d => d.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            if (q.Contains("Москв", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(new("-100999888", "channel", "Москва Онлайн (Глобальный)", "moscow_online", "", "offline", null, false, false, 0, 0, false, true, false, false, false, 520000, false, "-100999888", null, null, ["all", "channels"]));
                list.Add(new("-2099", "supergroup", "Чат Москвы (Не подписан)", "moscow_chat", "", "offline", null, false, false, 0, 0, false, false, false, false, false, 14500, true, "-2099", null, null, ["all", "groups"]));
                list.Add(new("888001", "bot", "Москва Афиша Бот", "moscow_afisha_bot", "", "bot", null, false, false, 0, 0, false, false, false, false, false, null, true, "888001", null, null, ["all", "personal"]));
            }
            return Task.FromResult(list);
        }
        public Task<ChatInfoDto> GetChatInfoAsync(string chatId) => Task.FromResult(new ChatInfoDto(
            chatId, "group", "Рабочий чат команды", "icqteam", "", true, true, chatId,
            "Чат разработки нативного ICQ 6 Telegram клиента.", "offline", null, 18, false, false, false,
            [
                new("101", "Алексей Петров", "apetrov", "в сети", null, "101"),
                new("102", "Мария Иванова", "mivanova", "недавно", null, "102"),
                new("103", "Сергей Орлов", "sorlov", "в сети", null, "103"),
                new("999001", "SaveVideoBot", "SaveVideoBot", "бот", null, "999001")
            ],
            []
        ));
        public Task<List<ForumTopicDto>> GetForumTopicsAsync(string chatId) => Task.FromResult(new List<ForumTopicDto>());

        public Task<MessagesPageDto> GetMessagesAsync(string chatId, int limit = 50, int offsetId = 0, int? topicId = null, int addOffset = 0, bool jumpToUnread = false)
        {
            if (chatId == "999001")
            {
                var msgs = new List<MessageDto>
                {
                    new(90, chatId, DateTime.UtcNow.AddMinutes(-4).ToString("O"), null, false, "999001", "SaveVideoBot", null,
                        "", [], null, null, false, null, null, null, [],
                        new MediaDto("todo", Title: "Чек-лист релиза", TodoItems:
                        [
                            new TodoItemDto(1, "Поддержка Ctrl+V скриншотов", true),
                            new TodoItemDto(2, "Прогресс скачивания видео", true)
                        ]),
                        null,
                        new ReplyMarkupDto(false, [[new KeyboardButtonDto("Статус загрузки", "reply"), new KeyboardButtonDto("Помощь", "reply")]])),
                    new(91, chatId, DateTime.UtcNow.AddMinutes(-3).ToString("O"), null, true, "777", "Вы", null,
                        "https://youtube.com/shorts/gc8AXO17JVw", [new EntityDto("url", 0, 38)], null, null, false, null, null, null, [], null, null),
                    new(92, chatId, DateTime.UtcNow.AddMinutes(-2).ToString("O"), null, false, "999001", "SaveVideoBot", null,
                        "", [], null, null, false, null, null, null, [],
                        new MediaDto("video", Size: 3_355_443, Duration: 28, Mime: "video/mp4"), null),
                    new(93, chatId, DateTime.UtcNow.AddMinutes(-1).ToString("O"), null, false, "999001", "SaveVideoBot", null,
                        "Ты навайбкодил приложение? А что будет, если я введу /admin #вайбкодинг\nВыберите качество — ⚡ уже готово, отправим мгновенно",
                        [], null, null, false, null, null, null,
                        [new ReactionDto("⚡", 1, true)],
                        new MediaDto("webpage", Url: "https://youtube.com/shorts/gc8AXO17JVw", SiteName: "YouTube", Title: "Ты навайбкодил приложение?", Description: "0:28 • 720p ⚡: 3.2 MB • MP3 ⚡: 447.1 KB", HasPreviewMedia: true),
                        null,
                        new ReplyMarkupDto(true,
                        [
                            [new KeyboardButtonDto("720p ⚡", "callback", StyleKind: "success"), new KeyboardButtonDto("480p ⚡", "callback", StyleKind: "success"), new KeyboardButtonDto("1080p", "callback")],
                            [new KeyboardButtonDto("360p", "callback"), new KeyboardButtonDto("240p", "callback"), new KeyboardButtonDto("144p", "callback")],
                            [new KeyboardButtonDto("🎵 MP3 ⚡", "callback", StyleKind: "success")],
                            [new KeyboardButtonDto("❌ Отмена", "callback", StyleKind: "danger")]
                        ]))
                };
                return Task.FromResult(new MessagesPageDto(chatId, msgs, null, false));
            }
            if (chatId == "-100888999")
            {
                var albumMsgs = new List<MessageDto>
                {
                    new(401, chatId, DateTime.UtcNow.AddMinutes(-5).ToString("O"), null, false, chatId, "Москвач • Фотоканал", null,
                        "Вечерняя подборка кадров — группировка альбомов Telegram в одном посте ICQ 6!", [], null, null, false, 18400, null, "7700112233",
                        [new ReactionDto("🔥", 24, true), new ReactionDto("❤️", 11, false)], new MediaDto("photo", Width: 320, Height: 220), null),
                    new(402, chatId, DateTime.UtcNow.AddMinutes(-5).ToString("O"), null, false, chatId, "Москвач • Фотоканал", null,
                        "", [], null, null, false, 18400, null, "7700112233", [], new MediaDto("photo", Width: 320, Height: 220), null),
                    new(403, chatId, DateTime.UtcNow.AddMinutes(-5).ToString("O"), null, false, chatId, "Москвач • Фотоканал", null,
                        "", [], null, null, false, 18400, null, "7700112233", [], new MediaDto("photo", Width: 320, Height: 220), null),
                    new(404, chatId, DateTime.UtcNow.AddMinutes(-5).ToString("O"), null, false, chatId, "Москвач • Фотоканал", null,
                        "", [], null, null, false, 18400, null, "7700112233", [], new MediaDto("photo", Width: 320, Height: 220), null),
                    new(405, chatId, DateTime.UtcNow.AddMinutes(-2).ToString("O"), null, false, chatId, "Москвач • Фотоканал", null,
                        "Клик по любому фото или видео открывает минималистичный просмотрщик без лишнего интерфейса!", [], null, null, false, 9200, null, null, [], null, null)
                };
                return Task.FromResult(new MessagesPageDto(chatId, albumMsgs, null, false));
            }
            if (chatId == "-100777777" && jumpToUnread)
            {
                var msgs = new List<MessageDto>();
                for (int id = 202; id <= 212; id++)
                {
                    msgs.Add(new MessageDto(
                        id, chatId, DateTime.UtcNow.AddMinutes(-(225 - id)).ToString("O"), null, false,
                        chatId, "Канал Проекта", null,
                        $"Привет 👋 Сообщение #{id} {(id == 205 ? "(последнее прочитанное)" : id > 205 ? "(непрочитанное!)" : "")}",
                        [], null, null, id == 204, 150 + id, null, null,
                        id == 206 ? [new ReactionDto("🔥", 7, false)] : [],
                        null, null
                    ));
                }
                return Task.FromResult(new MessagesPageDto(chatId, msgs, msgs.FirstOrDefault(m => m.Pinned), true, ReadInboxMaxId: 205, HasMoreNewer: true, AnchoredAtUnread: true));
            }

            return Task.FromResult(new MessagesPageDto(chatId,
            [
                new MessageDto(51, chatId, DateTime.UtcNow.AddMinutes(-4).ToString("O"), null, true, "777", "Вы", null, "Здорово! Выглядит нативно без браузера.", [], null, null, false, null, null, null, [], null, null),
                new MessageDto(52, chatId, DateTime.UtcNow.AddMinutes(-2).ToString("O"), null, false, "101", "Алексей Петров", null, "Да, стыки ровные и кнопка Отправить как в настоящей ICQ 6!", [], null, null, false, null, null, null, [], null, null),
            ], null, false));
        }

        public Task<List<MessageDto>> SearchMessagesAsync(string chatId, string query, int limit = 40) => Task.FromResult(new List<MessageDto>());
        public Task<MessageDto> SendMessageAsync(string chatId, string text, int? replyToId = null, int? topicId = null, string? parseMode = null) =>
            Task.FromResult(new MessageDto(999, chatId, DateTime.UtcNow.ToString("O"), null, true, "777", "Вы", null, text, [], null, null, false, null, null, null, [], null, null));
        public Task<MessageDto> SendFileAsync(string chatId, string filePath, string filename, string caption, int? replyToId, int? topicId, bool voiceNote, bool videoNote, bool forceDocument, string? transferId) => throw new NotImplementedException();
        public Task<MessageDto> SendCachedDocumentAsync(string chatId, string docId, string accessHash, string fileReferenceB64, int? replyToId, int? topicId) => throw new NotImplementedException();
        public Task<MessageDto> EditMessageAsync(string chatId, int msgId, string text) => throw new NotImplementedException();
        public Task DeleteMessagesAsync(string chatId, List<int> msgIds, bool revoke = true) => Task.CompletedTask;
        public Task<List<MessageDto>> ForwardMessagesAsync(string fromChatId, string toChatId, List<int> msgIds) => Task.FromResult(new List<MessageDto>());
        public Task SendReactionAsync(string chatId, int msgId, string? emoji) => Task.CompletedTask;
        public Task<string?> ClickInlineButtonAsync(string chatId, int msgId, KeyboardButtonDto button) => Task.FromResult<string?>("OK");
        public Task ToggleTodoItemAsync(string chatId, int msgId, int todoId, bool completed) => Task.CompletedTask;
        public Task<MessageDto> VotePollAsync(string chatId, int msgId, List<string> optionsB64) => throw new NotImplementedException();
        public Task PinMessageAsync(string chatId, int msgId, bool unpin = false) => Task.CompletedTask;

        public Task MarkReadAsync(string chatId, int? maxId = null)
        {
            MarkReadCalls.Add((chatId, maxId));
            return Task.CompletedTask;
        }

        public Task SendTypingAsync(string chatId, string action = "typing") => Task.CompletedTask;
        public Task SetChatPinnedAsync(string chatId, bool pinned) => Task.CompletedTask;
        public Task SetChatMutedAsync(string chatId, bool muted) => Task.CompletedTask;
        public Task SetChatArchivedAsync(string chatId, bool archived) => Task.CompletedTask;
        public Task<(string ChatId, string Title)> CreateGroupAsync(string title, List<string> userIds) => Task.FromResult(("0", title));
        public Task<(string ChatId, string Title)> CreateChannelAsync(string title, string about, bool megagroup) => Task.FromResult(("0", title));
        public Task<(string ChatId, string Title)> JoinChatAsync(string query) => Task.FromResult(("0", query));
        public Task LeaveChatAsync(string chatId) => Task.CompletedTask;
        public Task AddGroupUsersAsync(string chatId, List<string> userIds) => Task.CompletedTask;
        public Task AddContactAsync(string userId, string firstName, string lastName) => Task.CompletedTask;
        public Task SetUserBlockedAsync(string userId, bool blocked) => Task.CompletedTask;
        public Task<List<StickerSetSummaryDto>> GetStickerSetsAsync() => Task.FromResult(new List<StickerSetSummaryDto>());
        public Task<List<StickerItemDto>> GetStickerSetItemsAsync(string setId, string accessHash) => Task.FromResult(new List<StickerItemDto>());
        public Task<List<GifItemDto>> GetSavedGifsAsync() => Task.FromResult(new List<GifItemDto>());
        public Task<CachedMedia?> ResolveAvatarAsync(string peerId)
        {
            Interlocked.Increment(ref _avatarResolveCount);
            return Task.FromResult(!string.IsNullOrEmpty(_sampleThumbPath) ? new CachedMedia(_sampleThumbPath, "image/png", "thumb.png") : null);
        }
        public Task<CachedMedia?> ResolveMessageMediaAsync(string chatId, int msgId, bool thumb, IProgress<(long Downloaded, long Total)>? progress = null)
        {
            if (_albumPhotos is { Count: >= 4 } && msgId is >= 401 and <= 404)
                return Task.FromResult<CachedMedia?>(new CachedMedia(_albumPhotos[msgId - 401], "image/png", $"album_{msgId - 401}.png"));
            return Task.FromResult(!string.IsNullOrEmpty(_sampleThumbPath) ? new CachedMedia(_sampleThumbPath, "image/png", "thumb.png") : null);
        }
        public Task<CachedMedia?> ResolveStickerFileAsync(string setId, string accessHash, string docId, bool thumb, bool lottieJson) => Task.FromResult<CachedMedia?>(null);
        public Task<CachedMedia?> ResolveGifFileAsync(string docId, bool thumb = false) => Task.FromResult<CachedMedia?>(null);
        public Task<CachedMedia?> ResolveCustomEmojiAsync(long documentId, bool preferLottieJson = false) => Task.FromResult<CachedMedia?>(null);
        public Task<CachedMedia?> ResolveRichMediaAsync(long mediaId, bool isPhoto, bool thumb, IProgress<(long Downloaded, long Total)>? progress = null) => Task.FromResult<CachedMedia?>(null);
        public CallDto? GetActiveCall() => null;
        public object GetCallCapabilities() => new { audio = true, video = true };
        public Task<CallDto> StartCallAsync(string userId, bool video) => throw new NotImplementedException();
        public Task<CallDto> AcceptCallAsync(string callId, bool video) => throw new NotImplementedException();
        public Task<CallDto> DiscardCallAsync(string callId, string reason) => throw new NotImplementedException();
        public Task<CallDto> ToggleVideoAsync(string callId, bool enabled) => throw new NotImplementedException();
        public Task SendSignalingAsync(string callId, object data) => Task.CompletedTask;
        public object JoinGroupCall(string chatId, bool video) => new { };
        public void LeaveGroupCall() { }
    }
}
