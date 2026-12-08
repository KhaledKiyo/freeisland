using System.Diagnostics;
using System.IO;
using System.Media;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using FreeIsland.Services;
using Microsoft.Win32;

namespace FreeIsland;

public partial class MainWindow
{
    private void OnVolumeChanged(int percent, bool isMuted)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _currentVolume = percent;
            _isMuted = isMuted;

            _updatingVolumeFromOs = true;
            VolumeSlider.Value = percent;
            _updatingVolumeFromOs = false;

            VolumePercentText.Text = isMuted ? "Muted" : $"{percent}%";
            VolumeOnIcon.Visibility = isMuted ? Visibility.Collapsed : Visibility.Visible;
            VolumeMuteIcon.Visibility = isMuted ? Visibility.Visible : Visibility.Collapsed;
            HeaderVolumeOnIcon.Visibility = isMuted ? Visibility.Collapsed : Visibility.Visible;
            HeaderVolumeMuteIcon.Visibility = isMuted ? Visibility.Visible : Visibility.Collapsed;
            HeaderMuteBtn.ToolTip = isMuted ? "Unmute" : $"Mute ({percent}%)";

            bool showOsd = _hasInitialVolume && !_isExpanded;
            _hasInitialVolume = true;
            if (showOsd)
            {
                ShowCompactOsd(
                    isMuted ? "Muted" : $"Vol {percent}%",
                    isMuted ? 0 : percent,
                    isMuted ? OsdIconKind.VolumeMute : OsdIconKind.Volume);
            }
            else
            {
                UpdateCompactBadge();
            }
        });
    }

    private void OnBrightnessChanged(int percent)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _currentBrightness = percent;
            _updatingBrightnessFromOs = true;
            BrightnessSlider.Value = percent;
            _updatingBrightnessFromOs = false;
            BrightnessPercentText.Text = $"{percent}%";
            BrightnessStatusText.Text = string.Empty;
            BrightnessStatusText.Visibility = Visibility.Collapsed;

            if (!_isExpanded)
            {
                ShowCompactOsd($"Bri {percent}%", percent, OsdIconKind.Brightness);
            }
        });
    }

    private void OnBrightnessOperationFailed(string message)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_brightnessService.TryGetBrightness(out int actualBrightness))
            {
                _currentBrightness = actualBrightness;
                _updatingBrightnessFromOs = true;
                BrightnessSlider.Value = actualBrightness;
                _updatingBrightnessFromOs = false;
                BrightnessPercentText.Text = $"{actualBrightness}%";
            }
            BrightnessStatusText.Text = message;
            BrightnessStatusText.Visibility = Visibility.Visible;
        });
    }

    private void OnLockKeyChanged(string keyName, bool isOn)
    {
        Dispatcher.Invoke(() =>
        {
            if (!_isExpanded)
            {
                var icon = keyName == "Caps" ? OsdIconKind.CapsLock : OsdIconKind.NumLock;
                ShowCompactOsd($"{keyName} {(isOn ? "On" : "Off")}", isOn ? 100 : 0, icon);
            }
        });
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!IsLoaded) return;
                CenterAtTop();
                _lastPowerLineOnline = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus ==
                                       System.Windows.Forms.PowerLineStatus.Online;
                _brightnessService.Refresh(new System.Windows.Interop.WindowInteropHelper(this).Handle);
                _brightnessService.SetPollingEnabled(_isExpanded && _currentTab == TabId.System);
                RefreshSystemControls();
                UpdateFullscreenVisibility();
                _ = _mediaService.RefreshAsync();
            });
            return;
        }
        if (e.Mode != PowerModes.StatusChange) return;

        Dispatcher.Invoke(() =>
        {
            var power = System.Windows.Forms.SystemInformation.PowerStatus;
            bool online = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            if (online == _lastPowerLineOnline) return;

            _lastPowerLineOnline = online;
            RefreshSystemControls();

            if (!_isExpanded)
            {
                int pct = (int)Math.Round(power.BatteryLifePercent * 100);
                ShowCompactOsd(
                    online ? $"Charging {pct}%" : $"Battery {pct}%",
                    pct,
                    online ? OsdIconKind.PowerCharging : OsdIconKind.PowerBattery);
            }
        });
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsLoaded) return;
            CenterAtTop();
            _brightnessService.Refresh(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            RefreshSystemControls();
            UpdateFullscreenVisibility();
        });
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingVolumeFromOs || !IsLoaded) return;
        _audioService.SetVolume((int)Math.Round(e.NewValue));
    }

    private void MuteBtn_Click(object sender, RoutedEventArgs e) => _audioService.ToggleMute();

    private void RefreshSystemControls()
    {
        if (_brightnessService.IsSupported)
        {
            BrightnessSlider.IsEnabled = true;
            BrightnessSlider.Visibility = Visibility.Visible;
            BrightnessUnavailableText.Visibility = Visibility.Collapsed;
            if (_brightnessService.TryGetBrightness(out int b))
            {
                _currentBrightness = b;
                _updatingBrightnessFromOs = true;
                BrightnessSlider.Value = b;
                _updatingBrightnessFromOs = false;
                BrightnessSlider.ToolTip = "Display brightness, percent";
                BrightnessPercentText.ToolTip = null;
                BrightnessPercentText.Text = $"{b}%";
                BrightnessStatusText.Text = string.Empty;
                BrightnessStatusText.Visibility = Visibility.Collapsed;
            }
            else
            {
                BrightnessPercentText.Text = "—";
                BrightnessSlider.ToolTip = "Brightness could not be read right now.";
                BrightnessStatusText.Text = "Brightness unavailable right now. Try again shortly.";
                BrightnessStatusText.Visibility = Visibility.Visible;
            }
        }
        else
        {
            BrightnessSlider.Visibility = Visibility.Collapsed;
            BrightnessUnavailableText.Visibility = Visibility.Visible;
            BrightnessPercentText.Text = "N/A";
            BrightnessStatusText.Text = _brightnessService.UnsupportedReason;
            BrightnessStatusText.Visibility = Visibility.Visible;
            BrightnessUnavailableText.ToolTip = _brightnessService.UnsupportedReason;
            BrightnessPercentText.ToolTip = _brightnessService.UnsupportedReason;
        }

        RefreshAudioOutputDevices();
        RefreshSystemStatus();
    }

    private void RefreshAudioOutputDevices()
    {
        _updatingAudioOutputSelection = true;
        try
        {
            AudioOutputStatusText.Visibility = Visibility.Collapsed;
            AudioOutputCombo.ToolTip = "Choose the system audio output device";
            var devices = _audioService.GetOutputDevices();
            AudioOutputCombo.ItemsSource = devices;
            AudioOutputCombo.SelectedValue = _audioService.GetDefaultOutputDeviceId();
            AudioOutputCombo.IsEnabled = devices.Count > 0;
            if (devices.Count == 0)
            {
                AudioOutputStatusText.Text = "No active audio output devices found.";
                AudioOutputStatusText.Visibility = Visibility.Visible;
            }
            else if (!_audioService.IsInitialized && !string.IsNullOrWhiteSpace(_audioService.InitializationError))
            {
                AudioOutputStatusText.Text = $"Volume controls unavailable: {_audioService.InitializationError}";
                AudioOutputStatusText.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException)
        {
            AudioOutputCombo.ItemsSource = null;
            AudioOutputCombo.SelectedIndex = -1;
            AudioOutputCombo.IsEnabled = false;
            AudioOutputCombo.ToolTip = ex.Message;
            AudioOutputStatusText.Text = $"Audio outputs unavailable: {ex.Message}";
            AudioOutputStatusText.Visibility = Visibility.Visible;
        }
        finally
        {
            _updatingAudioOutputSelection = false;
        }
    }

    private void AudioOutputCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_updatingAudioOutputSelection || !IsLoaded || AudioOutputCombo.SelectedValue is not string deviceId)
            return;

        try
        {
            _audioService.SetDefaultOutputDevice(deviceId);
            _audioService.Initialize();
            if (!_audioService.IsInitialized)
                throw new InvalidOperationException(_audioService.InitializationError ?? "Windows could not initialize the selected audio output.");

            RefreshAudioOutputDevices();
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            _audioService.Initialize();
            RefreshAudioOutputDevices();
            AudioOutputStatusText.Text = $"Could not switch audio output: {ex.Message}";
            AudioOutputStatusText.Visibility = Visibility.Visible;
        }
    }

    private async void RefreshSystemStatus()
    {
        int refreshVersion = ++_systemStatusRefreshVersion;
        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        if (power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery))
        {
            BatteryStatusText.Text = "AC Power";
        }
        else
        {
            float batteryLifePercent = power.BatteryLifePercent;
            string percentage = float.IsFinite(batteryLifePercent) && batteryLifePercent is >= 0 and <= 1
                ? $"{(int)Math.Round(batteryLifePercent * 100)}%"
                : "Battery";
            bool onPower = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            bool charging = power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.Charging);
            string powerState = onPower ? (charging ? "Charging" : "Plugged in") : "On battery";
            TimeSpan remainingTime = power.BatteryLifeRemaining > 0
                ? TimeSpan.FromSeconds(power.BatteryLifeRemaining)
                : TimeSpan.Zero;
            string remaining = !onPower && remainingTime > TimeSpan.Zero
                ? $" · {(int)remainingTime.TotalHours}h {remainingTime.Minutes}m left"
                : string.Empty;
            BatteryStatusText.Text = $"{percentage} {powerState}{remaining}";
        }

        string networkStatus;
        try
        {
            networkStatus = await Task.Run(GetNetworkStatus);
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not refresh network status", ex);
            networkStatus = "Network status unavailable";
        }

        if (IsLoaded && refreshVersion == _systemStatusRefreshVersion)
            NetworkStatusText.Text = networkStatus;
    }

    private static string GetNetworkStatus()
    {
        try
        {
            if (!NetworkInterface.GetIsNetworkAvailable())
                return "Offline";

            var activeInterfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(networkInterface => networkInterface.OperationalStatus == OperationalStatus.Up);
            if (activeInterfaces.Any(networkInterface => networkInterface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
                return "Wi-Fi";
            if (activeInterfaces.Any(networkInterface => networkInterface.NetworkInterfaceType == NetworkInterfaceType.Ethernet))
                return "Ethernet";
            return "Connected";
        }
        catch (NetworkInformationException)
        {
            return "Unavailable";
        }
    }

    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingBrightnessFromOs || !IsLoaded || !_brightnessService.IsSupported) return;
        int val = (int)Math.Round(e.NewValue);
        _currentBrightness = val;
        BrightnessPercentText.Text = $"{val}%";
        BrightnessStatusText.Text = string.Empty;
        BrightnessStatusText.Visibility = Visibility.Collapsed;
        _brightnessService.SetBrightness(val);
        UpdateCompactBadge();
    }

    private void SnipBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var process = Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });
            if (process is null) throw new InvalidOperationException("Windows did not open Snipping Tool.");
            SystemActionStatusText.Text = string.Empty;
            SystemActionStatusText.Visibility = Visibility.Collapsed;
            SetExpanded(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            AppLog.Write("Could not open Snipping Tool", ex);
            SystemActionStatusText.Text = "Snipping Tool could not be opened.";
            SystemActionStatusText.Visibility = Visibility.Visible;
        }
    }

    private void FocusTimer_Tick(object? sender, EventArgs e)
    {
        _focusRemaining = _focusDeadlineUtc - DateTimeOffset.UtcNow;
        if (_focusRemaining <= TimeSpan.Zero)
        {
            _focusRemaining = TimeSpan.Zero;
            _focusRunning = false;
            _focusTimer.Stop();
            _timerCompletionVisible = true;
            PlayTimerCompletionSound();
            UpdateTimerUi();
            _focusCompletionDisplayTimer.Stop();
            _focusCompletionDisplayTimer.Start();
            if (!_isExpanded)
            {
                ShowCompactOsd("Done!", 100, OsdIconKind.Timer);
            }
            return;
        }

        UpdateTimerUi();
    }

    private void TimerPresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string raw } || !int.TryParse(raw, out int minutes))
            return;

        TimerOptionsPopup.IsOpen = false;
        _focusTimer.Stop();
        _focusRunning = true;
        _focusPresetDuration = TimeSpan.FromMinutes(minutes);
        _focusRemaining = TimeSpan.FromMinutes(minutes);
        _timerCompletionVisible = false;
        _focusCompletionDisplayTimer.Stop();
        _focusDeadlineUtc = DateTimeOffset.UtcNow + _focusRemaining;
        _focusTimer.Start();
        UpdateTimerUi();
    }

    private void TimerOptionsBtn_Click(object sender, RoutedEventArgs e)
    {
        TimerOptionsPopup.IsOpen = !TimerOptionsPopup.IsOpen;
    }

    private void CustomTimerOptionBtn_Click(object sender, RoutedEventArgs e)
    {
        TimerOptionsPopup.IsOpen = false;
        CustomTimerErrorText.Visibility = Visibility.Collapsed;
        CustomTimerPopup.IsOpen = true;
        SystemPanel.SetTimerDuration(_focusPresetDuration);
    }

    private void CustomTimerStartBtn_Click(object sender, RoutedEventArgs e)
    {
        TimeSpan duration = SystemPanel.SelectedTimerDuration;
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(4))
        {
            CustomTimerErrorText.Text = "Choose a duration from 1 second to 4 hours.";
            CustomTimerErrorText.Visibility = Visibility.Visible;
            return;
        }

        _focusTimer.Stop();
        _focusPresetDuration = duration;
        _focusRemaining = duration;
        _focusRunning = true;
        _timerCompletionVisible = false;
        _focusCompletionDisplayTimer.Stop();
        _focusDeadlineUtc = DateTimeOffset.UtcNow + _focusRemaining;
        _focusTimer.Start();
        UpdateTimerUi();
        TimerOptionsPopup.IsOpen = false;
        CustomTimerPopup.IsOpen = false;
    }

    private void TimerStartPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_focusRunning)
        {
            _focusRemaining = _focusDeadlineUtc - DateTimeOffset.UtcNow;
            if (_focusRemaining < TimeSpan.Zero) _focusRemaining = TimeSpan.Zero;
            _focusRunning = false;
            _focusTimer.Stop();
        }
        else
        {
            if (_focusRemaining == TimeSpan.Zero)
                _focusRemaining = _focusPresetDuration;
            _timerCompletionVisible = false;
            _focusCompletionDisplayTimer.Stop();
            _focusDeadlineUtc = DateTimeOffset.UtcNow + _focusRemaining;
            _focusRunning = true;
            _focusTimer.Start();
        }

        UpdateTimerUi();
    }

    private void UpdateTimerUi()
    {
        string formatted = $"{(int)_focusRemaining.TotalMinutes:D2}:{_focusRemaining.Seconds:D2}";
        TimerStartPauseBtn.Content = _timerCompletionVisible ? "Done" : _focusRunning ? $"Pause {formatted}" : formatted;
        ExpandedTimerHint.Text = _focusRunning ? formatted : string.Empty;
        SystemPanel.SetTimerCompleted(_timerCompletionVisible);
        UpdateCompactBadge();
        UpdateMiniNotchIndicator();
    }

    private void PlayTimerCompletionSound()
    {
        try
        {
            if (_timerCompletionPlayer is null)
            {
                var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/TimerComplete.wav"));
                if (resource is null) throw new FileNotFoundException("Timer sound resource was not found.");
                _timerCompletionPlayer = new SoundPlayer(resource.Stream);
                _timerCompletionPlayer.Load();
            }
            _timerCompletionPlayer.Play();
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not play the timer completion sound", ex);
            SystemSounds.Asterisk.Play();
        }
    }

    private void UpdateCompactBadge()
    {
        UpdateCompactAdaptiveLayout();
        double maxBadgeWidth = GetCompactBadgeAvailableWidth();
        CompactBadgeText.MaxWidth = maxBadgeWidth;

        if (_osdActive)
        {
            CompactBadgeText.Text = _osdText;
            CompactBadgeText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.AccentHex));
            CompactBadgeText.Visibility = Visibility.Visible;
            CompactBadgeText.ToolTip = MeasureCompactBadgeTextWidth(_osdText) > maxBadgeWidth ? _osdText : null;
        }
        else if (_focusRunning)
        {
            CompactBadgeText.Text = $"{(int)_focusRemaining.TotalMinutes:D2}:{_focusRemaining.Seconds:D2}";
            CompactBadgeText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.AccentHex));
            CompactBadgeText.Visibility = Visibility.Visible;
            CompactBadgeText.ToolTip = null;
        }
        else
        {
            string custom = BuildCustomCompactBadge(maxBadgeWidth, out string allBadges);
            if (string.IsNullOrEmpty(custom))
            {
                CompactBadgeText.Text = string.Empty;
                CompactBadgeText.Visibility = Visibility.Collapsed;
                CompactBadgeText.ToolTip = null;
            }
            else
            {
                CompactBadgeText.Text = custom;
                CompactBadgeText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9A9A9A"));
                CompactBadgeText.Visibility = Visibility.Visible;
                CompactBadgeText.ToolTip = custom == allBadges ? null : allBadges;
            }
        }
    }

    private void UpdateCompactAdaptiveLayout()
    {
        double w = _settings.CompactWidth;
        if (w < 135)
        {
            CompactView.Margin = new Thickness(7, 0, 8, 0);
            CompactTitleHost.Margin = new Thickness(6, 0, 4, 0);
        }
        else if (w < 170)
        {
            CompactView.Margin = new Thickness(8, 0, 10, 0);
            CompactTitleHost.Margin = new Thickness(7, 0, 6, 0);
        }
        else
        {
            CompactView.Margin = new Thickness(9, 0, 11, 0);
            CompactTitleHost.Margin = new Thickness(8, 0, 8, 0);
        }

        CompactArtBorder.Visibility = (_osdActive && w < 130) ? Visibility.Collapsed : Visibility.Visible;

        bool hideTitleForNarrowOverlay = w < 160 || (_osdActive && w < 180) || (_focusRunning && w < 140);
        CompactTitleHost.Visibility = hideTitleForNarrowOverlay ? Visibility.Collapsed : Visibility.Visible;

        if (_mediaIsPlaying)
        {
            EqualizerPanel.Visibility = (_osdActive && w < 155) ? Visibility.Collapsed : Visibility.Visible;
        }
        else
        {
            EqualizerPanel.Visibility = Visibility.Collapsed;
        }

        ConfigureEqualizerBars(w);
    }

    private double GetCompactBadgeAvailableWidth()
    {
        double available = _settings.CompactWidth - CompactView.Margin.Left - CompactView.Margin.Right;
        if (CompactArtBorder.Visibility == Visibility.Visible)
            available -= CompactArtBorder.Width;
        if (CompactTitleHost.Visibility == Visibility.Visible)
        {
            available -= CompactTitleHost.Margin.Left + CompactTitleHost.Margin.Right;
            available -= _mediaIsPlaying ? 34 : 24;
        }
        if (EqualizerPanel.Visibility == Visibility.Visible)
        {
            available -= EqualizerPanel.Margin.Left + EqualizerPanel.Margin.Right;
            foreach (var bar in _equalizerBars)
            {
                if (bar.Visibility == Visibility.Visible)
                    available -= bar.Width + bar.Margin.Left + bar.Margin.Right;
            }
        }
        if (OsdIconPath.Visibility == Visibility.Visible)
            available -= OsdIconPath.Width + OsdIconPath.Margin.Left + OsdIconPath.Margin.Right;

        return Math.Max(0, available - 6);
    }

    private string BuildCustomCompactBadge(double maxWidth, out string allBadges)
    {
        var parts = new List<string>(4);
        if (_settings.BadgeTime)
            parts.Add(DateTime.Now.ToString(_settings.Use24HourClock ? "HH:mm" : "h:mm tt"));
        if (_settings.BadgeVolume)
            parts.Add(_isMuted ? "Muted" : $"Vol {_currentVolume}%");
        if (_settings.BadgeBrightness && _brightnessService.IsSupported)
            parts.Add($"Bri {_currentBrightness}%");
        if (_settings.BadgeBattery)
        {
            var power = System.Windows.Forms.SystemInformation.PowerStatus;
            if (!power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery))
            {
                int pct = (int)Math.Round(power.BatteryLifePercent * 100);
                parts.Add($"Bat {pct}%");
            }
        }

        allBadges = string.Join(" · ", parts);
        var visibleParts = new List<string>(parts.Count);
        foreach (string part in parts)
        {
            string candidate = visibleParts.Count == 0
                ? part
                : $"{string.Join(" · ", visibleParts)} · {part}";
            if (MeasureCompactBadgeTextWidth(candidate) <= maxWidth)
                visibleParts.Add(part);
        }

        return string.Join(" · ", visibleParts);
    }

    private double MeasureCompactBadgeTextWidth(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        var formattedText = new FormattedText(
            text,
            System.Globalization.CultureInfo.CurrentUICulture,
            CompactBadgeText.FlowDirection,
            new Typeface(
                CompactBadgeText.FontFamily,
                CompactBadgeText.FontStyle,
                CompactBadgeText.FontWeight,
                CompactBadgeText.FontStretch),
            CompactBadgeText.FontSize,
            Brushes.White,
            VisualTreeHelper.GetDpi(CompactBadgeText).PixelsPerDip);
        return formattedText.WidthIncludingTrailingWhitespace;
    }

    private void ShowCompactOsd(string label, int percent, OsdIconKind icon)
    {
        if (!_settings.ShowOsdPopups) return;

        bool osdWasActive = _osdActive;
        _osdText = label;
        TransitionPresentation(state => state.ShowOsd());
        if (_isFullscreenCompact && !_isExpanded && !osdWasActive)
            TransitionCompactSurface(toMiniNotch: false);
        TransitionCompactBadge();

        var accent = (Color)ColorConverter.ConvertFromString(_settings.AccentHex);
        var accentBrush = new SolidColorBrush(accent);
        OsdIconPath.Data = Geometry.Parse(GetOsdIconData(icon));
        OsdIconPath.Stroke = accentBrush;
        OsdIconPath.Visibility = Visibility.Visible;
        OsdBarFill.Background = accentBrush;

        double trackWidth = OsdBarTrack.ActualWidth > 0 ? OsdBarTrack.ActualWidth : Math.Max(40, _settings.CompactWidth - 24);
        double targetWidth = trackWidth * (Math.Clamp(percent, 0, 100) / 100.0);
        if (_settings.ReduceMotion)
            OsdBarFill.Width = targetWidth;

        AnimateDouble(
            OsdBarTrack,
            OpacityProperty,
            1,
            TimeSpan.FromMilliseconds(120),
            new CubicEase { EasingMode = EasingMode.EaseOut });
        AnimateDouble(
            OsdBarFill,
            WidthProperty,
            targetWidth,
            TimeSpan.FromMilliseconds(140),
            new CubicEase { EasingMode = EasingMode.EaseOut });

        _osdTimer.Stop();
        _osdTimer.Start();
    }

    private static string GetOsdIconData(OsdIconKind icon) => icon switch
    {
        OsdIconKind.Volume => "M11 5L6 9H2v6h4l5 4V5zM15.54 8.46a5 5 0 0 1 0 7.07",
        OsdIconKind.VolumeMute => "M11 5L6 9H2v6h4l5 4V5zM23 9l-6 6M17 9l6 6",
        OsdIconKind.Brightness => "M12 17a5 5 0 1 0 0-10 5 5 0 0 0 0 10zM12 1v2M12 21v2M4.22 4.22l1.42 1.42M18.36 18.36l1.42 1.42M1 12h2M21 12h2M4.22 19.78l1.42-1.42M18.36 5.64l1.42-1.42",
        OsdIconKind.CapsLock => "M12 4l-7 7h4v5h6v-5h4l-7-7z M6 19h12",
        OsdIconKind.NumLock => "M7 11V7a5 5 0 0 1 10 0v4M5 11h14v10H5z",
        OsdIconKind.PowerCharging => "M13 2L4 14h7l-1 8 9-12h-7l1-8z",
        OsdIconKind.PowerBattery => "M2 7h17v10H2z M21 10v4",
        OsdIconKind.Timer => "M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20z M12 6v6l4 2",
        _ => "M12 12h.01"
    };

    private void HideCompactOsd()
    {
        _osdTimer.Stop();
        TransitionPresentation(state => state.HideOsd());
        OsdIconPath.Visibility = Visibility.Collapsed;
        AnimateDouble(
            OsdBarTrack,
            OpacityProperty,
            0,
            TimeSpan.FromMilliseconds(220),
            new CubicEase { EasingMode = EasingMode.EaseOut });
        TransitionCompactBadge();

        if (_isFullscreenCompact && !_isExpanded)
        {
            TransitionCompactSurface(toMiniNotch: true);
        }
    }

    private void TransitionCompactBadge()
    {
        int transitionVersion = ++_compactBadgeTransitionVersion;
        if (_settings.ReduceMotion || !IsLoaded)
        {
            CompactBadgeText.BeginAnimation(OpacityProperty, null);
            _compactBadgeTransform.BeginAnimation(TranslateTransform.YProperty, null);
            CompactBadgeText.Opacity = 1;
            _compactBadgeTransform.Y = 0;
            UpdateCompactBadge();
            return;
        }

        bool wasVisible = CompactBadgeText.Visibility == Visibility.Visible;
        if (!wasVisible)
        {
            UpdateCompactBadge();
            if (CompactBadgeText.Visibility != Visibility.Visible)
            {
                CompactBadgeText.Opacity = 1;
                _compactBadgeTransform.Y = 0;
                return;
            }

            CompactBadgeText.Opacity = 0;
            _compactBadgeTransform.Y = 2;
            AnimateBadgeIn(transitionVersion);
            return;
        }

        var fadeOut = new DoubleAnimation(CompactBadgeText.Opacity, 0, TimeSpan.FromMilliseconds(70))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (transitionVersion != _compactBadgeTransitionVersion) return;
            CompactBadgeText.BeginAnimation(OpacityProperty, null);
            _compactBadgeTransform.BeginAnimation(TranslateTransform.YProperty, null);
            CompactBadgeText.Opacity = 0;
            _compactBadgeTransform.Y = 2;
            UpdateCompactBadge();
            if (CompactBadgeText.Visibility == Visibility.Visible)
                AnimateBadgeIn(transitionVersion);
            else
            {
                CompactBadgeText.Opacity = 1;
                _compactBadgeTransform.Y = 0;
            }
        };
        CompactBadgeText.BeginAnimation(OpacityProperty, fadeOut);
        _compactBadgeTransform.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(_compactBadgeTransform.Y, -1, TimeSpan.FromMilliseconds(70))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            });
    }

    private void AnimateBadgeIn(int transitionVersion)
    {
        if (_settings.ReduceMotion)
        {
            CompactBadgeText.Opacity = 1;
            _compactBadgeTransform.Y = 0;
            return;
        }

        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        fadeIn.Completed += (_, _) =>
        {
            if (transitionVersion != _compactBadgeTransitionVersion) return;
            CompactBadgeText.BeginAnimation(OpacityProperty, null);
            _compactBadgeTransform.BeginAnimation(TranslateTransform.YProperty, null);
            CompactBadgeText.Opacity = 1;
            _compactBadgeTransform.Y = 0;
        };
        CompactBadgeText.BeginAnimation(OpacityProperty, fadeIn);
        _compactBadgeTransform.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(2, 0, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void OnDisplayStateChanged()
    {
        Dispatcher.Invoke(UpdateFullscreenVisibility);
    }

    private void UpdateFullscreenVisibility()
    {
        bool shouldShrink = AutoHidePolicy.ShouldHide(
            _settings.AutoHideFullscreen,
            _fullscreenService.IsFullscreen,
            _settings.AutoHideMaximized,
            _fullscreenService.IsMaximized);
        if (shouldShrink == _isFullscreenCompact) return;

        TransitionPresentation(state => state.SetFullscreenCompact(shouldShrink));
        if (_isExpanded)
        {
            if (shouldShrink) SetExpanded(false);
            return;
        }

        if (!_osdActive)
        {
            TransitionCompactSurface(toMiniNotch: shouldShrink);
        }
        if (!shouldShrink)
        {
            WindowHelper.EnsureTopMost(this);
        }
    }

    private void TransitionCompactSurface(bool toMiniNotch)
    {
        int transitionVersion = ++_compactSurfaceTransitionVersion;
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(220);

        if (toMiniNotch)
        {
            CompactView.BeginAnimation(OpacityProperty, null);
            CompactView.Opacity = 1;
            CompactView.Visibility = Visibility.Collapsed;
            FullscreenNotchView.Visibility = Visibility.Collapsed;
            IslandBorder.CornerRadius = new CornerRadius(7);
            AnimateIslandSize(FullscreenNotchWidth, FullscreenNotchHeight, duration, ease, () =>
            {
                if (transitionVersion != _compactSurfaceTransitionVersion ||
                    _isExpanded ||
                    !_isFullscreenCompact ||
                    _osdActive)
                {
                    return;
                }

                IslandBorder.CornerRadius = new CornerRadius(0, 0, 8, 8);
                FullscreenNotchView.Visibility = Visibility.Visible;
            });
            IslandBorder.BeginAnimation(OpacityProperty, null);
            IslandBorder.Opacity = 1.0;
            AnimateDouble(this, TopProperty, _monitorBaseTop, duration, ease);
        }
        else
        {
            FullscreenNotchView.Visibility = Visibility.Collapsed;
            CompactView.Visibility = Visibility.Collapsed;
            IslandBorder.CornerRadius = new CornerRadius(17);
            AnimateIslandSize(_settings.CompactWidth, CompactHeight, duration, ease, () =>
            {
                if (transitionVersion != _compactSurfaceTransitionVersion ||
                    _isExpanded ||
                    (_isFullscreenCompact && !_osdActive))
                {
                    return;
                }

                RevealCompactView();
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, UpdateCompactTitleMarquee);
                if (_mediaIsPlaying)
                    StartEqualizer();
            });
            IslandBorder.BeginAnimation(OpacityProperty, null);
            IslandBorder.Opacity = 1.0;
            AnimateDouble(this, TopProperty, _monitorBaseTop + (_settings.FloatingTop ? 6 : 0), duration, ease);
        }
    }
}
