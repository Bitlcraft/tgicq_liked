using System.Runtime.InteropServices;

namespace ICQ6Telegram.Desktop;

public sealed record AudioDeviceInfo(int WaveIndex, string Id, string Name, bool IsDefault);
public sealed record CameraDeviceInfo(int Index, string Name, string MonikerName);

/// <summary>
/// Pure native C# Windows audio input/output (WASAPI + WinMM) and camera (DirectShow) enumeration.
/// Zero external NuGet packages required.
/// </summary>
public static class MediaDevicesHelper
{
    public static List<AudioDeviceInfo> GetAudioInputDevices()
    {
        var wasapi = EnumerateWasapiDevices(EDataFlow.eCapture);
        var waveCaps = EnumerateWaveInNames();
        return MatchWaveIndices(wasapi, waveCaps);
    }

    public static List<AudioDeviceInfo> GetAudioOutputDevices()
    {
        var wasapi = EnumerateWasapiDevices(EDataFlow.eRender);
        var waveCaps = EnumerateWaveOutNames();
        return MatchWaveIndices(wasapi, waveCaps);
    }

    public static List<CameraDeviceInfo> GetCameraDevices()
    {
        var list = new List<CameraDeviceInfo>();
        object? devEnumObj = null;
        IEnumMoniker? enumMoniker = null;
        try
        {
            var clsidDevEnum = new Guid("62BE5D10-60EB-11d0-BD3B-00A0C911CE86");
            var iidCreateDevEnum = typeof(ICreateDevEnum).GUID;
            int hr = CoCreateInstance(ref clsidDevEnum, IntPtr.Zero, 1 /* CLSCTX_INPROC_SERVER */, ref iidCreateDevEnum, out devEnumObj);
            if (hr < 0 || devEnumObj is not ICreateDevEnum devEnum)
                return list;

            var camCat = new Guid("860BB310-5D01-11d0-BD3B-00A0C911CE86");
            hr = devEnum.CreateClassEnumerator(ref camCat, out enumMoniker, 0);
            if (hr != 0 || enumMoniker is null)
                return list;

            var arr = new IMoniker[1];
            int idx = 0;
            while (enumMoniker.Next(1, arr, IntPtr.Zero) == 0 && arr[0] is not null)
            {
                var moniker = arr[0];
                try
                {
                    var bagGuid = typeof(IPropertyBag).GUID;
                    moniker.BindToStorage(null, null, ref bagGuid, out var bagObj);
                    if (bagObj is IPropertyBag bag)
                    {
                        string name = $"Камера #{idx + 1}";
                        object? val = null;
                        if (bag.Read("FriendlyName", ref val, null) == 0 && val is string s && !string.IsNullOrWhiteSpace(s))
                            name = s.Trim();
                        string? devPath = null;
                        object? dpVal = null;
                        if (bag.Read("DevicePath", ref dpVal, null) == 0 && dpVal is string dp)
                            devPath = dp;
                        list.Add(new CameraDeviceInfo(idx++, name, devPath ?? name));
                        Marshal.ReleaseComObject(bag);
                    }
                }
                catch { }
                finally
                {
                    Marshal.ReleaseComObject(moniker);
                }
            }
        }
        catch { }
        finally
        {
            if (enumMoniker is not null) try { Marshal.ReleaseComObject(enumMoniker); } catch { }
            if (devEnumObj is not null) try { Marshal.ReleaseComObject(devEnumObj); } catch { }
        }
        return list;
    }

    public static int ResolveWaveInDeviceId(string? selectedIdOrName)
    {
        if (string.IsNullOrWhiteSpace(selectedIdOrName))
            return -1; // WAVE_MAPPER
        var devices = GetAudioInputDevices();
        var match = devices.FirstOrDefault(d =>
            string.Equals(d.Id, selectedIdOrName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(d.Name, selectedIdOrName, StringComparison.OrdinalIgnoreCase));
        return match?.WaveIndex ?? -1;
    }

    public static int ResolveWaveOutDeviceId(string? selectedIdOrName)
    {
        if (string.IsNullOrWhiteSpace(selectedIdOrName))
            return -1; // WAVE_MAPPER
        var devices = GetAudioOutputDevices();
        var match = devices.FirstOrDefault(d =>
            string.Equals(d.Id, selectedIdOrName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(d.Name, selectedIdOrName, StringComparison.OrdinalIgnoreCase));
        return match?.WaveIndex ?? -1;
    }

    private static List<AudioDeviceInfo> MatchWaveIndices(List<(string Id, string Name, bool IsDefault)> wasapi, List<string> waveCaps)
    {
        var result = new List<AudioDeviceInfo>();
        if (wasapi.Count > 0)
        {
            foreach (var (id, name, def) in wasapi)
            {
                int waveIdx = -1;
                for (int i = 0; i < waveCaps.Count; i++)
                {
                    if (!string.IsNullOrEmpty(waveCaps[i]) && name.StartsWith(waveCaps[i], StringComparison.OrdinalIgnoreCase))
                    {
                        waveIdx = i;
                        break;
                    }
                }
                result.Add(new AudioDeviceInfo(waveIdx, id, name, def));
            }
            return result;
        }

        for (int i = 0; i < waveCaps.Count; i++)
            result.Add(new AudioDeviceInfo(i, i.ToString(), waveCaps[i], i == 0));
        return result;
    }

    private static List<string> EnumerateWaveInNames()
    {
        var res = new List<string>();
        try
        {
            int count = waveInGetNumDevs();
            for (int i = 0; i < count; i++)
            {
                if (waveInGetDevCapsW((IntPtr)i, out var caps, (uint)Marshal.SizeOf<WAVEINCAPSW>()) == 0)
                    res.Add((caps.szPname ?? "").TrimEnd('\0'));
                else
                    res.Add($"Микрофон #{i + 1}");
            }
        }
        catch { }
        return res;
    }

    private static List<string> EnumerateWaveOutNames()
    {
        var res = new List<string>();
        try
        {
            int count = waveOutGetNumDevs();
            for (int i = 0; i < count; i++)
            {
                if (waveOutGetDevCapsW((IntPtr)i, out var caps, (uint)Marshal.SizeOf<WAVEOUTCAPSW>()) == 0)
                    res.Add((caps.szPname ?? "").TrimEnd('\0'));
                else
                    res.Add($"Вывод #{i + 1}");
            }
        }
        catch { }
        return res;
    }

    private static List<(string Id, string Name, bool IsDefault)> EnumerateWasapiDevices(EDataFlow flow)
    {
        var list = new List<(string Id, string Name, bool IsDefault)>();
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        try
        {
            var clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
            var iid = typeof(IMMDeviceEnumerator).GUID;
            if (CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out var obj) < 0 || obj is not IMMDeviceEnumerator en)
                return list;
            enumerator = en;

            string? defId = null;
            if (enumerator.GetDefaultAudioEndpoint(flow, ERole.eMultimedia, out var defDev) == 0 && defDev is not null)
            {
                try
                {
                    if (defDev.GetId(out var s) == 0) defId = s;
                }
                finally { Marshal.ReleaseComObject(defDev); }
            }

            if (enumerator.EnumAudioEndpoints(flow, 1 /* DEVICE_STATE_ACTIVE */, out collection) != 0 || collection is null)
                return list;
            if (collection.GetCount(out uint count) != 0)
                return list;

            var pkeyFriendlyName = new PROPERTYKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var dev) != 0 || dev is null) continue;
                try
                {
                    dev.GetId(out var devId);
                    string name = devId ?? $"Audio #{i + 1}";
                    if (dev.OpenPropertyStore(0 /* STGM_READ */, out var store) == 0 && store is not null)
                    {
                        try
                        {
                            var keyCopy = pkeyFriendlyName;
                            if (store.GetValue(ref keyCopy, out var pv) == 0)
                            {
                                try
                                {
                                    if (pv.vt == 31 /* VT_LPWSTR */ && pv.pwszVal != IntPtr.Zero)
                                        name = Marshal.PtrToStringUni(pv.pwszVal) ?? name;
                                }
                                finally { PropVariantClear(ref pv); }
                            }
                        }
                        finally { Marshal.ReleaseComObject(store); }
                    }
                    if (!string.IsNullOrEmpty(devId))
                        list.Add((devId, name, string.Equals(devId, defId, StringComparison.OrdinalIgnoreCase)));
                }
                finally { Marshal.ReleaseComObject(dev); }
            }
        }
        catch { }
        finally
        {
            if (collection is not null) try { Marshal.ReleaseComObject(collection); } catch { }
            if (enumerator is not null) try { Marshal.ReleaseComObject(enumerator); } catch { }
        }
        return list;
    }

    // ---- WinMM ----
    [DllImport("winmm.dll")] private static extern int waveInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern int waveInGetDevCapsW(IntPtr uDeviceID, out WAVEINCAPSW pwic, uint cbwic);
    [DllImport("winmm.dll")] private static extern int waveOutGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern int waveOutGetDevCapsW(IntPtr uDeviceID, out WAVEOUTCAPSW pwoc, uint cbwoc);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WAVEINCAPSW
    {
        public ushort wMid, wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public uint dwFormats;
        public ushort wChannels, wReserved1;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WAVEOUTCAPSW
    {
        public ushort wMid, wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public uint dwFormats;
        public ushort wChannels, wReserved1;
        public uint dwSupport;
    }

    // ---- COM Interop for WASAPI & DirectShow ----
    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT pvar);

    private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPERTYKEY { public Guid fmtid; public uint pid; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPVARIANT
    {
        public ushort vt;
        public ushort wReserved1, wReserved2, wReserved3;
        public IntPtr pwszVal;
        public IntPtr extra;
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IPropertyStore ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
    }

    [ComImport, Guid("29840822-5B84-11D0-BD3B-00A0C911CE86"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICreateDevEnum
    {
        [PreserveSig] int CreateClassEnumerator(ref Guid pType, out IEnumMoniker? ppEnumMoniker, uint dwFlags);
    }

    [ComImport, Guid("00000102-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumMoniker
    {
        [PreserveSig] int Next(int celt, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IMoniker[] rgelt, IntPtr pceltFetched);
        [PreserveSig] int Skip(int celt);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone(out IEnumMoniker ppenum);
    }

    [ComImport, Guid("0000000F-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMoniker
    {
        [PreserveSig] int GetClassID(out Guid pClassID);
        [PreserveSig] int IsDirty();
        [PreserveSig] int Load(IntPtr pStm);
        [PreserveSig] int Save(IntPtr pStm, bool fClearDirty);
        [PreserveSig] int GetSizeMax(out long pcbSize);
        [PreserveSig] int BindToObject(IntPtr pbc, IntPtr pmkToLeft, ref Guid riidResult, [MarshalAs(UnmanagedType.IUnknown)] out object ppvResult);
        [PreserveSig] int BindToStorage(object? pbc, object? pmkToLeft, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObj);
    }

    [ComImport, Guid("55272A00-42CB-11CE-8135-00AA004BB851"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyBag
    {
        [PreserveSig] int Read([MarshalAs(UnmanagedType.LPWStr)] string pszPropName, [MarshalAs(UnmanagedType.Struct)] ref object? pVar, object? pErrorLog);
        [PreserveSig] int Write([MarshalAs(UnmanagedType.LPWStr)] string pszPropName, [MarshalAs(UnmanagedType.Struct)] ref object pVar);
    }
}
