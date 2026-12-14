using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace ICQ6Telegram.Config;

public sealed record CountryDto(
    string Code,
    string Name,
    string Iso,
    string? FlagUrl
);

public sealed record EmoticonItemDto(
    string Id,
    string Title,
    string Url,
    string[] Keys
);

public sealed record EmoticonPackDto(
    string Id,
    string Title,
    List<EmoticonItemDto> Items
);

public sealed class AppSettings
{
    [JsonPropertyName("sound_enabled")]
    public bool SoundEnabled { get; set; } = true;

    [JsonPropertyName("sound_volume")]
    public double SoundVolume { get; set; } = 0.75;

    [JsonPropertyName("sound_incoming_msg")]
    public bool SoundIncomingMsg { get; set; } = true;

    [JsonPropertyName("sound_incoming_group")]
    public bool SoundIncomingGroup { get; set; } = true;

    [JsonPropertyName("sound_outgoing_msg")]
    public bool SoundOutgoingMsg { get; set; } = false;

    [JsonPropertyName("sound_incoming_call")]
    public bool SoundIncomingCall { get; set; } = true;

    [JsonPropertyName("sound_sign_in")]
    public bool SoundSignIn { get; set; } = true;

    [JsonPropertyName("sound_file_done")]
    public bool SoundFileDone { get; set; } = true;

    [JsonPropertyName("sound_only_when_unfocused")]
    public bool SoundOnlyWhenUnfocused { get; set; } = false;

    [JsonPropertyName("toaster_enabled")]
    public bool ToasterEnabled { get; set; } = true;

    [JsonPropertyName("notify_when_chat_focused")]
    public bool NotifyWhenChatFocused { get; set; } = false;

    [JsonPropertyName("stealth_read")]
    public bool StealthRead { get; set; } = false;

    [JsonPropertyName("chat_style")]
    public string ChatStyle { get; set; } = "icq_classic";

    [JsonPropertyName("send_on_enter")]
    public bool SendOnEnter { get; set; } = true;

    [JsonPropertyName("font_family")]
    public string FontFamily { get; set; } = "Tahoma";

    [JsonPropertyName("font_size")]
    public int FontSize { get; set; } = 11;

    [JsonPropertyName("font_color")]
    public string FontColor { get; set; } = "#000000";

    [JsonPropertyName("language")]
    public string Language { get; set; } = "ru";

    [JsonPropertyName("last_phone")]
    public string LastPhone { get; set; } = "+7";

    [JsonPropertyName("dock_mode")]
    public string DockMode { get; set; } = "none"; // none | left | right

    [JsonPropertyName("auto_start")]
    public bool AutoStart { get; set; } = false;

    [JsonPropertyName("start_minimized")]
    public bool StartMinimized { get; set; } = false;

    [JsonPropertyName("proxy_type")]
    public string ProxyType { get; set; } = "none"; // none | socks5 | http | mtproto

    [JsonPropertyName("proxy_host")]
    public string ProxyHost { get; set; } = "";

    [JsonPropertyName("proxy_port")]
    public int ProxyPort { get; set; } = 1080;

    [JsonPropertyName("proxy_username")]
    public string ProxyUsername { get; set; } = "";

    [JsonPropertyName("proxy_password")]
    public string ProxyPassword { get; set; } = "";

    [JsonPropertyName("proxy_mtproto_url")]
    public string ProxyMtprotoUrl { get; set; } = "";

    [JsonPropertyName("audio_input_device")]
    public string AudioInputDevice { get; set; } = "";

    [JsonPropertyName("audio_output_device")]
    public string AudioOutputDevice { get; set; } = "";

    [JsonPropertyName("video_camera_device")]
    public string VideoCameraDevice { get; set; } = "";
}

public sealed class AppPaths
{
    public string BaseDir { get; }
    public string RuntimeDir { get; }
    public string FrontendDir { get; }
    public string DataDir { get; }
    public string MediaCacheDir { get; }
    public string SessionPath { get; }
    public string UpdateStatePath { get; }
    public string SettingsPath { get; }

    public AppPaths(string? overrideBaseDir = null, string? overrideRuntimeDir = null)
    {
        BaseDir = overrideBaseDir ?? DiscoverRepoOrAppRoot();
        RuntimeDir = overrideRuntimeDir ?? AppContext.BaseDirectory;
        FrontendDir = Path.Combine(BaseDir, "frontend");
        DataDir = Path.Combine(RuntimeDir, "data");
        MediaCacheDir = Path.Combine(DataDir, "media_cache");
        SessionPath = Path.Combine(DataDir, "WTelegram.session");
        UpdateStatePath = Path.Combine(DataDir, "UpdateState.json");
        SettingsPath = Path.Combine(DataDir, "settings.json");

        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(MediaCacheDir);
    }

    private static string DiscoverRepoOrAppRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "frontend")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        return AppContext.BaseDirectory;
    }

    public (int ApiId, string ApiHash) LoadApiCredentials()
    {
        var candidates = new List<string>
        {
            Path.Combine(RuntimeDir, ".env"),
            Path.Combine(BaseDir, ".env")
        };
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                candidates.Add(Path.Combine(dir.FullName, ".env"));
                dir = dir.Parent;
            }
        }

        foreach (var envFile in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(envFile))
                LoadEnvFile(envFile);
        }

        var rawId = Environment.GetEnvironmentVariable("TG_API_ID")?.Trim();
        var rawHash = Environment.GetEnvironmentVariable("TG_API_HASH")?.Trim();
        if (!int.TryParse(rawId, out var apiId) || apiId <= 0 || string.IsNullOrWhiteSpace(rawHash))
        {
            throw new InvalidOperationException("TG_API_ID and TG_API_HASH must be configured in .env or environment.");
        }
        return (apiId, rawHash);
    }

    private static void LoadEnvFile(string path)
    {
        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                continue;
            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim().Trim('"', '\'');
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                Environment.SetEnvironmentVariable(key, val);
        }
    }

    public AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var parsed = JsonSerializer.Deserialize<AppSettings>(json);
                if (parsed is not null)
                    return parsed;
            }
        }
        catch
        {
        }
        return new AppSettings();
    }

    public void SaveSettings(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(SettingsPath, json);
    }
}

public static class IcqAssetCatalog
{
    public static List<CountryDto> LoadCountries(string frontendDir)
    {
        var result = new List<CountryDto>();
        var countriesPath = Path.Combine(frontendDir, "config", "Countries.xml");
        if (!File.Exists(countriesPath))
            return result;

        var flagFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var stylePath = Path.Combine(frontendDir, "icqApp", "theme", "MUICoreLib", "CountriesFlags.style.box");
        if (File.Exists(stylePath))
        {
            try
            {
                var styleDoc = XDocument.Load(stylePath);
                foreach (var bmp in styleDoc.Descendants().Where(e => e.Name.LocalName == "bitmap"))
                {
                    var id = bmp.Attribute("id")?.Value ?? "";
                    var src = bmp.Attribute("src")?.Value ?? "";
                    if (id.StartsWith("i.F_", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(src))
                    {
                        var fileName = Path.GetFileName(src);
                        flagFiles[id[4..]] = Path.Combine(frontendDir, "icqApp", "theme", "IMAGES", "Common", "IcqCountriesFlags", fileName);
                    }
                }
            }
            catch
            {
            }
        }

        try
        {
            var doc = XDocument.Load(countriesPath);
            var seen = new HashSet<string>();
            foreach (var item in doc.Descendants().Where(e => e.Name.LocalName == "i"))
            {
                var code = item.Attribute("c")?.Value?.Trim() ?? "";
                var name = item.Attribute("d")?.Value?.Trim() ?? "";
                var iso = item.Attribute("i")?.Value?.Trim() ?? "";
                if (string.IsNullOrEmpty(code) || code == "0" || string.IsNullOrEmpty(name))
                    continue;
                if (!seen.Add($"{code}:{name}"))
                    continue;
                flagFiles.TryGetValue(code, out var flagUrl);
                result.Add(new CountryDto(code, name, iso, flagUrl));
            }
            // Promote Russia (+7) and USA (+1) near top for convenience
            result = result
                .OrderBy(c => c.Code == "7" ? 0 : c.Code == "1" ? 1 : 2)
                .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
        }
        return result;
    }

    public static List<EmoticonPackDto> LoadEmoticonPacks(string frontendDir)
    {
        var packs = new List<EmoticonPackDto>();
        var bartDir = Path.Combine(frontendDir, "bart");
        if (!Directory.Exists(bartDir))
            return packs;

        foreach (var manifest in Directory.EnumerateFiles(bartDir, "manifest.xml", SearchOption.AllDirectories).OrderBy(p => p))
        {
            try
            {
                var doc = XDocument.Load(manifest);
                var resSet = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "RESSET");
                if (resSet is null)
                    continue;
                var packDir = Path.GetDirectoryName(manifest)!;
                var relDir = Path.GetRelativePath(frontendDir, packDir).Replace('\\', '/');
                var packId = resSet.Attribute("ID")?.Value ?? Path.GetFileName(packDir);
                var packTitle = resSet.Elements().FirstOrDefault(e => e.Name.LocalName == "NAME")?.Attribute("TEXT")?.Value ?? packId;

                var items = new List<EmoticonItemDto>();
                int idx = 0;
                foreach (var rec in resSet.Elements().Where(e => e.Name.LocalName == "RESREC"))
                {
                    var file = rec.Attribute("FILE")?.Value;
                    if (string.IsNullOrWhiteSpace(file))
                        continue;
                    var keys = rec.Elements()
                        .Where(e => e.Name.LocalName == "KEY")
                        .Select(e => e.Attribute("TEXT")?.Value ?? "")
                        .Where(k => !string.IsNullOrWhiteSpace(k))
                        .ToArray();
                    if (keys.Length == 0)
                        keys = new[] { $":{Path.GetFileNameWithoutExtension(file)}:" };
                    var title = rec.Elements()
                        .FirstOrDefault(e => e.Name.LocalName == "NAME")?.Attribute("TEXT")?.Value
                        ?? Path.GetFileNameWithoutExtension(file);
                    items.Add(new EmoticonItemDto(
                        $"{packId}_{idx++}",
                        title,
                        Path.Combine(packDir, file),
                        keys
                    ));
                }
                if (items.Count > 0)
                    packs.Add(new EmoticonPackDto(packId, packTitle, items));
            }
            catch
            {
            }
        }
        return packs;
    }

    public static Dictionary<string, string> LoadSoundCatalog(string frontendDir)
    {
        var sounds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var soundsDir = Path.Combine(frontendDir, "sounds", "Default");
        if (!Directory.Exists(soundsDir))
            return sounds;
        foreach (var file in Directory.EnumerateFiles(soundsDir))
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is ".mp3" or ".wav" or ".ogg")
            {
                sounds[Path.GetFileNameWithoutExtension(file)] = file;
            }
        }
        return sounds;
    }

    public static List<object> DefaultMoods() =>
    [
        new { id = "online", label = "Готов поболтать", emoji = "🟢" },
        new { id = "coffee", label = "Пью кофе", emoji = "☕" },
        new { id = "work", label = "Работаю", emoji = "💼" },
        new { id = "music", label = "Слушаю музыку", emoji = "🎵" },
        new { id = "gaming", label = "Играю", emoji = "🎮" },
        new { id = "dnd", label = "Не беспокоить", emoji = "⛔" },
        new { id = "love", label = "Влюблён", emoji = "❤️" },
    ];
}
