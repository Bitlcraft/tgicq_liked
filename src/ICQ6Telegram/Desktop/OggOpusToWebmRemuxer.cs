using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Pure native C# RFC 3533/7845 OggOpus -> minimal WebM (A_OPUS) container remuxer.
/// Allows stock Windows 10/11 Media Foundation (which registers .webm + Opus decoder but omits .ogg
/// unless Web Media Extensions is installed) to decode Telegram .ogg voice notes directly to PCM
/// with zero external DLLs or executables.
/// </summary>
internal static class OggOpusToWebmRemuxer
{
    public static bool TryPrepareMediaFoundationAudioFile(string srcPath, out string mfReadablePath, out string? tempFileToDelete)
    {
        mfReadablePath = srcPath;
        tempFileToDelete = null;
        if (!File.Exists(srcPath))
            return false;

        Span<byte> hdr = stackalloc byte[4];
        using (var fs = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            if (fs.Read(hdr) < 4)
                return false;
        }

        // Case 1: Already EBML / WebM container saved with an .ogg extension
        if (hdr[0] == 0x1A && hdr[1] == 0x45 && hdr[2] == 0xDF && hdr[3] == 0xA3)
        {
            if (!srcPath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
            {
                var tmp = Path.Combine(Path.GetTempPath(), $"icq6_aud_{Guid.NewGuid():N}.webm");
                File.Copy(srcPath, tmp, overwrite: true);
                mfReadablePath = tmp;
                tempFileToDelete = tmp;
            }
            return true;
        }

        // Case 2: OggS container (OpusHead) -> remux into temporary .webm for MF SourceReader
        if (hdr[0] == (byte)'O' && hdr[1] == (byte)'g' && hdr[2] == (byte)'g' && hdr[3] == (byte)'S')
        {
            var raw = File.ReadAllBytes(srcPath);
            if (!TryRemuxOggOpusToWebmBytes(raw, out var webmBytes))
                return false;

            var tmp = Path.Combine(Path.GetTempPath(), $"icq6_opus_{Guid.NewGuid():N}.webm");
            File.WriteAllBytes(tmp, webmBytes);
            mfReadablePath = tmp;
            tempFileToDelete = tmp;
            return true;
        }

        return true;
    }

    public static bool TryRemuxOggOpusToWebmBytes(byte[] oggBytes, out byte[] webmBytes)
    {
        webmBytes = [];
        var packets = ParseOggPackets(oggBytes);
        if (packets.Count < 3)
            return false;

        byte[] opusHead = packets[0];
        if (opusHead.Length < 19 || Encoding.ASCII.GetString(opusHead, 0, 8) != "OpusHead")
            return false;

        int channels = Math.Clamp((int)opusHead[9], 1, 8);
        ushort preSkip = BinaryPrimitives.ReadUInt16LittleEndian(opusHead.AsSpan(10, 2));

        // Packets 0 = OpusHead, 1 = OpusTags (skip), 2..N-1 = raw Opus audio frames
        var audioFrames = new List<(long TsMs, byte[] Data)>(packets.Count);
        double sampleCursor = 0;
        for (int i = 2; i < packets.Count; i++)
        {
            var pkt = packets[i];
            if (pkt.Length == 0)
                continue;
            long tsMs = (long)Math.Round(sampleCursor * 1000.0 / 48000.0);
            audioFrames.Add((tsMs, pkt));
            sampleCursor += GetOpusPacketSamples48k(pkt);
        }

        if (audioFrames.Count == 0)
            return false;

        double totalMs = Math.Max(1.0, sampleCursor * 1000.0 / 48000.0);
        ulong codecDelayNs = (ulong)Math.Round(preSkip * 1_000_000_000.0 / 48000.0);

        using var outMs = new MemoryStream(oggBytes.Length + 512);

        // EBML header (0x1A45DFA3)
        WriteElement(outMs, 0x1A45DFA3, s =>
        {
            WriteUIntElement(s, 0x4286, 1); // EBMLVersion
            WriteUIntElement(s, 0x42F7, 1); // EBMLReadVersion
            WriteUIntElement(s, 0x42F2, 4); // EBMLMaxIDLength
            WriteUIntElement(s, 0x42F3, 8); // EBMLMaxSizeLength
            WriteAsciiElement(s, 0x4282, "webm"); // DocType
            WriteUIntElement(s, 0x4287, 4); // DocTypeVersion
            WriteUIntElement(s, 0x4285, 2); // DocTypeReadVersion
        });

        // Segment (0x18538067)
        WriteElement(outMs, 0x18538067, seg =>
        {
            // Info (0x1549A966)
            WriteElement(seg, 0x1549A966, info =>
            {
                WriteUIntElement(info, 0x2AD7B1, 1_000_000); // TimecodeScale = 1ms
                WriteAsciiElement(info, 0x4D80, "ICQ6");     // MuxingApp
                WriteAsciiElement(info, 0x5741, "ICQ6");     // WritingApp
                WriteFloat64Element(info, 0x4489, totalMs);  // Duration
            });

            // Tracks (0x1654AE6B)
            WriteElement(seg, 0x1654AE6B, tracks =>
            {
                WriteElement(tracks, 0xAE, entry => // TrackEntry
                {
                    WriteUIntElement(entry, 0xD7, 1);        // TrackNumber
                    WriteUIntElement(entry, 0x73C5, 1);      // TrackUID
                    WriteUIntElement(entry, 0x83, 2);        // TrackType = Audio
                    WriteAsciiElement(entry, 0x86, "A_OPUS"); // CodecID
                    WriteBytesElement(entry, 0x63A2, opusHead); // CodecPrivate = OpusHead
                    if (codecDelayNs > 0)
                        WriteUIntElement(entry, 0x56AA, codecDelayNs); // CodecDelay
                    WriteUIntElement(entry, 0x56BB, 80_000_000);       // SeekPreRoll = 80ms

                    WriteElement(entry, 0xE1, aud => // Audio settings
                    {
                        WriteFloat64Element(aud, 0xB5, 48000.0);        // SamplingFrequency
                        WriteUIntElement(aud, 0x9F, (ulong)channels);   // Channels
                    });
                });
            });

            // Clusters (new Cluster every <= 28s so SimpleBlock relative Int16 timecode never overflows)
            int idx = 0;
            while (idx < audioFrames.Count)
            {
                long clusterStartMs = audioFrames[idx].TsMs;
                WriteElement(seg, 0x1F43B675, cluster =>
                {
                    Span<byte> relBe = stackalloc byte[2];
                    WriteUIntElement(cluster, 0xE7, (ulong)Math.Max(0, clusterStartMs));
                    while (idx < audioFrames.Count)
                    {
                        long rel = audioFrames[idx].TsMs - clusterStartMs;
                        if (rel > 28_000)
                            break;

                        var pkt = audioFrames[idx].Data;
                        int blockLen = 4 + pkt.Length;
                        WriteId(cluster, 0xA3); // SimpleBlock
                        WriteVintSize(cluster, blockLen);
                        cluster.WriteByte(0x81); // Track #1 VINT
                        BinaryPrimitives.WriteInt16BigEndian(relBe, (short)Math.Clamp(rel, short.MinValue, short.MaxValue));
                        cluster.Write(relBe);
                        cluster.WriteByte(0x80); // Keyframe flag
                        cluster.Write(pkt, 0, pkt.Length);
                        idx++;
                    }
                });
            }
        });

        webmBytes = outMs.ToArray();
        return true;
    }

    private static List<byte[]> ParseOggPackets(byte[] data)
    {
        var result = new List<byte[]>();
        using var curPacket = new MemoryStream();
        int pos = 0;
        while (pos + 27 <= data.Length)
        {
            if (data[pos] != (byte)'O' || data[pos + 1] != (byte)'g' || data[pos + 2] != (byte)'g' || data[pos + 3] != (byte)'S')
                break;

            int numSegs = data[pos + 26];
            int segTableStart = pos + 27;
            int payloadPos = segTableStart + numSegs;
            if (payloadPos > data.Length)
                break;

            for (int s = 0; s < numSegs; s++)
            {
                int segLen = data[segTableStart + s];
                if (payloadPos + segLen > data.Length)
                    return result;

                curPacket.Write(data, payloadPos, segLen);
                payloadPos += segLen;

                if (segLen < 255)
                {
                    result.Add(curPacket.ToArray());
                    curPacket.SetLength(0);
                }
            }
            pos = payloadPos;
        }
        if (curPacket.Length > 0)
            result.Add(curPacket.ToArray());
        return result;
    }

    private static int GetOpusPacketSamples48k(byte[] pkt)
    {
        if (pkt.Length == 0)
            return 960;
        byte toc = pkt[0];
        int config = (toc >> 3) & 0x1F;
        int samplesPerFrame = config switch
        {
            <= 11 => (config & 3) switch { 0 => 480, 1 => 960, 2 => 1920, _ => 2880 },
            <= 15 => (config & 1) == 0 ? 480 : 960,
            _ => (config & 3) switch { 0 => 120, 1 => 240, 2 => 480, _ => 960 }
        };
        int code = toc & 0x03;
        int frames = code switch
        {
            0 => 1,
            1 => 2,
            2 => 2,
            _ => pkt.Length > 1 ? Math.Max(1, pkt[1] & 0x3F) : 1
        };
        return samplesPerFrame * frames;
    }

    private static void WriteElement(Stream dst, uint id, Action<MemoryStream> build)
    {
        using var inner = new MemoryStream();
        build(inner);
        WriteId(dst, id);
        WriteVintSize(dst, (int)inner.Length);
        inner.Position = 0;
        inner.CopyTo(dst);
    }

    private static void WriteUIntElement(Stream dst, uint id, ulong value)
    {
        int len = 1;
        ulong v = value;
        while ((v >>= 8) != 0) len++;
        WriteId(dst, id);
        WriteVintSize(dst, len);
        for (int i = len - 1; i >= 0; i--)
            dst.WriteByte((byte)((value >> (8 * i)) & 0xFF));
    }

    private static void WriteFloat64Element(Stream dst, uint id, double value)
    {
        WriteId(dst, id);
        WriteVintSize(dst, 8);
        Span<byte> buf = stackalloc byte[8];
        BinaryPrimitives.WriteDoubleBigEndian(buf, value);
        dst.Write(buf);
    }

    private static void WriteAsciiElement(Stream dst, uint id, string ascii) =>
        WriteBytesElement(dst, id, Encoding.ASCII.GetBytes(ascii));

    private static void WriteBytesElement(Stream dst, uint id, byte[] data)
    {
        WriteId(dst, id);
        WriteVintSize(dst, data.Length);
        dst.Write(data, 0, data.Length);
    }

    private static void WriteId(Stream dst, uint id)
    {
        if (id > 0xFFFFFF) { dst.WriteByte((byte)(id >> 24)); dst.WriteByte((byte)(id >> 16)); dst.WriteByte((byte)(id >> 8)); dst.WriteByte((byte)id); }
        else if (id > 0xFFFF) { dst.WriteByte((byte)(id >> 16)); dst.WriteByte((byte)(id >> 8)); dst.WriteByte((byte)id); }
        else if (id > 0xFF) { dst.WriteByte((byte)(id >> 8)); dst.WriteByte((byte)id); }
        else { dst.WriteByte((byte)id); }
    }

    private static void WriteVintSize(Stream dst, int len)
    {
        if (len < 126)
        {
            dst.WriteByte((byte)(0x80 | len));
        }
        else if (len < 16382)
        {
            dst.WriteByte((byte)(0x40 | (len >> 8)));
            dst.WriteByte((byte)(len & 0xFF));
        }
        else
        {
            dst.WriteByte((byte)(0x10 | ((len >> 24) & 0x0F)));
            dst.WriteByte((byte)((len >> 16) & 0xFF));
            dst.WriteByte((byte)((len >> 8) & 0xFF));
            dst.WriteByte((byte)(len & 0xFF));
        }
    }
}
