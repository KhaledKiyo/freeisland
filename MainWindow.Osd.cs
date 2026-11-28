using System.Diagnostics;
using System.Media;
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
        Dispatcher.Invoke(() =>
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
        Dispatcher.Invoke(() =>
        {
            _currentBrightness = percent;
            _updatingBrightnessFromOs = true;
            BrightnessSlider.Value = percent;
            _updatingBrightnessFromOs = false;
            BrightnessPercentText.Text = $"{percent}%";

            if (!_isExpanded)
            {
                ShowCompactOsd($"Bri {percent}%", percent, OsdIconKind.Brightness);
            }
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
            int b = _brightnessService.GetBrightness();
            _currentBrightness = b;
            _updatingBrightnessFromOs = true;
            BrightnessSlider.Value = b;
            _updatingBrightnessFromOs = false;
            BrightnessSlider.IsEnabled = true;
            BrightnessPercentText.Text = $"{b}%";
        }
        else
        {
            BrightnessSlider.IsEnabled = false;
            BrightnessPercentText.Text = "N/A";
        }

        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        if (power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery))
        {
            BatteryStatusText.Text = "AC Power";
        }
        else
        {
            int pct = (int)Math.Round(power.BatteryLifePercent * 100);
            bool charging = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            BatteryStatusText.Text = charging ? $"{pct}% Charging" : $"{pct}% Battery";
        }
    }

    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingBrightnessFromOs || !IsLoaded || !_brightnessService.IsSupported) return;
        int val = (int)Math.Round(e.NewValue);
        _currentBrightness = val;
        BrightnessPercentText.Text = $"{val}%";
        _brightnessService.SetBrightness(val);
        UpdateCompactBadge();
    }

    private void SnipBtn_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(false);
        try
        {
            Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });
        }
        catch
        {
            // Ignore if Snipping Tool protocol unavailable
        }
    }

    private void FocusTimer_Tick(object? sender, EventArgs e)
    {
        if (_focusRemaining.TotalSeconds <= 1)
        {
            _focusRemaining = TimeSpan.Zero;
            _focusRunning = false;
            _focusTimer.Stop();
            SystemSounds.Asterisk.Play();
            UpdateTimerUi();
            if (!_isExpanded)
            {
                ShowCompactOsd("Done!", 100, OsdIconKind.Timer);
            }
            return;
        }

        _focusRemaining = _focusRemaining.Subtract(TimeSpan.FromSeconds(1));
        UpdateTimerUi();
    }

    private void TimerPresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string raw } || !int.TryParse(raw, out int minutes))
            return;

        _focusTimer.Stop();
        _focusRunning = false;
        _focusPresetMinutes = minutes;
        _focusRemaining = TimeSpan.FromMinutes(minutes);
        UpdateTimerUi();
    }

    private void TimerStartPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_focusRemaining == TimeSpan.Zero)
        {
            _focusRemaining = TimeSpan.FromMinutes(_focusPresetMinutes);
        }

        _focusRunning = !_focusRunning;
        if (_focusRunning)
            _focusTimer.Start();
        else
            _focusTimer.Stop();

        UpdateTimerUi();
    }

    private void UpdateTimerUi()
    {
        string formatted = $"{(int)_focusRemaining.TotalMinutes:D2}:{_focusRemaining.Seconds:D2}";
        TimerStartPauseBtn.Content = _focusRunning ? $"Pause {formatted}" : formatted;
        ExpandedTimerHint.Text = _focusRunning ? formatted : string.Empty;
        UpdateCompactBadge();
        UpdateMiniNotchIndicator();
    }

    private void UpdateCompactBadge()
    {
        if (_osdActive)
        {
            CompactBadgeText.Text = _osdText;
            CompactBadgeText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.AccentHex));
            CompactBadgeText.Visibility = Visibility.Visible;
        }
        else if (_focusRunning)
        {
            CompactBadgeText.Text = $"{(int)_focusRemaining.TotalMinutes:D2}:{_focusRemaining.Seconds:D2}";
            CompactBadgeText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.AccentHex));
            CompactBadgeText.Visibility = Visibility.Visible;
        }
        else
        {
            string custom = BuildCustomCompactBadge();
            if (string.IsNullOrEmpty(custom) || (_mediaIsPlaying && _settings.CompactWidth < 145))
            {
                CompactBadgeText.Text = string.Empty;
                CompactBadgeText.Visibility = Visibility.Collapsed;
            }
            else
            {
                CompactBadgeText.Text = custom;
                CompactBadgeText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9A9A9A"));
                CompactBadgeText.Visibility = Visibility.Visible;
            }
        }

        UpdateCompactAdaptiveLayout();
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

        bool hideTitleForNarrowOverlay = w <= 130 || (_osdActive && w < 155) || (_focusRunning && w < 140);
        CompactTitleHost.Visibility = hideTitleForNarrowOverlay ? Visibility.Collapsed : Visibility.Visible;

        if (_mediaIsPlaying)
        {
            bool useCava = w <= 130 && !_osdActive && !_focusRunning && !_isExpanded;
            if (useCava)
            {
                EqualizerPanel.Visibility = Visibility.Collapsed;
                StartCava();
            }
            else
            {
                StopCava();
                EqualizerPanel.Visibility = (_osdActive && w < 155) ? Visibility.Collapsed : Visibility.Visible;
            }
        }
        else
        {
            StopCava();
        }
    }

    private string BuildCustomCompactBadge()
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
        return string.Join(" · ", parts);
    }

    private void ShowCompactOsd(string label, int percent, OsdIconKind icon)
    {
        if (!_settings.ShowOsdPopups) return;

        if (_isFullscreenCompact && !_isExpanded)
        {
            TransitionCompactSurface(toMiniNotch: false);
        }

        _osdText = label;
        _osdActive = true;
        UpdateCompactBadge();

        var accent = (Color)ColorConverter.ConvertFromString(_settings.AccentHex);
        var accentBrush = new SolidColorBrush(accent);
        OsdIconPath.Data = Geometry.Parse(GetOsdIconData(icon));
        OsdIconPath.Stroke = accentBrush;
        OsdIconPath.Visibility = Visibility.Visible;
        OsdBarFill.Background = accentBrush;

        double trackWidth = OsdBarTrack.ActualWidth > 0 ? OsdBarTrack.ActualWidth : Math.Max(40, _settings.CompactWidth - 24);
        double targetWidth = trackWidth * (Math.Clamp(percent, 0, 100) / 100.0);

        OsdBarTrack.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        OsdBarFill.BeginAnimation(WidthProperty, new DoubleAnimation(targetWidth, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });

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
        _osdActive = false;
        OsdIconPath.Visibility = Visibility.Collapsed;
        OsdBarTrack.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));
        UpdateCompactBadge();

        if (_isFullscreenCompact && !_isExpanded)
        {
            TransitionCompactSurface(toMiniNotch: true);
        }
    }

    private void OnFullscreenChanged(bool _)
    {
        Dispatcher.Invoke(UpdateFullscreenVisibility);
    }

    private void UpdateFullscreenVisibility()
    {
        bool shouldShrink = _settings.AutoHideFullscreen && _fullscreenService.IsFullscreen;
        if (shouldShrink == _isFullscreenCompact) return;

        _isFullscreenCompact = shouldShrink;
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
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(220);

        if (toMiniNotch)
        {
            CompactView.Visibility = Visibility.Collapsed;
            FullscreenNotchView.Visibility = Visibility.Visible;
            IslandBorder.CornerRadius = new CornerRadius(0, 0, 8, 8);
            AnimateDouble(IslandBorder, WidthProperty, FullscreenNotchWidth, duration, ease);
            AnimateDouble(IslandBorder, HeightProperty, FullscreenNotchHeight, duration, ease);
            IslandBorder.BeginAnimation(OpacityProperty, null);
            IslandBorder.Opacity = 1.0;
            AnimateDouble(this, TopProperty, _monitorBaseTop, duration, ease);
        }
        else
        {
            FullscreenNotchView.Visibility = Visibility.Collapsed;
            CompactView.Visibility = Visibility.Visible;
            IslandBorder.CornerRadius = new CornerRadius(17);
            AnimateDouble(IslandBorder, WidthProperty, _settings.CompactWidth, duration, ease);
            AnimateDouble(IslandBorder, HeightProperty, CompactHeight, duration, ease);
            IslandBorder.BeginAnimation(OpacityProperty, null);
            IslandBorder.Opacity = 1.0;
            AnimateDouble(this, TopProperty, _monitorBaseTop + (_settings.FloatingTop ? 6 : 0), duration, ease);
        }
    }
}
