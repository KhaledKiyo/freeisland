using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace FreeIsland.Services;

public sealed class BrightnessService : IBrightnessController
{
    private const uint MonitorDefaultToPrimary = 1;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PhysicalMonitor[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, [In] PhysicalMonitor[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    private object? _wmiService;
    private bool _useWmi;
    private PhysicalMonitor[]? _dxvaMonitors;
    private uint _dxvaMin;
    private uint _dxvaMax = 100;
    private DispatcherTimer? _pollTimer;
    private DispatcherTimer? _setTimer;
    private int _pendingBrightness;
    private int _lastBrightness = -1;
    private DateTime _suppressPollUntil = DateTime.MinValue;

    public bool IsSupported { get; private set; }
    public string UnsupportedReason { get; private set; } =
        "Brightness control is unavailable for the selected display.";
    public event Action<int>? BrightnessChanged;
    public event Action<string>? OperationFailed;

    public void Initialize(IntPtr hwnd)
    {
        if (TryInitWmi())
        {
            _useWmi = true;
            IsSupported = true;
            UnsupportedReason = string.Empty;
            if (TryGetBrightness(out int initialBrightness)) _lastBrightness = initialBrightness;
            _pollTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            _pollTimer.Tick += (_, _) => PollWmiBrightness();
            return;
        }

        if (TryInitDxva(hwnd))
        {
            _useWmi = false;
            IsSupported = true;
            UnsupportedReason = string.Empty;
            return;
        }

        IsSupported = false;
        UnsupportedReason = "This display does not expose brightness control through Windows or DDC/CI.";
    }

    public void Refresh(IntPtr hwnd)
    {
        Dispose();
        IsSupported = false;
        _lastBrightness = -1;
        Initialize(hwnd);
    }

    public void SetPollingEnabled(bool enabled)
    {
        if (_pollTimer is null) return;
        if (enabled) _pollTimer.Start();
        else _pollTimer.Stop();
    }

    private bool TryInitWmi()
    {
        try
        {
            var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (locatorType is null) return false;

            object? locator = Activator.CreateInstance(locatorType);
            if (locator is null) return false;

            _wmiService = locatorType.InvokeMember(
                "ConnectServer",
                BindingFlags.InvokeMethod,
                null,
                locator,
                [".", @"root\wmi"]);

            if (_wmiService is null) return false;

            object? items = _wmiService.GetType().InvokeMember(
                "ExecQuery",
                BindingFlags.InvokeMethod,
                null,
                _wmiService,
                ["SELECT CurrentBrightness FROM WmiMonitorBrightness"]);

            if (items is IEnumerable enumerable)
            {
                foreach (object _ in enumerable)
                {
                    return true;
                }
            }
        }
        catch
        {
            _wmiService = null;
        }
        return false;
    }

    private bool TryInitDxva(IntPtr hwnd)
    {
        try
        {
            IntPtr hMonitor = MonitorFromWindow(hwnd, MonitorDefaultToPrimary);
            if (hMonitor == IntPtr.Zero) return false;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0) return false;

            var monitors = new PhysicalMonitor[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors)) return false;

            if (GetMonitorBrightness(monitors[0].hPhysicalMonitor, out uint min, out _, out uint max) && max > min)
            {
                _dxvaMonitors = monitors;
                _dxvaMin = min;
                _dxvaMax = max;
                return true;
            }

            DestroyPhysicalMonitors(count, monitors);
        }
        catch
        {
            // DDC/CI not supported by monitor
        }
        return false;
    }

    public bool TryGetBrightness(out int brightness)
    {
        brightness = 0;
        if (!IsSupported) return false;

        try
        {
            if (_useWmi && _wmiService is not null)
            {
                object? items = _wmiService.GetType().InvokeMember(
                    "ExecQuery",
                    BindingFlags.InvokeMethod,
                    null,
                    _wmiService,
                    ["SELECT CurrentBrightness FROM WmiMonitorBrightness"]);

                if (items is IEnumerable enumerable)
                {
                    foreach (object item in enumerable)
                    {
                        object? val = item.GetType().InvokeMember(
                            "CurrentBrightness",
                            BindingFlags.GetProperty,
                            null,
                            item,
                            null);
                        brightness = Math.Clamp(Convert.ToInt32(val), 0, 100);
                        return true;
                    }
                }
            }
            else if (_dxvaMonitors is { Length: > 0 })
            {
                if (GetMonitorBrightness(_dxvaMonitors[0].hPhysicalMonitor, out uint min, out uint cur, out uint max) && max > min)
                {
                    brightness = (int)Math.Round((cur - min) * 100.0 / (max - min));
                    return true;
                }
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    public void SetBrightness(int percent)
    {
        if (!IsSupported) return;
        _pendingBrightness = Math.Clamp(percent, 0, 100);
        if (_setTimer is null)
        {
            _setTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(180)
            };
            _setTimer.Tick += (_, _) =>
            {
                _setTimer.Stop();
                ApplyBrightness(_pendingBrightness);
            };
        }
        _setTimer.Stop();
        _setTimer.Start();
    }

    private void ApplyBrightness(int clamped)
    {
        try
        {
            bool applied = false;
            if (_useWmi && _wmiService is not null)
            {
                object? methods = _wmiService.GetType().InvokeMember(
                    "ExecQuery",
                    BindingFlags.InvokeMethod,
                    null,
                    _wmiService,
                    ["SELECT * FROM WmiMonitorBrightnessMethods"]);

                if (methods is IEnumerable enumerable)
                {
                    foreach (object m in enumerable)
                    {
                        m.GetType().InvokeMember(
                            "WmiSetBrightness",
                            BindingFlags.InvokeMethod,
                            null,
                            m,
                            [0, (byte)clamped]);
                        applied = true;
                    }
                }
            }
            else if (_dxvaMonitors is { Length: > 0 })
            {
                uint target = (uint)Math.Round(_dxvaMin + (_dxvaMax - _dxvaMin) * (clamped / 100.0));
                applied = SetMonitorBrightness(_dxvaMonitors[0].hPhysicalMonitor, target);
            }

            if (!applied)
            {
                OperationFailed?.Invoke("Brightness could not be changed. Check whether this display supports brightness control.");
                return;
            }

            _lastBrightness = clamped;
            _suppressPollUntil = DateTime.UtcNow.AddMilliseconds(700);
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not set display brightness", ex);
            OperationFailed?.Invoke("Brightness could not be changed. Try again or use the display controls.");
        }
    }

    private void PollWmiBrightness()
    {
        if (!_useWmi || _wmiService is null) return;
        if (DateTime.UtcNow < _suppressPollUntil) return;
        if (!TryGetBrightness(out int current)) return;
        if (current == _lastBrightness) return;

        _lastBrightness = current;
        BrightnessChanged?.Invoke(current);
    }

    public void Dispose()
    {
        _pollTimer?.Stop();
        _pollTimer = null;
        _setTimer?.Stop();
        _setTimer = null;
        if (_dxvaMonitors is not null)
        {
            try
            {
                DestroyPhysicalMonitors((uint)_dxvaMonitors.Length, _dxvaMonitors);
            }
            catch
            {
                // Ignore cleanup errors
            }
            _dxvaMonitors = null;
        }
        _wmiService = null;
    }
}
