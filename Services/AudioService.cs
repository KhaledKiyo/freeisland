using System.Runtime.InteropServices;

namespace FreeIsland.Services;

public sealed class AudioService : IDisposable
{
    private IAudioEndpointVolume? _endpointVolume;
    private IAudioMeterInformation? _meterInfo;
    private VolumeCallback? _callback;

    public event Action<int, bool>? VolumeChanged;

    public void Initialize()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device);

            var iid = typeof(IAudioEndpointVolume).GUID;
            device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var volumeObj);
            _endpointVolume = (IAudioEndpointVolume)volumeObj;

            try
            {
                var meterIid = typeof(IAudioMeterInformation).GUID;
                device.Activate(ref meterIid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var meterObj);
                _meterInfo = (IAudioMeterInformation)meterObj;
            }
            catch
            {
                _meterInfo = null;
            }

            _callback = new VolumeCallback((vol, muted) => VolumeChanged?.Invoke(vol, muted));
            _endpointVolume.RegisterControlChangeNotify(_callback);

            var (currentVol, isMuted) = GetVolumeState();
            VolumeChanged?.Invoke(currentVol, isMuted);
        }
        catch
        {
            // Audio endpoint unavailable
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

        _endpointVolume.GetMasterVolumeLevelScalar(out float scalar);
        _endpointVolume.GetMute(out bool muted);
        return ((int)Math.Round(scalar * 100f), muted);
    }

    public void SetVolume(int percent)
    {
        if (_endpointVolume is null) return;

        float scalar = Math.Clamp(percent / 100f, 0f, 1f);
        var ctx = Guid.Empty;
        _endpointVolume.SetMasterVolumeLevelScalar(scalar, ref ctx);
    }

    public void ToggleMute()
    {
        if (_endpointVolume is null) return;

        _endpointVolume.GetMute(out bool muted);
        var ctx = Guid.Empty;
        _endpointVolume.SetMute(!muted, ref ctx);
    }

    public void Dispose()
    {
        if (_endpointVolume is not null && _callback is not null)
        {
            try
            {
                _endpointVolume.UnregisterControlChangeNotify(_callback);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
        _callback = null;
        _endpointVolume = null;
        _meterInfo = null;
    }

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
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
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
