using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FreeIsland.Services;

namespace FreeIsland;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Action _onSettingsChanged;
    private readonly Action _onMonitorChanged;
    private bool _updatingUi;

    public SettingsWindow(AppSettings settings, Action onSettingsChanged, Action onMonitorChanged)
    {
        InitializeComponent();
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        _onMonitorChanged = onMonitorChanged;
        RefreshUi();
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

        OpacitySlider.Value = Math.Round(_settings.Opacity * 100);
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

        ToggleHoverBtn.Content = _settings.ExpandOnHover ? "Open: Hover" : "Open: Click";
        CycleDelayBtn.Content = _settings.CollapseDelayMs switch
        {
            <= 180 => "Delay: Fast",
            >= 600 => "Delay: Slow",
            _ => "Delay: Normal"
        };
        ToggleScrollVolBtn.Content = _settings.ScrollVolume ? "Scroll Vol: On" : "Scroll Vol: Off";
        ToggleOsdBtn.Content = _settings.ShowOsdPopups ? "OSD Popups: On" : "OSD Popups: Off";
        ToggleAutoHideBtn.Content = _settings.AutoHideFullscreen ? "Fullscreen: Auto-Hide" : "Fullscreen: Stay";

        CycleMonitorBtn.Content = GetMonitorButtonLabel();
        ToggleStartupBtn.Content = StartupService.IsEnabled() ? "Startup: On" : "Startup: Off";

        _updatingUi = false;
    }

    private static void SetPillButtonActive(System.Windows.Controls.Button btn, bool active)
    {
        btn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#3D3D3D" : "#262626"));
        btn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#F5F5F5" : "#8A8A8A"));
    }

    private void SaveAndNotify()
    {
        RefreshUi();
        _onSettingsChanged();
        SettingsService.Save(_settings);
    }

    private void WidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingUi || !IsLoaded) return;
        _settings.CompactWidth = Math.Round(e.NewValue);
        WidthValueText.Text = $"{(int)_settings.CompactWidth}";
        _onSettingsChanged();
        SettingsService.Save(_settings);
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingUi || !IsLoaded) return;
        _settings.Opacity = Math.Clamp(e.NewValue / 100.0, 0.75, 1.0);
        OpacityValueText.Text = $"{(int)Math.Round((1.0 - _settings.Opacity) * 100)}%";
        _onSettingsChanged();
        SettingsService.Save(_settings);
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
        StartupService.SetEnabled(!StartupService.IsEnabled());
        RefreshUi();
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

        _onMonitorChanged();
        SaveAndNotify();
    }

    private void QuitAppBtn_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Application.Current.Shutdown();
    }
}
