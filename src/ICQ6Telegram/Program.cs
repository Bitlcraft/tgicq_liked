using System.Windows;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Config;
using ICQ6Telegram.Desktop;
using ICQ6Telegram.Telegram;
using WpfApp = System.Windows.Application;

namespace ICQ6Telegram;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool smokeTest = args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase);
        bool showHelp = args.Contains("--help", StringComparer.OrdinalIgnoreCase) || args.Contains("-h", StringComparer.OrdinalIgnoreCase);
        bool startMinimized = args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);

        if (showHelp)
        {
            Console.WriteLine("ICQ 6 Telegram Desktop Client v3 (.NET 10 Pure WPF + Boxely + WTelegramClient)");
            Console.WriteLine("  --smoke-test   Run offline self-check on Boxely themes, DTDs, SWF, QR, and WPF windows");
            Console.WriteLine("  --minimized    Start minimized in tray if already signed in");
            return 0;
        }

        if (smokeTest)
            return RunSmokeTest();

        bool createdNew;
        using var singleInstance = new Mutex(true, @"Local\ICQ6Telegram_V3_Instance", out createdNew);
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ICQ6Telegram_V3_ShowWindow");

        if (!createdNew)
        {
            try { showEvent.Set(); } catch { }
            return 0;
        }

        var paths = new AppPaths();
        var settings = paths.LoadSettings();
        var theme = new BoxelyEngine(paths.FrontendDir);
        using var tg = new TelegramService(paths, settings);

        var app = new WpfApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var shell = new DesktopShell(paths, settings, theme, tg, app);

        using var ctsShowWait = new CancellationTokenSource();
        var waitThread = new Thread(() =>
        {
            while (!ctsShowWait.IsCancellationRequested)
            {
                try
                {
                    if (showEvent.WaitOne(500))
                        app.Dispatcher.BeginInvoke(() => shell.ShowMainWindowFromExternal());
                }
                catch { break; }
            }
        }) { IsBackground = true };
        waitThread.Start();

        app.Startup += async (_, _) => await shell.StartAsync(startMinimized);
        var exitCode = app.Run();
        ctsShowWait.Cancel();
        return exitCode;
    }

    private static int RunSmokeTest()
    {
        var paths = new AppPaths();
        var settings = paths.LoadSettings();
        var (apiId, _) = paths.LoadApiCredentials();
        if (apiId <= 0) throw new InvalidOperationException("TG_API_ID invalid");

        var theme = new BoxelyEngine(paths.FrontendDir);
        if (theme.Strings.Count < 100 || theme.Bitmaps.Count < 50)
            throw new InvalidOperationException($"Boxely assets incomplete: strings={theme.Strings.Count}, bitmaps={theme.Bitmaps.Count}");

        foreach (var st in new[] { "idle", "connecting", "active" })
        {
            var dg = theme.RenderSwfFlowerFrame(st);
            if (dg.Children.Count == 0)
                throw new InvalidOperationException($"Empty SWF flower rendering for state={st}");
        }

        var countries = IcqAssetCatalog.LoadCountries(paths.FrontendDir);
        var packs = IcqAssetCatalog.LoadEmoticonPacks(paths.FrontendDir);
        if (countries.Count < 200 || packs.Count < 6)
            throw new InvalidOperationException($"Asset catalog incomplete: countries={countries.Count}, packs={packs.Count}");

        var matrix = QrSvgEncoder.EncodeMatrix("tg://login?token=SmokeCheckToken_12345");
        if (matrix.GetLength(0) < 21)
            throw new InvalidOperationException("QR matrix generation failed");

        byte[] sampleStripped = [0x01, 4, 4, 0x00, 0xFF, 0xD9];
        var jpeg = StrippedThumbDecoder.ToJpegBytes(sampleStripped);
        if (jpeg is null || jpeg.Length < 100)
            throw new InvalidOperationException("StrippedThumb decoding failed");

        using var tg = new TelegramService(paths, settings);
        _ = new WpfApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var mw = new MainWindow(theme, paths, settings, tg);
        var msgw = new MsgSessionWindow(theme, paths, settings, tg);
        var toast = new ToasterWindow(theme, tg);
        var av = new AvSessionWindow(theme, tg);

        mw.Measure(new System.Windows.Size(mw.Width, mw.Height));
        mw.Arrange(new Rect(0, 0, mw.Width, mw.Height));
        msgw.Measure(new System.Windows.Size(msgw.Width, msgw.Height));
        msgw.Arrange(new Rect(0, 0, msgw.Width, msgw.Height));
        toast.Measure(new System.Windows.Size(toast.Width, toast.Height));
        toast.Arrange(new Rect(0, 0, toast.Width, toast.Height));
        av.Measure(new System.Windows.Size(av.Width, av.Height));
        av.Arrange(new Rect(0, 0, av.Width, av.Height));

        av.Close();
        toast.Close();
        msgw.Close();
        mw.Close();

        Console.WriteLine($"SMOKE_OK strings={theme.Strings.Count} bitmaps={theme.Bitmaps.Count} countries={countries.Count} packs={packs.Count} qr={matrix.GetLength(0)}");
        return 0;
    }
}
