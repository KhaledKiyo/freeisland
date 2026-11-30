using System.IO;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FreeIsland.Services;

namespace FreeIsland;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Action _onSettingsChanged;
    private readonly Action _onMonitorChanged;
    private readonly DispatcherTimer _settingsSaveTimer;
    private bool _updatingUi;
    private bool _settingsSavePending;

    public SettingsWindow(AppSettings settings, Action onSettingsChanged, Action onMonitorChanged, string? hotkeyWarning = null)
    {
        InitializeComponent();
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        _onMonitorChanged = onMonitorChanged;
        _settingsSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _settingsSaveTimer.Tick += (_, _) => SaveSettings();
        Closing += SettingsWindow_Closing;
        RefreshUi();
        if (!string.IsNullOrWhiteSpace(hotkeyWarning))
        {
            SettingsStatusText.Text = $"Alt+I shortcut unavailable: {hotkeyWarning}";
            SettingsStatusText.ToolTip = hotkeyWarning;
        }
    }

    public async void BringToFrontTemporarily()
    {
        Topmost = true;
        Activate();
        Focus();
        await Task.Delay(250);
        if (IsLoaded)
        {
            Topmost = false;
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void RefreshUi()
    {
        _updatingUi = true;

        WidthSlider.Value = _settings.CompactWidth;
        WidthValueText.Text = $"{(int)_settings.CompactWidth}";

        OpacitySlider.Value = Math.Round((1.0 - Math.Clamp(_settings.Opacity, 0.8, 1.0)) * 100);
        OpacityValueText.Text = $"{(int)Math.Round((1.0 - _settings.Opacity) * 100)}%";

        ToggleFloatingBtn.Content = _settings.FloatingTop ? "Position: Floating" : "Position: Flush";
        ToggleDynamicColorBtn.Content = _settings.DynamicColor ? "Dynamic: On" : "Dynamic: Off";

        bool anyBadge = _settings.BadgeTime || _settings.BadgeVolume || _settings.BadgeBrightness || _settings.BadgeBattery;
        SetPillButtonActive(BadgeNoneBtn, !anyBadge);
        SetPillButtonActive(BadgeTimeBtn, _settings.BadgeTime);
        SetPillButtonActive(BadgeVolBtn, _settings.BadgeVolume);
        SetPillButtonActive(BadgeBrightBtn, _settings.BadgeBrightness);
        SetPillButtonActive(BadgeBatBtn, _settings.BadgeBattery);
        ToggleClockFormatBtn.Content = _settings.Use24HourClock ? "24h" : "12h";

        ToggleHoverBtn.Content = _settings.ExpandOnHover ? "Expand: Hover" : "Expand: Click";
        CycleHotkeyBtn.Content = $"Hotkey: Alt+{_settings.HotkeyKey}";
        ShortcutHintText.Text = $"Alt+{_settings.HotkeyKey} · Ctrl+Tab / Esc";
        CycleDelayBtn.Content = _settings.CollapseDelayMs switch
        {
            <= 180 => "Delay: Fast",
            >= 600 => "Delay: Slow",
            _ => "Delay: Normal"
        };
        ToggleScrollVolBtn.Content = _settings.ScrollVolume ? "Scroll Vol: On" : "Scroll Vol: Off";
        ToggleOsdBtn.Content = _settings.ShowOsdPopups ? "OSD Popups: On" : "OSD Popups: Off";
        ToggleAutoHideBtn.Content = _settings.AutoHideFullscreen ? "Fullscreen: Auto-Hide" : "Fullscreen: Stay";
        ToggleMaximizedAutoHideBtn.Content = _settings.AutoHideMaximized ? "Maximized: Auto-Hide" : "Maximized: Stay";
        ToggleReduceMotionBtn.Content = _settings.ReduceMotion ? "Motion: Reduced" : "Motion: Full";
        ToggleClipboardHistoryBtn.Content = _settings.CaptureClipboardHistory
            ? "Clipboard capture: On"
            : "Clipboard capture: Off";
        ClipboardCaptureStatusText.Text = _settings.CaptureClipboardHistory
            ? "New clipboard text is captured locally. Existing clips remain until cleared or expired."
            : "Clipboard text capture is off. Existing clips remain until cleared or expired.";
        ClipRetentionBtn.Content = $"Clip retention: {GetRetentionLabel(_settings.ClipboardHistoryRetentionDays)}";

        CycleMonitorBtn.Content = GetMonitorButtonLabel();
        if (StartupService.TryGetEnabled(out bool startupEnabled, out string? startupError))
        {
            ToggleStartupBtn.Content = startupEnabled ? "Startup: On" : "Startup: Off";
        }
        else
        {
            ToggleStartupBtn.Content = "Startup: Unavailable";
            SettingsStatusText.Text = $"Startup status unavailable: {startupError}";
            SettingsStatusText.ToolTip = startupError;
        }

        _updatingUi = false;
    }

    private static void SetPillButtonActive(System.Windows.Controls.Button btn, bool active)
    {
        btn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#3D3D3D" : "#262626"));
        btn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#F5F5F5" : "#8A8A8A"));
    }

    private void SaveAndNotify()
    {
        _onSettingsChanged();
        RefreshUi();
        _settingsSavePending = true;
        SaveSettings();
    }

    private bool SaveSettings()
    {
        _settingsSaveTimer.Stop();
        if (!_settingsSavePending) return true;

        try
        {
            SettingsService.Save(_settings);
            _settingsSavePending = false;
            SettingsStatusText.Text = "Settings saved";
            SettingsStatusText.ToolTip = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SettingsStatusText.Text = "Settings could not be saved";
            SettingsStatusText.ToolTip = ex.Message;
            return false;
        }
    }

    private void ScheduleSettingsSave()
    {
        _settingsSavePending = true;
        _settingsSaveTimer.Stop();
        _settingsSaveTimer.Start();
    }

    private void SettingsWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (SaveSettings()) return;
        var result = MessageBox.Show(
            this,
            "Settings could not be saved. Close this window anyway?",
            "FreeIsland settings",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        e.Cancel = result != MessageBoxResult.Yes;
    }

    private void WidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingUi || !IsLoaded) return;
        _settings.CompactWidth = Math.Round(e.NewValue);
        WidthValueText.Text = $"{(int)_settings.CompactWidth}";
        _onSettingsChanged();
        ScheduleSettingsSave();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingUi || !IsLoaded) return;
        _settings.Opacity = 1.0 - Math.Clamp(e.NewValue / 100.0, 0.0, 0.2);
        OpacityValueText.Text = $"{(int)Math.Round((1.0 - _settings.Opacity) * 100)}%";
        _onSettingsChanged();
        ScheduleSettingsSave();
    }

    private void ToggleFloatingBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.FloatingTop = !_settings.FloatingTop;
        SaveAndNotify();
    }

    private void ToggleDynamicColorBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.DynamicColor = !_settings.DynamicColor;
        SaveAndNotify();
    }

    private void AccentSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string hex })
        {
            _settings.AccentHex = hex;
            SaveAndNotify();
        }
    }

    private void BadgeNoneBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.BadgeTime = false;
        _settings.BadgeVolume = false;
        _settings.BadgeBrightness = false;
        _settings.BadgeBattery = false;
        SaveAndNotify();
    }

    private void BadgeTimeBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.BadgeTime = !_settings.BadgeTime;
        SaveAndNotify();
    }

    private void BadgeVolBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.BadgeVolume = !_settings.BadgeVolume;
        SaveAndNotify();
    }

    private void BadgeBrightBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.BadgeBrightness = !_settings.BadgeBrightness;
        SaveAndNotify();
    }

    private void BadgeBatBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.BadgeBattery = !_settings.BadgeBattery;
        SaveAndNotify();
    }

    private void ToggleClockFormatBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Use24HourClock = !_settings.Use24HourClock;
        SaveAndNotify();
    }

    private void ToggleHoverBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.ExpandOnHover = !_settings.ExpandOnHover;
        SaveAndNotify();
    }

    private void CycleDelayBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.CollapseDelayMs = _settings.CollapseDelayMs switch
        {
            <= 180 => 320,
            < 600 => 700,
            _ => 150
        };
        SaveAndNotify();
    }

    private void CycleHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.HotkeyKey = _settings.HotkeyKey switch
        {
            "I" => "J",
            "J" => "K",
            _ => "I"
        };
        SaveAndNotify();
    }

    public void SetHotkeyWarning(string? warning)
    {
        if (string.IsNullOrWhiteSpace(warning))
        {
            SettingsStatusText.Text = "Settings saved";
            SettingsStatusText.ToolTip = null;
            return;
        }

        SettingsStatusText.Text = $"Alt+{_settings.HotkeyKey} shortcut unavailable: {warning}";
        SettingsStatusText.ToolTip = warning;
    }

    private void ToggleScrollVolBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.ScrollVolume = !_settings.ScrollVolume;
        SaveAndNotify();
    }

    private void ToggleOsdBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.ShowOsdPopups = !_settings.ShowOsdPopups;
        SaveAndNotify();
    }

    private void ToggleAutoHideBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoHideFullscreen = !_settings.AutoHideFullscreen;
        SaveAndNotify();
    }

    private void ToggleMaximizedAutoHideBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoHideMaximized = !_settings.AutoHideMaximized;
        SaveAndNotify();
    }

    private void ToggleReduceMotionBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.ReduceMotion = !_settings.ReduceMotion;
        SaveAndNotify();
    }

    private void ToggleClipboardHistoryBtn_Click(object sender, RoutedEventArgs e)
    {
        bool enabling = !_settings.CaptureClipboardHistory;
        _settings.CaptureClipboardHistory = enabling;
        if (enabling && _settings.ClipboardHistoryRetentionDays == 0)
            _settings.ClipboardHistoryRetentionDays = 7;
        SaveAndNotify();
    }

    private static string GetRetentionLabel(int days) => days switch
    {
        1 => "1 day",
        7 => "7 days",
        30 => "30 days",
        _ => "Never"
    };

    private void ClipRetentionBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.ClipboardHistoryRetentionDays = _settings.ClipboardHistoryRetentionDays switch
        {
            0 => 1,
            1 => 7,
            7 => 30,
            _ => 0
        };
        SaveAndNotify();
    }

    private string GetMonitorButtonLabel()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length <= 1 || string.IsNullOrEmpty(_settings.MonitorDeviceName))
            return "Monitor: Primary";

        int idx = Array.FindIndex(screens, s =>
            string.Equals(s.DeviceName, _settings.MonitorDeviceName, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return "Monitor: Primary";
        return screens[idx].Primary ? "Monitor: Primary" : $"Monitor: {idx + 1}";
    }

    private void CycleMonitorBtn_Click(object sender, RoutedEventArgs e)
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length <= 1)
        {
            _settings.MonitorDeviceName = string.Empty;
        }
        else
        {
            int idx = Array.FindIndex(screens, s =>
                string.Equals(s.DeviceName, _settings.MonitorDeviceName, StringComparison.OrdinalIgnoreCase));
            int nextIdx = (idx + 1) % screens.Length;
            _settings.MonitorDeviceName = screens[nextIdx].DeviceName;
        }

        _onMonitorChanged();
        SaveAndNotify();
    }

    private void ToggleStartupBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!StartupService.TryGetEnabled(out bool startupEnabled, out string? readError))
        {
            SettingsStatusText.Text = $"Could not read startup setting: {readError}";
            SettingsStatusText.ToolTip = readError;
            return;
        }
        if (!StartupService.SetEnabled(!startupEnabled, out string? writeError))
        {
            SettingsStatusText.Text = $"Could not update startup setting: {writeError}";
            SettingsStatusText.ToolTip = writeError;
            return;
        }

        RefreshUi();
        SettingsStatusText.Text = "Startup setting updated";
        SettingsStatusText.ToolTip = null;
    }

    private void ResetSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        var defaults = new AppSettings();
        _settings.FloatingTop = defaults.FloatingTop;
        _settings.CompactWidth = defaults.CompactWidth;
        _settings.Opacity = defaults.Opacity;
        _settings.ExpandOnHover = defaults.ExpandOnHover;
        _settings.DynamicColor = defaults.DynamicColor;
        _settings.AutoHideFullscreen = defaults.AutoHideFullscreen;
        _settings.AutoHideMaximized = defaults.AutoHideMaximized;
        _settings.MonitorDeviceName = defaults.MonitorDeviceName;
        _settings.AccentHex = defaults.AccentHex;
        _settings.BadgeTime = defaults.BadgeTime;
        _settings.BadgeVolume = defaults.BadgeVolume;
        _settings.BadgeBrightness = defaults.BadgeBrightness;
        _settings.BadgeBattery = defaults.BadgeBattery;
        _settings.ScrollVolume = defaults.ScrollVolume;
        _settings.ShowOsdPopups = defaults.ShowOsdPopups;
        _settings.CollapseDelayMs = defaults.CollapseDelayMs;
        _settings.Use24HourClock = defaults.Use24HourClock;
        _settings.CaptureClipboardHistory = defaults.CaptureClipboardHistory;
        _settings.ClipboardHistoryRetentionDays = defaults.ClipboardHistoryRetentionDays;
        _settings.ReduceMotion = defaults.ReduceMotion;
        _settings.HotkeyKey = defaults.HotkeyKey;

        _onMonitorChanged();
        SaveAndNotify();
    }

    private void QuitAppBtn_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Application.Current.Shutdown();
    }
}
