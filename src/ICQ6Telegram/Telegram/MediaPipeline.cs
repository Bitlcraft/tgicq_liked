using System.Collections.Concurrent;
using System.IO.Compression;
using ICQ6Telegram.Config;
using TL;
using WTelegram;
using Message = TL.Message;

namespace ICQ6Telegram.Telegram;

public sealed record CachedMedia(string FilePath, string ContentType, string FileName);

/// <summary>
/// High-concurrency media & sticker pipeline backed by WTelegramClient DC connections.
/// Deduplicates in-flight requests, caps concurrent DC downloads, recovers from expired file references,
/// caches files atomically to disk, and unzips .tgs Lottie stickers cleanly in C#.
/// </summary>
public sealed class MediaPipeline
{
    private readonly AppPaths _paths;
    private readonly SemaphoreSlim _semaphore = new(8, 8);
    private readonly ConcurrentDictionary<string, Task<CachedMedia?>> _inflight = new();

    // Fast in-memory descriptor maps so <img>/<video> requests avoid N+1 Telegram RPC calls
    private readonly ConcurrentDictionary<string, Photo> _messagePhotos = new();
    private readonly ConcurrentDictionary<string, Document> _messageDocs = new();
    private readonly ConcurrentDictionary<string, Photo> _photosById = new();
    private readonly ConcurrentDictionary<string, Document> _documentsById = new();
    private readonly ConcurrentDictionary<long, IPeerInfo> _peersByKey = new();

    public MediaPipeline(AppPaths paths)
    {
        _paths = paths;
    }

    public void RegisterPeer(long signedChatId, IPeerInfo peer) => _peersByKey[signedChatId] = peer;

    public void RegisterMessageMedia(string chatKey, int msgId, Photo? photo, Document? doc)
    {
        var key = $"{chatKey}_{msgId}";
        if (photo is not null)
        {
            _messagePhotos[key] = photo;
            _photosById[photo.id.ToString()] = photo;
        }
        if (doc is not null)
        {
            _messageDocs[key] = doc;
            _documentsById[doc.id.ToString()] = doc;
        }
    }

    public void RegisterPhoto(Photo photo) => _photosById[photo.id.ToString()] = photo;

    public void RegisterDocument(Document doc) => _documentsById[doc.id.ToString()] = doc;

    public bool TryGetCachedDocument(long docId, out Document? doc) =>
        _documentsById.TryGetValue(docId.ToString(), out doc);

    public string? FindExistingPath(string cacheKey)
    {
        var safe = SanitizeKey(cacheKey);
        foreach (var file in Directory.EnumerateFiles(_paths.MediaCacheDir, $"{safe}.*"))
        {
            if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                continue;
            var fi = new FileInfo(file);
            if (fi.Exists && fi.Length > 0)
                return file;
        }
        return null;
    }

    public async Task<CachedMedia?> ResolveAvatarAsync(Client? client, long signedChatId, Func<long, Task<IPeerInfo?>> resolvePeer)
    {
        var cacheKey = $"avatar_{signedChatId}";
        var existing = FindExistingPath(cacheKey);
        if (existing is not null)
            return new CachedMedia(existing, GuessMime(existing, null), Path.GetFileName(existing));

        if (client is null)
            return null;

        return await DeduplicatedDownloadAsync(cacheKey, ".jpg", "image/jpeg", $"avatar_{signedChatId}.jpg", async target =>
        {
            var peer = _peersByKey.GetValueOrDefault(signedChatId) ?? await resolvePeer(signedChatId);
            if (peer is null)
                return null;
            _peersByKey[signedChatId] = peer;

            await using var ms = new MemoryStream();
            var ft = await client.DownloadProfilePhotoAsync(peer, ms, big: false, miniThumb: false);
            if (ft == 0 || ms.Length == 0)
                return null;
            var ext = StorageFileTypeToExt(ft);
            var outPath = ChangeExt(target, ext);
            await File.WriteAllBytesAsync(outPath, ms.ToArray());
            return (outPath, GuessMime(outPath, null));
        });
    }

    public string? FindCachedMessageMediaPath(string chatKey, int msgId, bool thumb) =>
        FindExistingPath(thumb ? $"thumb_{chatKey}_{msgId}" : $"media_{chatKey}_{msgId}");

    public async Task<CachedMedia?> ResolveMessageMediaAsync(
        Client? client,
        string chatKey,
        int msgId,
        bool thumb,
        Func<string, int, Task<Message?>> refetchMessage,
        IProgress<(long Downloaded, long Total)>? progress = null)
    {
        var cacheKey = thumb ? $"thumb_{chatKey}_{msgId}" : $"media_{chatKey}_{msgId}";
        var existing = FindExistingPath(cacheKey);
        if (existing is not null)
            return new CachedMedia(existing, GuessMime(existing, null), Path.GetFileName(existing));

        if (client is null)
            return null;

        var msgKey = $"{chatKey}_{msgId}";
        return await DeduplicatedDownloadAsync(cacheKey, thumb ? ".jpg" : ".bin", "application/octet-stream", $"msg_{msgId}", async target =>
        {
            var photo = _messagePhotos.GetValueOrDefault(msgKey);
            var doc = _messageDocs.GetValueOrDefault(msgKey);

            if (photo is null && doc is null)
            {
                var fetched = await refetchMessage(chatKey, msgId);
                ExtractPhotoOrDoc(fetched, out photo, out doc);
                RegisterMessageMedia(chatKey, msgId, photo, doc);
            }

            if (photo is not null)
            {
                return await DownloadWithRefRefreshAsync(
                    async () => await DownloadPhotoToTempAsync(client, photo, thumb, target, progress),
                    async () =>
                    {
                        var fetched = await refetchMessage(chatKey, msgId);
                        ExtractPhotoOrDoc(fetched, out photo, out doc);
                        RegisterMessageMedia(chatKey, msgId, photo, doc);
                    });
            }

            if (doc is not null)
            {
                return await DownloadWithRefRefreshAsync(
                    async () => await DownloadDocToTempAsync(client, doc, thumb, target, progress),
                    async () =>
                    {
                        var fetched = await refetchMessage(chatKey, msgId);
                        ExtractPhotoOrDoc(fetched, out photo, out doc);
                        RegisterMessageMedia(chatKey, msgId, photo, doc);
                    });
            }

            return null;
        });
    }

    public async Task<CachedMedia?> ResolvePhotoByIdAsync(
        Client? client,
        long photoId,
        bool wantThumb,
        IProgress<(long Downloaded, long Total)>? progress = null)
    {
        if (client is null) return null;
        var cacheKey = wantThumb ? $"pthumb_{photoId}" : $"photo_{photoId}";
        var existing = FindExistingPath(cacheKey);
        if (existing is not null)
            return new CachedMedia(existing, GuessMime(existing, "image/jpeg"), Path.GetFileName(existing));
        if (!_photosById.TryGetValue(photoId.ToString(), out var photo))
            return null;
        return await DeduplicatedDownloadAsync(cacheKey, ".jpg", "image/jpeg", $"{photoId}.jpg",
            async target => await DownloadPhotoToTempAsync(client, photo, wantThumb, target, progress));
    }

    public async Task<CachedMedia?> ResolveDocumentAsync(
        Client? client,
        long docId,
        bool wantThumb,
        bool wantLottieJson,
        Func<Task<Document?>>? refetchDoc = null,
        IProgress<(long Downloaded, long Total)>? progress = null)
    {
        if (client is null)
            return null;

        if (!_documentsById.TryGetValue(docId.ToString(), out var doc) && refetchDoc is not null)
        {
            doc = await refetchDoc();
            if (doc is not null)
                RegisterDocument(doc);
        }

        if (wantLottieJson)
        {
            var lottieKey = $"lottie_{docId}";
            var cachedJson = FindExistingPath(lottieKey);
            if (cachedJson is not null)
                return new CachedMedia(cachedJson, "application/json", $"{docId}.json");
        }

        var cacheKey = wantThumb ? $"dthumb_{docId}" : $"doc_{docId}";
        var existing = FindExistingPath(cacheKey);
        if (existing is not null && !wantLottieJson)
            return new CachedMedia(existing, GuessMime(existing, doc?.mime_type), Path.GetFileName(existing));

        string? rawFilePath = existing;
        if (rawFilePath is null)
        {
            if (doc is null)
                return null;

            var downloaded = await DeduplicatedDownloadAsync(cacheKey, wantThumb ? ".webp" : GuessExtFromDoc(doc), doc.mime_type, $"{docId}", async target =>
                await DownloadWithRefRefreshAsync(
                    async () => await DownloadDocToTempAsync(client, doc!, wantThumb, target, progress),
                    async () =>
                    {
                        if (refetchDoc is null) return;
                        var refreshed = await refetchDoc();
                        if (refreshed is not null)
                        {
                            doc = refreshed;
                            RegisterDocument(doc);
                        }
                    }));

            if (downloaded is null)
                return null;
            rawFilePath = downloaded.FilePath;
            if (!wantLottieJson)
                return downloaded;
        }

        if (wantLottieJson)
        {
            var jsonOut = Path.Combine(_paths.MediaCacheDir, $"{SanitizeKey($"lottie_{docId}")}.json");
            if (!File.Exists(jsonOut))
            {
                var tmp = jsonOut + $".{Guid.NewGuid():N}.tmp";
                await using (var src = File.OpenRead(rawFilePath))
                await using (var gz = new GZipStream(src, CompressionMode.Decompress))
                await using (var dst = File.Create(tmp))
                {
                    await gz.CopyToAsync(dst);
                }
                File.Move(tmp, jsonOut, overwrite: true);
            }
            return new CachedMedia(jsonOut, "application/json", $"{docId}.json");
        }

        return new CachedMedia(rawFilePath, GuessMime(rawFilePath, doc?.mime_type), Path.GetFileName(rawFilePath));
    }

    private async Task<CachedMedia?> DeduplicatedDownloadAsync(
        string cacheKey,
        string defaultExt,
        string? defaultMime,
        string fileNameHint,
        Func<string, Task<(string FilePath, string Mime)?>> worker)
    {
        var existing = FindExistingPath(cacheKey);
        if (existing is not null)
            return new CachedMedia(existing, GuessMime(existing, defaultMime), Path.GetFileName(existing));

        var safe = SanitizeKey(cacheKey);
        var task = _inflight.GetOrAdd(safe, _ => ExecuteDownloadAsync(safe, defaultExt, defaultMime, fileNameHint, worker));
        try
        {
            return await task;
        }
        finally
        {
            _inflight.TryRemove(safe, out _);
        }
    }

    private async Task<CachedMedia?> ExecuteDownloadAsync(
        string safeKey,
        string defaultExt,
        string? defaultMime,
        string fileNameHint,
        Func<string, Task<(string FilePath, string Mime)?>> worker)
    {
        await _semaphore.WaitAsync();
        var tmpBase = Path.Combine(_paths.MediaCacheDir, $"{safeKey}.{Guid.NewGuid():N}.tmp");
        try
        {
            var res = await worker(tmpBase);
            if (res is null)
                return null;
            var (tempWritten, mime) = res.Value;
            if (!File.Exists(tempWritten) || new FileInfo(tempWritten).Length == 0)
                return null;

            var ext = Path.GetExtension(tempWritten);
            if (string.IsNullOrEmpty(ext) || ext == ".tmp")
                ext = ExtFromMime(mime, defaultExt);

            var finalPath = Path.Combine(_paths.MediaCacheDir, $"{safeKey}{ext}");
            File.Move(tempWritten, finalPath, overwrite: true);
            return new CachedMedia(finalPath, string.IsNullOrEmpty(mime) ? GuessMime(finalPath, defaultMime) : mime, fileNameHint);
        }
        finally
        {
            try
            {
                foreach (var leftover in Directory.EnumerateFiles(_paths.MediaCacheDir, $"{safeKey}.*.tmp*"))
                    File.Delete(leftover);
            }
            catch
            {
            }
            _semaphore.Release();
        }
    }

    private static async Task<(string FilePath, string Mime)?> DownloadWithRefRefreshAsync(
        Func<Task<(string FilePath, string Mime)?>> action,
        Func<Task> refresh)
    {
        try
        {
            return await action();
        }
        catch (RpcException rpc) when (rpc.Message.Contains("FILE_REFERENCE", StringComparison.OrdinalIgnoreCase))
        {
            await refresh();
            return await action();
        }
    }

    private static async Task<(string FilePath, string Mime)?> DownloadPhotoToTempAsync(Client client, Photo photo, bool thumb, string tmpPath, IProgress<(long, long)>? progress = null)
    {
        PhotoSizeBase? chosenSize = null;
        if (thumb && photo.sizes is { Length: > 0 })
        {
            chosenSize = photo.sizes
                .Where(s => s is not PhotoSizeEmpty and not PhotoStrippedSize and not PhotoPathSize)
                .OrderBy(s => s.Type == "m" ? 0 : s.Type == "s" ? 1 : s.Type == "x" ? 2 : 3)
                .FirstOrDefault();
        }

        var outPath = tmpPath + ".jpg";
        await using var fs = File.Create(outPath);
        Client.ProgressCallback? cb = progress is null ? null : (done, tot) => progress.Report((done, tot));
        var ft = await client.DownloadFileAsync(photo, fs, chosenSize, cb);
        var ext = StorageFileTypeToExt(ft);
        await fs.FlushAsync();
        if (fs.Length == 0)
            return null;
        if (ext != ".jpg")
        {
            fs.Close();
            var alt = tmpPath + ext;
            File.Move(outPath, alt, overwrite: true);
            return (alt, GuessMime(alt, null));
        }
        return (outPath, "image/jpeg");
    }

    private static async Task<(string FilePath, string Mime)?> DownloadDocToTempAsync(Client client, Document doc, bool thumb, string tmpPath, IProgress<(long, long)>? progress = null)
    {
        PhotoSizeBase? thumbSize = null;
        if (thumb)
        {
            var cachedSize = doc.thumbs?.OfType<PhotoCachedSize>().FirstOrDefault();
            if (cachedSize?.bytes is { Length: > 0 })
            {
                var cachedOut = tmpPath + ".jpg";
                await File.WriteAllBytesAsync(cachedOut, cachedSize.bytes);
                return (cachedOut, "image/jpeg");
            }

            thumbSize = doc.thumbs?
                .Where(s => s is not PhotoSizeEmpty and not PhotoStrippedSize and not PhotoPathSize)
                .LastOrDefault();
            if (thumbSize is null)
            {
                if (doc.mime_type is "image/webp" or "image/png" or "image/jpeg" or "image/gif" && doc.size <= 2_500_000)
                    thumbSize = null;
                else
                {
                    var stripped = doc.thumbs?.OfType<PhotoStrippedSize>().FirstOrDefault();
                    var jpeg = StrippedThumbDecoder.ToJpegBytes(stripped?.bytes);
                    if (jpeg is not null)
                    {
                        var strippedOut = tmpPath + ".jpg";
                        await File.WriteAllBytesAsync(strippedOut, jpeg);
                        return (strippedOut, "image/jpeg");
                    }
                    return null;
                }
            }
        }

        var ext = thumbSize is not null ? ".webp" : GuessExtFromDoc(doc);
        var outPath = tmpPath + ext;
        await using var fs = File.Create(outPath);
        long knownTotal = thumbSize is null ? doc.size : 0;
        Client.ProgressCallback? cb = progress is null ? null : (done, tot) => progress.Report((done, tot > 0 ? tot : knownTotal));
        var actualMime = await client.DownloadFileAsync(doc, fs, thumbSize, cb);
        await fs.FlushAsync();
        if (fs.Length == 0)
            return null;
        var resolvedMime = !string.IsNullOrEmpty(actualMime) ? actualMime : (thumbSize is not null ? "image/webp" : doc.mime_type);
        var betterExt = ExtFromMime(resolvedMime, ext);
        if (!string.Equals(betterExt, ext, StringComparison.OrdinalIgnoreCase))
        {
            fs.Close();
            var alt = tmpPath + betterExt;
            File.Move(outPath, alt, overwrite: true);
            return (alt, resolvedMime);
        }
        return (outPath, string.IsNullOrEmpty(resolvedMime) ? GuessMime(outPath, null) : resolvedMime);
    }

    public static void ExtractPhotoOrDoc(Message? msg, out Photo? photo, out Document? doc)
    {
        photo = null;
        doc = null;
        ExtractFromMedia(msg?.media, out photo, out doc);
    }

    private static void ExtractFromMedia(MessageMedia? media, out Photo? photo, out Document? doc)
    {
        photo = null;
        doc = null;
        switch (media)
        {
            case MessageMediaPhoto mp when mp.photo is Photo p:
                photo = p;
                break;
            case MessageMediaDocument md when md.document is Document d:
                doc = d;
                break;
            case MessageMediaWebPage mw when mw.webpage is WebPage wp:
                photo = wp.photo as Photo;
                doc = wp.document as Document;
                break;
            case MessageMediaPaidMedia mpm:
                foreach (var ext in mpm.extended_media ?? [])
                {
                    if (ext is MessageExtendedMedia em)
                    {
                        ExtractFromMedia(em.media, out photo, out doc);
                        if (photo is not null || doc is not null) break;
                    }
                }
                break;
            case MessageMediaStory ms when ms.story is StoryItem si:
                ExtractFromMedia(si.media, out photo, out doc);
                break;
        }
    }

    private static string ChangeExt(string basePath, string ext)
    {
        var dir = Path.GetDirectoryName(basePath)!;
        var name = Path.GetFileNameWithoutExtension(basePath);
        return Path.Combine(dir, name + ext);
    }

    private static string StorageFileTypeToExt(Storage_FileType ft) => ft switch
    {
        Storage_FileType.png => ".png",
        Storage_FileType.gif => ".gif",
        Storage_FileType.webp => ".webp",
        Storage_FileType.mp4 => ".mp4",
        Storage_FileType.mov => ".mov",
        Storage_FileType.mp3 => ".mp3",
        Storage_FileType.pdf => ".pdf",
        _ => ".jpg"
    };

    private static string GuessExtFromDoc(Document doc)
    {
        var fname = doc.attributes.OfType<DocumentAttributeFilename>().FirstOrDefault()?.file_name;
        if (!string.IsNullOrEmpty(fname))
        {
            var ext = Path.GetExtension(fname);
            if (!string.IsNullOrEmpty(ext))
                return ext.ToLowerInvariant();
        }
        return ExtFromMime(doc.mime_type, ".bin");
    }

    public static string ExtFromMime(string? mime, string fallback) => (mime ?? "").ToLowerInvariant() switch
    {
        "image/jpeg" or "image/jpg" => ".jpg",
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/gif" => ".gif",
        "video/mp4" => ".mp4",
        "video/webm" => ".webm",
        "audio/ogg" or "application/ogg" => ".ogg",
        "audio/mpeg" => ".mp3",
        "application/x-tgsticker" => ".tgs",
        "application/pdf" => ".pdf",
        _ => fallback
    };

    public static string GuessMime(string path, string? hintMime)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".mp4" or ".m4v" => "video/mp4",
            ".webm" => "video/webm",
            ".ogg" or ".oga" or ".opus" => "audio/ogg",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".tgs" => "application/x-tgsticker",
            ".json" => "application/json",
            ".pdf" => "application/pdf",
            _ => !string.IsNullOrEmpty(hintMime) ? hintMime! : "application/octet-stream"
        };
    }

    private static string SanitizeKey(string key) =>
        new(key.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());
}
