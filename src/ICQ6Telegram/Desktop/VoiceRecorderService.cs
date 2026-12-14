using System.Runtime.InteropServices;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Pure native C# Windows microphone recorder (WinMM waveIn -> 16-bit PCM WAV)
/// + Windows Media Foundation audio decoder & waveOut playback targeting chosen audio devices.
/// </summary>
public sealed class VoiceRecorderService : IDisposable
{
    private const int SampleRate = 44100;
    private const int Channels = 1;
    private const int BitsPerSample = 16;
    private const int BufferBytes = 8820; // 100ms chunks
    private const int BufferCount = 4;
    private const uint CALLBACK_FUNCTION = 0x00030000;
    private const uint WIM_DATA = 0x3C0;

    private readonly object _gate = new();
    private IntPtr _hWaveIn;
    private bool _recording;
    private bool _monitorOnly;
    private WaveInProc? _callbackDelegate;
    private readonly List<(IntPtr HeaderPtr, IntPtr DataPtr)> _buffers = [];
    private MemoryStream? _pcmStream;
    private DateTime _startedUtc;

    public bool IsRecording => _recording;
    public event Action<double>? LevelChanged;
    public event Action<TimeSpan>? DurationChanged;

    public void StartRecording(string? deviceIdOrName) => StartInternal(deviceIdOrName, monitorOnly: false);

    public void StartMonitor(string? deviceIdOrName) => StartInternal(deviceIdOrName, monitorOnly: true);

    private void StartInternal(string? deviceIdOrName, bool monitorOnly)
    {
        StopAndDiscard();
        int devIdx = MediaDevicesHelper.ResolveWaveInDeviceId(deviceIdOrName);
        if (waveInGetNumDevs() == 0)
            throw new InvalidOperationException("В системе не найден микрофон (устройство записи).");

        var fmt = new WAVEFORMATEX
        {
            wFormatTag = 1, // WAVE_FORMAT_PCM
            nChannels = Channels,
            nSamplesPerSec = SampleRate,
            wBitsPerSample = BitsPerSample,
            nBlockAlign = (ushort)(Channels * BitsPerSample / 8),
            nAvgBytesPerSec = SampleRate * Channels * BitsPerSample / 8,
            cbSize = 0
        };

        _callbackDelegate = OnWaveInCallback;
        int rc = waveInOpen(out var hwi, (uint)(devIdx < 0 ? -1 : devIdx), ref fmt, _callbackDelegate, IntPtr.Zero, CALLBACK_FUNCTION);
        if (rc != 0 || hwi == IntPtr.Zero)
            throw new InvalidOperationException($"Не удалось открыть микрофон (код WinMM {rc}).");

        lock (_gate)
        {
            _hWaveIn = hwi;
            _monitorOnly = monitorOnly;
            _recording = true;
            _startedUtc = DateTime.UtcNow;
            _pcmStream = monitorOnly ? null : new MemoryStream();
        }

        int hdrSize = Marshal.SizeOf<WAVEHDR>();
        for (int i = 0; i < BufferCount; i++)
        {
            IntPtr dataPtr = Marshal.AllocHGlobal(BufferBytes);
            IntPtr hdrPtr = Marshal.AllocHGlobal(hdrSize);
            var hdr = new WAVEHDR
            {
                lpData = dataPtr,
                dwBufferLength = (uint)BufferBytes
            };
            Marshal.StructureToPtr(hdr, hdrPtr, false);
            waveInPrepareHeader(hwi, hdrPtr, (uint)hdrSize);
            waveInAddBuffer(hwi, hdrPtr, (uint)hdrSize);
            _buffers.Add((hdrPtr, dataPtr));
        }

        waveInStart(hwi);
    }

    public string? StopRecordingToWav(string targetDir)
    {
        byte[]? pcmBytes = null;
        lock (_gate)
        {
            if (!_recording) return null;
            _recording = false;
            pcmBytes = _pcmStream?.ToArray();
            _pcmStream?.Dispose();
            _pcmStream = null;
        }
        CleanupWaveIn();

        if (pcmBytes is null || pcmBytes.Length < SampleRate / 5) // < 0.1s ignored
            return null;

        Directory.CreateDirectory(targetDir);
        var wavPath = Path.Combine(targetDir, $"voice_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.wav");
        WriteWavFile(wavPath, pcmBytes, SampleRate, Channels, BitsPerSample);
        return wavPath;
    }

    public void StopAndDiscard()
    {
        lock (_gate)
        {
            _recording = false;
            _pcmStream?.Dispose();
            _pcmStream = null;
        }
        CleanupWaveIn();
    }

    private void CleanupWaveIn()
    {
        var hwi = _hWaveIn;
        _hWaveIn = IntPtr.Zero;
        if (hwi != IntPtr.Zero)
        {
            try { waveInStop(hwi); } catch { }
            try { waveInReset(hwi); } catch { }
            int hdrSize = Marshal.SizeOf<WAVEHDR>();
            foreach (var (hdrPtr, dataPtr) in _buffers)
            {
                try { waveInUnprepareHeader(hwi, hdrPtr, (uint)hdrSize); } catch { }
                try { Marshal.FreeHGlobal(hdrPtr); } catch { }
                try { Marshal.FreeHGlobal(dataPtr); } catch { }
            }
            _buffers.Clear();
            try { waveInClose(hwi); } catch { }
        }
        _callbackDelegate = null;
    }

    private void OnWaveInCallback(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
    {
        if (uMsg != WIM_DATA || dwParam1 == IntPtr.Zero)
            return;

        bool active;
        bool monitorOnly;
        lock (_gate)
        {
            active = _recording && hwi == _hWaveIn;
            monitorOnly = _monitorOnly;
        }
        if (!active) return;

        var hdr = Marshal.PtrToStructure<WAVEHDR>(dwParam1);
        int recorded = (int)hdr.dwBytesRecorded;
        if (recorded > 0 && hdr.lpData != IntPtr.Zero)
        {
            var chunk = new byte[recorded];
            Marshal.Copy(hdr.lpData, chunk, 0, recorded);

            double sumSq = 0;
            int samples = recorded / 2;
            for (int i = 0; i < samples; i++)
            {
                short s = BitConverter.ToInt16(chunk, i * 2);
                double n = s / 32768.0;
                sumSq += n * n;
            }
            double rms = samples > 0 ? Math.Sqrt(sumSq / samples) : 0;
            LevelChanged?.Invoke(Math.Clamp(rms * 3.5, 0, 1.0));

            if (!monitorOnly)
            {
                lock (_gate)
                {
                    _pcmStream?.Write(chunk, 0, recorded);
                }
                DurationChanged?.Invoke(DateTime.UtcNow - _startedUtc);
            }
        }

        lock (_gate)
        {
            if (_recording && hwi == _hWaveIn)
                waveInAddBuffer(hwi, dwParam1, (uint)Marshal.SizeOf<WAVEHDR>());
        }
    }

    public static void WriteWavFile(string outPath, byte[] pcm, int sampleRate, int channels, int bitsPerSample)
    {
        using var fs = File.Create(outPath);
        using var bw = new BinaryWriter(fs);
        short blockAlign = (short)(channels * bitsPerSample / 8);
        int byteRate = sampleRate * blockAlign;
        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + pcm.Length);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)channels);
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write(blockAlign);
        bw.Write((short)bitsPerSample);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        bw.Write(pcm.Length);
        bw.Write(pcm);
    }

    public void Dispose() => StopAndDiscard();

    private delegate void WaveInProc(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

    [DllImport("winmm.dll")] private static extern int waveInGetNumDevs();
    [DllImport("winmm.dll")] private static extern int waveInOpen(out IntPtr phwi, uint uDeviceID, ref WAVEFORMATEX pwfx, WaveInProc? dwCallback, IntPtr dwInstance, uint fdwOpen);
    [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveInStart(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveInStop(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveInReset(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveInClose(IntPtr hwi);

    [StructLayout(LayoutKind.Sequential)]
    public struct WAVEFORMATEX
    {
        public ushort wFormatTag, nChannels;
        public uint nSamplesPerSec, nAvgBytesPerSec;
        public ushort nBlockAlign, wBitsPerSample, cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength, dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags, dwLoops;
        public IntPtr lpNext, reserved;
    }
}

/// <summary>
/// Decodes .ogg (Opus/Vorbis), .mp3, .m4a, .wav via Windows Media Foundation and plays PCM
/// cleanly to the chosen WinMM Audio Output Device.
/// </summary>
public sealed class AudioPlaybackEngine : IDisposable
{
    private CancellationTokenSource? _cts;
    private string _currentPath = "";

    public bool IsPlaying(string path) => _cts is { IsCancellationRequested: false } && string.Equals(_currentPath, path, StringComparison.OrdinalIgnoreCase);

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        _cts = null;
        _currentPath = "";
    }

    public bool TryPlayFile(string path, string? outputDeviceIdOrName, double volume = 0.85, Action? onFinished = null)
    {
        Stop();
        if (!File.Exists(path) || !MediaFoundationInterop.EnsureInitialized())
            return false;

        if (!DecodeAudioToPcm(path, out var pcm, out int sampleRate, out int channels, out int bitsPerSample))
            return false;

        var cts = new CancellationTokenSource();
        _cts = cts;
        _currentPath = path;
        int devId = MediaDevicesHelper.ResolveWaveOutDeviceId(outputDeviceIdOrName);

        _ = Task.Run(() =>
        {
            IntPtr hwo = IntPtr.Zero;
            IntPtr dataPtr = IntPtr.Zero;
            IntPtr hdrPtr = IntPtr.Zero;
            try
            {
                var fmt = new VoiceRecorderService.WAVEFORMATEX
                {
                    wFormatTag = 1,
                    nChannels = (ushort)channels,
                    nSamplesPerSec = (uint)sampleRate,
                    wBitsPerSample = (ushort)bitsPerSample,
                    nBlockAlign = (ushort)(channels * bitsPerSample / 8),
                    nAvgBytesPerSec = (uint)(sampleRate * channels * bitsPerSample / 8),
                    cbSize = 0
                };
                if (waveOutOpen(out hwo, (uint)(devId < 0 ? -1 : devId), ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0 || hwo == IntPtr.Zero)
                    return;

                ushort vol16 = (ushort)Math.Clamp(volume * 0xFFFF, 0, 0xFFFF);
                uint stereoVol = ((uint)vol16 << 16) | vol16;
                waveOutSetVolume(hwo, stereoVol);

                dataPtr = Marshal.AllocHGlobal(pcm.Length);
                Marshal.Copy(pcm, 0, dataPtr, pcm.Length);
                int hdrSize = Marshal.SizeOf<VoiceRecorderService.WAVEHDR>();
                hdrPtr = Marshal.AllocHGlobal(hdrSize);
                var hdr = new VoiceRecorderService.WAVEHDR { lpData = dataPtr, dwBufferLength = (uint)pcm.Length };
                Marshal.StructureToPtr(hdr, hdrPtr, false);

                waveOutPrepareHeader(hwo, hdrPtr, (uint)hdrSize);
                waveOutWrite(hwo, hdrPtr, (uint)hdrSize);

                while (!cts.IsCancellationRequested)
                {
                    var cur = Marshal.PtrToStructure<VoiceRecorderService.WAVEHDR>(hdrPtr);
                    if ((cur.dwFlags & 0x00000001 /* WHDR_DONE */) != 0)
                        break;
                    Thread.Sleep(40);
                }
                waveOutReset(hwo);
                waveOutUnprepareHeader(hwo, hdrPtr, (uint)hdrSize);
            }
            catch { }
            finally
            {
                if (hwo != IntPtr.Zero) try { waveOutClose(hwo); } catch { }
                if (hdrPtr != IntPtr.Zero) try { Marshal.FreeHGlobal(hdrPtr); } catch { }
                if (dataPtr != IntPtr.Zero) try { Marshal.FreeHGlobal(dataPtr); } catch { }
                if (ReferenceEquals(_cts, cts))
                    _currentPath = "";
                onFinished?.Invoke();
            }
        });
        return true;
    }

    public static bool DecodeAudioToPcm(string path, out byte[] pcm, out int sampleRate, out int channels, out int bitsPerSample)
    {
        pcm = [];
        sampleRate = 44100;
        channels = 1;
        bitsPerSample = 16;
        if (!MediaFoundationInterop.EnsureInitialized())
            return false;

        MediaFoundationInterop.IMFSourceReader? reader = null;
        string? tempMfFile = null;
        try
        {
            if (!OggOpusToWebmRemuxer.TryPrepareMediaFoundationAudioFile(path, out var mfPath, out tempMfFile))
                return false;

            if (MediaFoundationInterop.MFCreateSourceReaderFromURL(mfPath, null, out reader) < 0 || reader is null)
                return false;

            if (MediaFoundationInterop.MFCreateMediaType(out var outType) < 0)
                return false;
            try
            {
                var kMajor = MediaFoundationInterop.MF_MT_MAJOR_TYPE;
                var vAudio = MediaFoundationInterop.MFMediaType_Audio;
                var kSub = MediaFoundationInterop.MF_MT_SUBTYPE;
                var vPcm = MediaFoundationInterop.MFAudioFormat_PCM;
                var kBits = MediaFoundationInterop.MF_MT_AUDIO_BITS_PER_SAMPLE;
                outType.SetGUID(ref kMajor, ref vAudio);
                outType.SetGUID(ref kSub, ref vPcm);
                outType.SetUINT32(ref kBits, 16);

                if (reader.SetCurrentMediaType(MediaFoundationInterop.MF_SOURCE_READER_FIRST_AUDIO_STREAM, IntPtr.Zero, outType) < 0)
                    return false;
            }
            finally { Marshal.ReleaseComObject(outType); }

            if (reader.GetCurrentMediaType(MediaFoundationInterop.MF_SOURCE_READER_FIRST_AUDIO_STREAM, out var actual) >= 0)
            {
                try
                {
                    var kCh = MediaFoundationInterop.MF_MT_AUDIO_NUM_CHANNELS;
                    var kSr = MediaFoundationInterop.MF_MT_AUDIO_SAMPLES_PER_SECOND;
                    var kB = MediaFoundationInterop.MF_MT_AUDIO_BITS_PER_SAMPLE;
                    if (actual.GetUINT32(ref kCh, out uint ch) >= 0) channels = (int)ch;
                    if (actual.GetUINT32(ref kSr, out uint sr) >= 0) sampleRate = (int)sr;
                    if (actual.GetUINT32(ref kB, out uint b) >= 0) bitsPerSample = (int)b;
                }
                finally { Marshal.ReleaseComObject(actual); }
            }

            using var ms = new MemoryStream();
            while (ms.Length < 40 * 1024 * 1024)
            {
                if (reader.ReadSample(MediaFoundationInterop.MF_SOURCE_READER_FIRST_AUDIO_STREAM, 0, out _, out uint flags, out _, out var sample) < 0)
                    break;
                if (sample is not null)
                {
                    try
                    {
                        if (sample.ConvertToContiguousBuffer(out var buf) >= 0)
                        {
                            try
                            {
                                if (buf.Lock(out var ptr, out _, out uint len) >= 0)
                                {
                                    try
                                    {
                                        if (len > 0)
                                        {
                                            var chunk = new byte[len];
                                            Marshal.Copy(ptr, chunk, 0, (int)len);
                                            ms.Write(chunk, 0, (int)len);
                                        }
                                    }
                                    finally { buf.Unlock(); }
                                }
                            }
                            finally { Marshal.ReleaseComObject(buf); }
                        }
                    }
                    finally { Marshal.ReleaseComObject(sample); }
                }
                if ((flags & MediaFoundationInterop.MF_SOURCE_READERF_ENDOFSTREAM) != 0)
                    break;
            }

            pcm = ms.ToArray();
            return pcm.Length > 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (reader is not null) try { Marshal.ReleaseComObject(reader); } catch { }
            if (!string.IsNullOrEmpty(tempMfFile)) try { File.Delete(tempMfFile); } catch { }
        }
    }

    public void Dispose() => Stop();

    [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr phwo, uint uDeviceID, ref VoiceRecorderService.WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr hwo);
    [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr hwo);
    [DllImport("winmm.dll")] private static extern int waveOutSetVolume(IntPtr hwo, uint dwVolume);
}
