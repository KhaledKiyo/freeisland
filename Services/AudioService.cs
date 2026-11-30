using System.Runtime.InteropServices;

namespace FreeIsland.Services;

public sealed record AudioOutputDevice(string Id, string Name);

public sealed class AudioService : IAudioController
{
    private const int RenderDataFlow = 0;
    private const int MultimediaRole = 1;
    private const int ActiveDeviceState = 1;
    private IAudioEndpointVolume? _endpointVolume;
    private IAudioMeterInformation? _meterInfo;
    private VolumeCallback? _callback;

    public event Action<int, bool>? VolumeChanged;
    public bool IsInitialized => _endpointVolume is not null;
    public string? InitializationError { get; private set; }

    public void Initialize()
    {
        ReleaseEndpoint();
        InitializationError = null;
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(RenderDataFlow, MultimediaRole, out device));

            var iid = typeof(IAudioEndpointVolume).GUID;
            Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var volumeObj));
            _endpointVolume = (IAudioEndpointVolume)volumeObj;

            try
            {
                var meterIid = typeof(IAudioMeterInformation).GUID;
                Marshal.ThrowExceptionForHR(device.Activate(ref meterIid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var meterObj));
                _meterInfo = (IAudioMeterInformation)meterObj;
            }
            catch (COMException)
            {
                _meterInfo = null;
            }

            _callback = new VolumeCallback((vol, muted) => VolumeChanged?.Invoke(vol, muted));
            Marshal.ThrowExceptionForHR(_endpointVolume.RegisterControlChangeNotify(_callback));

            var (currentVol, isMuted) = GetVolumeState();
            VolumeChanged?.Invoke(currentVol, isMuted);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            InitializationError = ex.Message;
            ReleaseEndpoint();
        }
        finally
        {
            ReleaseComObject(device);
            ReleaseComObject(enumerator);
        }
    }

    public IReadOnlyList<AudioOutputDevice> GetOutputDevices()
    {
        var devices = new List<AudioOutputDevice>();
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(RenderDataFlow, ActiveDeviceState, out collection));
            Marshal.ThrowExceptionForHR(collection.GetCount(out uint count));

            for (uint index = 0; index < count; index++)
            {
                IMMDevice? device = null;
                try
                {
                    Marshal.ThrowExceptionForHR(collection.Item(index, out device));
                    string id = GetDeviceId(device);
                    string name = GetFriendlyName(device) ?? id;
                    devices.Add(new AudioOutputDevice(id, name));
                }
                finally
                {
                    ReleaseComObject(device);
                }
            }
        }
        finally
        {
            ReleaseComObject(collection);
            ReleaseComObject(enumerator);
        }

        return devices;
    }

    public string? GetDefaultOutputDeviceId()
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(RenderDataFlow, MultimediaRole, out device));
            return GetDeviceId(device);
        }
        finally
        {
            ReleaseComObject(device);
            ReleaseComObject(enumerator);
        }
    }

    public void SetDefaultOutputDevice(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            throw new ArgumentException("An output device must be selected.", nameof(deviceId));
        if (!GetOutputDevices().Any(device => string.Equals(device.Id, deviceId, StringComparison.Ordinal)))
            throw new ArgumentException("The selected output device is no longer available.", nameof(deviceId));

        IPolicyConfigWin7? policy = null;
        try
        {
            policy = (IPolicyConfigWin7)new PolicyConfigClient();
            policy.SetDefaultEndpoint(deviceId, MultimediaRole);
        }
        finally
        {
            ReleaseComObject(policy);
        }
    }

    public float GetAudioPeak()
    {
        if (_meterInfo is null) return 0f;
        try
        {
            _meterInfo.GetPeakValue(out float peak);
            return Math.Clamp(peak, 0f, 1f);
        }
        catch
        {
            return 0f;
        }
    }

    public (int VolumePercent, bool IsMuted) GetVolumeState()
    {
        if (_endpointVolume is null) return (0, false);
        try
        {
            _endpointVolume.GetMasterVolumeLevelScalar(out float scalar);
            _endpointVolume.GetMute(out bool muted);
            return ((int)Math.Round(scalar * 100f), muted);
        }
        catch (COMException ex)
        {
            AppLog.Write("Could not read the current audio endpoint state", ex);
            return (0, false);
        }
    }

    public void SetVolume(int percent)
    {
        if (_endpointVolume is null) return;

        try
        {
            float scalar = Math.Clamp(percent / 100f, 0f, 1f);
            var ctx = Guid.Empty;
            _endpointVolume.SetMasterVolumeLevelScalar(scalar, ref ctx);
        }
        catch (COMException ex) { AppLog.Write("Could not set audio volume", ex); }
    }

    public void ToggleMute()
    {
        if (_endpointVolume is null) return;

        try
        {
            _endpointVolume.GetMute(out bool muted);
            var ctx = Guid.Empty;
            _endpointVolume.SetMute(!muted, ref ctx);
        }
        catch (COMException ex) { AppLog.Write("Could not toggle audio mute", ex); }
    }

    public void Dispose()
    {
        ReleaseEndpoint();
    }

    private void ReleaseEndpoint()
    {
        if (_endpointVolume is not null && _callback is not null)
        {
            try
            {
                _endpointVolume.UnregisterControlChangeNotify(_callback);
            }
            catch (COMException)
            {
                // Ignore cleanup errors
            }
        }

        ReleaseComObject(_meterInfo);
        ReleaseComObject(_endpointVolume);
        _callback = null;
        _endpointVolume = null;
        _meterInfo = null;
    }

    private static string GetDeviceId(IMMDevice device)
    {
        Marshal.ThrowExceptionForHR(device.GetId(out IntPtr id));
        try
        {
            return Marshal.PtrToStringUni(id) ?? throw new InvalidOperationException("Windows returned an empty audio device ID.");
        }
        finally
        {
            Marshal.FreeCoTaskMem(id);
        }
    }

    private static string? GetFriendlyName(IMMDevice device)
    {
        Marshal.ThrowExceptionForHR(device.OpenPropertyStore(0, out var propertyStore));
        IntPtr variant = Marshal.AllocCoTaskMem(IntPtr.Size == 8 ? 24 : 16);
        try
        {
            Marshal.Copy(new byte[IntPtr.Size == 8 ? 24 : 16], 0, variant, IntPtr.Size == 8 ? 24 : 16);
            var key = new PropertyKey
            {
                FormatId = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
                PropertyId = 14
            };
            Marshal.ThrowExceptionForHR(propertyStore.GetValue(ref key, variant));
            if (Marshal.ReadInt16(variant) != 31)
                return null;

            int valueOffset = IntPtr.Size == 8 ? 8 : 4;
            return Marshal.PtrToStringUni(Marshal.ReadIntPtr(variant, valueOffset));
        }
        finally
        {
            PropVariantClear(variant);
            Marshal.FreeCoTaskMem(variant);
            ReleaseComObject(propertyStore);
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
            Marshal.ReleaseComObject(value);
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(IntPtr pvar);

    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        int GetPeakValue(out float pfPeak);
        int GetMeteringChannelCount(out uint pnChannelCount);
        int GetChannelsPeakValues(uint u32ChannelCount, IntPtr afPeakValues);
        int QueryHardwareSupport(out uint pdwHardwareSupportMask);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }

    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out uint count);
        [PreserveSig]
        int Item(uint index, out IMMDevice device);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig]
        int OpenPropertyStore(int stgmAccess, out IPropertyStore properties);
        [PreserveSig]
        int GetId(out IntPtr id);
        [PreserveSig]
        int GetState(out uint state);
    }

    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint count);
        [PreserveSig]
        int GetAt(uint index, out PropertyKey key);
        [PreserveSig]
        int GetValue(ref PropertyKey key, IntPtr value);
        [PreserveSig]
        int SetValue(ref PropertyKey key, IntPtr value);
        [PreserveSig]
        int Commit();
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient
    {
    }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfigWin7
    {
        // Keep the unused slots to preserve the undocumented PolicyConfig vtable order.
        void Unused1();
        void Unused2();
        void Unused3();
        void Unused4();
        void Unused5();
        void Unused6();
        void Unused7();
        void Unused8();
        void GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ref PropertyKey key, IntPtr value);
        void SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ref PropertyKey key, IntPtr value);
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
        void SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, short isVisible);
    }

    [Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolumeCallback
    {
        [PreserveSig]
        int OnNotify(IntPtr pNotifyData);
    }

    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
        int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
        int GetChannelCount(out uint pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    private sealed class VolumeCallback(Action<int, bool> onChanged) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(IntPtr pNotifyData)
        {
            if (pNotifyData == IntPtr.Zero) return 0;

            // AUDIO_VOLUME_NOTIFICATION_DATA: Guid (16 bytes) + BOOL bMuted (4 bytes) + float fMasterVolume (4 bytes)
            bool muted = Marshal.ReadInt32(pNotifyData, 16) != 0;
            int rawVol = Marshal.ReadInt32(pNotifyData, 20);
            float scalar = BitConverter.Int32BitsToSingle(rawVol);
            onChanged((int)Math.Round(scalar * 100f), muted);
            return 0;
        }
    }
}
