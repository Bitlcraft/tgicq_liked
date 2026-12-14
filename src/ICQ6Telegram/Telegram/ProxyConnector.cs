using System.Net;
using System.Net.Sockets;
using System.Text;
using ICQ6Telegram.Config;
using WTelegram;

namespace ICQ6Telegram.Telegram;

/// <summary>
/// Pure C# SOCKS5 / HTTP CONNECT / MTProto proxy integration for WTelegramClient.
/// </summary>
public static class ProxyConnector
{
    public static void ApplyToClient(Client client, AppSettings settings)
    {
        var kind = (settings.ProxyType ?? "none").Trim().ToLowerInvariant();
        if (kind == "mtproto")
        {
            var url = BuildMtprotoUrl(settings);
            if (!string.IsNullOrEmpty(url))
                client.MTProxyUrl = url;
            return;
        }

        if (kind is "socks5" or "http" && !string.IsNullOrWhiteSpace(settings.ProxyHost) && settings.ProxyPort > 0)
        {
            client.TcpHandler = (targetHost, targetPort) => ConnectViaProxyAsync(settings, targetHost, targetPort);
        }
    }

    public static string? BuildMtprotoUrl(AppSettings settings)
    {
        var raw = (settings.ProxyMtprotoLinkOrDefault() ?? "").Trim();
        if (!string.IsNullOrEmpty(raw))
        {
            if (raw.StartsWith("tg://", StringComparison.OrdinalIgnoreCase))
                return "https://t.me/" + raw["tg://".Length..];
            return raw;
        }
        if (!string.IsNullOrWhiteSpace(settings.ProxyHost) && settings.ProxyPort > 0 && !string.IsNullOrWhiteSpace(settings.ProxyPassword))
        {
            return $"https://t.me/proxy?server={Uri.EscapeDataString(settings.ProxyHost.Trim())}&port={settings.ProxyPort}&secret={Uri.EscapeDataString(settings.ProxyPassword.Trim())}";
        }
        return null;
    }

    private static string? ProxyMtprotoLinkOrDefault(this AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.ProxyMtprotoUrl) ? null : settings.ProxyMtprotoUrl;

    public static async Task<TcpClient> ConnectViaProxyAsync(AppSettings settings, string targetHost, int targetPort, CancellationToken ct = default)
    {
        var kind = (settings.ProxyType ?? "none").Trim().ToLowerInvariant();
        var proxyHost = settings.ProxyHost.Trim();
        int proxyPort = settings.ProxyPort;
        if (string.IsNullOrEmpty(proxyHost) || proxyPort <= 0 || proxyPort > 65535)
            throw new InvalidOperationException("Не указан корректный хост или порт прокси.");

        var tcp = new TcpClient { NoDelay = true };
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));
            await tcp.ConnectAsync(proxyHost, proxyPort, timeoutCts.Token);
            var stream = tcp.GetStream();

            if (kind == "socks5")
            {
                await HandshakeSocks5Async(stream, targetHost, targetPort, settings.ProxyUsername, settings.ProxyPassword, timeoutCts.Token);
                return tcp;
            }
            if (kind == "http")
            {
                await HandshakeHttpConnectAsync(stream, targetHost, targetPort, settings.ProxyUsername, settings.ProxyPassword, timeoutCts.Token);
                return tcp;
            }

            return tcp;
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    private static async Task HandshakeSocks5Async(NetworkStream stream, string targetHost, int targetPort, string user, string pass, CancellationToken ct)
    {
        bool hasCreds = !string.IsNullOrEmpty(user);
        byte[] greet = hasCreds ? [0x05, 0x02, 0x00, 0x02] : [0x05, 0x01, 0x00];
        await stream.WriteAsync(greet, ct);

        var methodResp = new byte[2];
        await ReadExactAsync(stream, methodResp, ct);
        if (methodResp[0] != 0x05)
            throw new IOException("SOCKS5 сервер вернул неверную версию протокола.");

        if (methodResp[1] == 0x02)
        {
            if (!hasCreds) throw new IOException("SOCKS5 требует логин и пароль.");
            var ub = Encoding.UTF8.GetBytes(user);
            var pb = Encoding.UTF8.GetBytes(pass ?? "");
            if (ub.Length > 255 || pb.Length > 255) throw new IOException("Логин или пароль прокси слишком длинные.");

            var auth = new byte[3 + ub.Length + pb.Length];
            auth[0] = 0x01;
            auth[1] = (byte)ub.Length;
            ub.CopyTo(auth, 2);
            auth[2 + ub.Length] = (byte)pb.Length;
            pb.CopyTo(auth, 3 + ub.Length);
            await stream.WriteAsync(auth, ct);

            var authResp = new byte[2];
            await ReadExactAsync(stream, authResp, ct);
            if (authResp[1] != 0x00)
                throw new IOException("SOCKS5 авторизация отклонена (неверный логин или пароль).");
        }
        else if (methodResp[1] != 0x00)
        {
            throw new IOException($"SOCKS5 метод авторизации 0x{methodResp[1]:X2} не поддерживается.");
        }

        // CONNECT request
        var req = new List<byte> { 0x05, 0x01, 0x00 };
        if (IPAddress.TryParse(targetHost, out var ip))
        {
            var addrBytes = ip.GetAddressBytes();
            req.Add(ip.AddressFamily == AddressFamily.InterNetworkV6 ? (byte)0x04 : (byte)0x01);
            req.AddRange(addrBytes);
        }
        else
        {
            var hb = Encoding.ASCII.GetBytes(targetHost);
            req.Add(0x03);
            req.Add((byte)hb.Length);
            req.AddRange(hb);
        }
        req.Add((byte)(targetPort >> 8));
        req.Add((byte)(targetPort & 0xFF));
        await stream.WriteAsync(req.ToArray(), ct);

        var head = new byte[4];
        await ReadExactAsync(stream, head, ct);
        if (head[1] != 0x00)
            throw new IOException($"SOCKS5 ошибка подключения: код 0x{head[1]:X2}.");

        int extraLen = head[3] switch
        {
            0x01 => 4 + 2,
            0x04 => 16 + 2,
            0x03 => -1,
            _ => throw new IOException("SOCKS5 неизвестный тип адреса ответа.")
        };
        if (extraLen < 0)
        {
            var lenBuf = new byte[1];
            await ReadExactAsync(stream, lenBuf, ct);
            extraLen = lenBuf[0] + 2;
        }
        var tail = new byte[extraLen];
        await ReadExactAsync(stream, tail, ct);
    }

    private static async Task HandshakeHttpConnectAsync(NetworkStream stream, string targetHost, int targetPort, string user, string pass, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.Append($"CONNECT {targetHost}:{targetPort} HTTP/1.1\r\n");
        sb.Append($"Host: {targetHost}:{targetPort}\r\n");
        if (!string.IsNullOrEmpty(user))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{pass}"));
            sb.Append($"Proxy-Authorization: Basic {token}\r\n");
        }
        sb.Append("\r\n");

        var reqBytes = Encoding.ASCII.GetBytes(sb.ToString());
        await stream.WriteAsync(reqBytes, ct);

        var headerBuf = new List<byte>(512);
        var b = new byte[1];
        while (headerBuf.Count < 8192)
        {
            int n = await stream.ReadAsync(b, ct);
            if (n <= 0) throw new IOException("HTTP прокси закрыл соединение.");
            headerBuf.Add(b[0]);
            int cnt = headerBuf.Count;
            if (cnt >= 4 && headerBuf[cnt - 4] == '\r' && headerBuf[cnt - 3] == '\n' && headerBuf[cnt - 2] == '\r' && headerBuf[cnt - 1] == '\n')
                break;
        }

        var responseText = Encoding.ASCII.GetString(headerBuf.ToArray());
        var firstLine = responseText.Split(["\r\n"], StringSplitOptions.None)[0];
        if (!firstLine.Contains(" 200 ", StringComparison.Ordinal) && !firstLine.EndsWith(" 200", StringComparison.Ordinal))
            throw new IOException($"HTTP прокси отклонил CONNECT: {firstLine}");
    }

    public static async Task<(bool Ok, string Message)> TestConnectionAsync(AppSettings settings)
    {
        var kind = (settings.ProxyType ?? "none").Trim().ToLowerInvariant();
        if (kind == "none")
            return (true, "Прокси отключён (прямое подключение).");

        if (kind == "mtproto")
        {
            var url = BuildMtprotoUrl(settings);
            if (string.IsNullOrEmpty(url))
                return (false, "Укажите ссылку https://t.me/proxy?... или хост/порт/secret.");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                return (false, "Некорректная MTProto ссылка.");
            var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
            string? host = null;
            int port = 443;
            foreach (var kv in query)
            {
                var eq = kv.IndexOf('=');
                if (eq <= 0) continue;
                var k = kv[..eq].ToLowerInvariant();
                var v = Uri.UnescapeDataString(kv[(eq + 1)..]);
                if (k == "server") host = v;
                else if (k == "port" && int.TryParse(v, out var p)) port = p;
            }
            if (string.IsNullOrWhiteSpace(host))
                return (false, "В MTProto ссылке отсутствует server=...");
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(host, port).WaitAsync(TimeSpan.FromSeconds(5));
            return (true, $"MTProto узел {host}:{port} доступен.");
        }

        try
        {
            // Test proxy tunnel against Telegram DC2 public endpoint
            using var tcp = await ConnectViaProxyAsync(settings, "149.154.167.51", 443);
            return (true, $"Туннель {kind.ToUpperInvariant()} до Telegram успешно установлен!");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static async Task ReadExactAsync(NetworkStream s, byte[] buf, CancellationToken ct)
    {
        int read = 0;
        while (read < buf.Length)
        {
            int n = await s.ReadAsync(buf.AsMemory(read, buf.Length - read), ct);
            if (n <= 0) throw new EndOfStreamException("Соединение с прокси неожиданно разорвано.");
            read += n;
        }
    }
}
