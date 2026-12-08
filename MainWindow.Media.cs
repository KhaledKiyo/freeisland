using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using FreeIsland.Services;
using Point = System.Windows.Point;

namespace FreeIsland;

public partial class MainWindow
{
    private void OnMediaChanged(MediaInfo info)
    {
        lock (_mediaUpdateLock)
        {
            _pendingMediaInfo = info;
            if (_mediaUpdateScheduled) return;
            _mediaUpdateScheduled = true;
        }

        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.DataBind,
            new Action(ProcessPendingMediaUpdate));
    }

    private void ProcessPendingMediaUpdate()
    {
        MediaInfo? info;
        lock (_mediaUpdateLock)
        {
            info = _pendingMediaInfo;
            _pendingMediaInfo = null;
        }

        try
        {
            if (info is not null)
                ApplyMediaChanged(info);
        }
        finally
        {
            bool scheduleNext;
            lock (_mediaUpdateLock)
            {
                scheduleNext = _pendingMediaInfo is not null;
                if (!scheduleNext)
                    _mediaUpdateScheduled = false;
            }

            if (scheduleNext)
            {
                Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.DataBind,
                    new Action(ProcessPendingMediaUpdate));
            }
        }
    }

    private void ApplyMediaChanged(MediaInfo info)
    {
        bool playbackChanged = _mediaIsPlaying != info.IsPlaying;
        bool dominantColorChanged = _currentDominantColor != info.DominantColor;
        string compactTitle = info.HasSession ? info.Title : string.Empty;
        bool metadataChanged = MediaPlayerView.WouldMetadataChange(info);
        bool compactTitleChanged = !string.Equals(CompactTitleText.Text, compactTitle, StringComparison.Ordinal);

        _latestMediaInfo = info;
        _mediaIsPlaying = info.IsPlaying;
        _mediaUpdated = info.LastUpdated;
        _currentDominantColor = info.DominantColor;
        WaveTimeline.SetPlaybackState(
            info.IsPlaying,
            info.Position,
            info.Duration,
            info.LastUpdated,
            info.PlaybackRate,
            info.CanSeek);
        UpdateWaveTimerState();

        if (metadataChanged || compactTitleChanged)
            TransitionMediaMetadata(ApplyLatestMediaMetadata);
        else
            ApplyLatestMediaMetadata();

        if (playbackChanged)
        {
            if (info.IsPlaying)
                StartEqualizer();
            else
                StopEqualizer();
            UpdateCompactBadge();
        }

        if (playbackChanged || dominantColorChanged)
            UpdateDynamicTheme();
        WaveTimeline.RefreshDisplay();
    }

    private void ApplyLatestMediaMetadata()
    {
        MediaInfo? info = _latestMediaInfo;
        if (info is null) return;

        bool titleChanged = !string.Equals(MediaTitleText.Text, info.Title, StringComparison.Ordinal);
        bool albumArtChanged = MediaPlayerView.WouldAlbumArtChange(info);
        MediaPlayerView.ApplySnapshot(info);
        if (titleChanged)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, UpdateMediaTitleMarquee);
        if (albumArtChanged)
        {
            CompactAlbumArt.Source = info.AlbumArt;
        }

        bool hasAlbumArt = info.AlbumArt is not null;
        CompactAlbumArt.Visibility = hasAlbumArt ? Visibility.Visible : Visibility.Collapsed;
        CompactStatusDot.Visibility = hasAlbumArt ? Visibility.Collapsed : Visibility.Visible;
        if (!hasAlbumArt)
        {
            Color statusColor = info.IsPlaying
                ? (Color)ColorConverter.ConvertFromString(_settings.AccentHex)
                : (Color)ColorConverter.ConvertFromString("#7A7A7A");
            if (CompactStatusDot.Fill is not SolidColorBrush currentBrush || currentBrush.Color != statusColor)
                CompactStatusDot.Fill = new SolidColorBrush(statusColor);
        }

        string compactTitle = info.HasSession ? info.Title : string.Empty;
        if (!string.Equals(CompactTitleText.Text, compactTitle, StringComparison.Ordinal))
        {
            CompactTitleText.Text = compactTitle;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, UpdateCompactTitleMarquee);
        }
    }

    private void TransitionMediaMetadata(Action applyMetadata)
    {
        FrameworkElement[] visuals =
        [
            MediaTitleText,
            MediaArtistText,
            MediaContextText,
            CompactTitleText,
            ExpandedAlbumArt,
            CompactAlbumArt,
            CompactStatusDot
        ];

        if (_settings.ReduceMotion || !IsLoaded)
        {
            applyMetadata();
            return;
        }

        int transitionVersion = ++_mediaTransitionVersion;
        var fadeOut = new DoubleAnimation(MediaTitleText.Opacity, 0, TimeSpan.FromMilliseconds(75))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (transitionVersion != _mediaTransitionVersion) return;

            foreach (var visual in visuals)
            {
                visual.BeginAnimation(OpacityProperty, null);
                visual.Opacity = 0;
            }

            applyMetadata();

            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(125))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            fadeIn.Completed += (_, _) =>
            {
                if (transitionVersion != _mediaTransitionVersion) return;
                foreach (var visual in visuals)
                {
                    visual.BeginAnimation(OpacityProperty, null);
                    visual.Opacity = 1;
                }
            };
            MediaTitleText.BeginAnimation(OpacityProperty, fadeIn);
            foreach (var visual in visuals)
            {
                if (ReferenceEquals(visual, MediaTitleText)) continue;
                visual.BeginAnimation(
                    OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(125))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
            }
        };

        foreach (var visual in visuals)
        {
            double opacity = visual.Opacity;
            visual.BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(opacity, 0, TimeSpan.FromMilliseconds(75))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                });
        }
        MediaTitleText.BeginAnimation(OpacityProperty, fadeOut);
    }

    private async Task SeekMediaAsync(TimeSpan target)
    {
        TimeSpan previousPosition = WaveTimeline.GetCurrentPosition();
        _mediaUpdated = DateTimeOffset.UtcNow;
        DateTimeOffset seekUpdateTime = _mediaUpdated;
        WaveTimeline.SetOptimisticPosition(target);
        try
        {
            await _mediaService.SeekAsync(target);
        }
        catch (Exception ex)
        {
            if (_mediaUpdated == seekUpdateTime)
            {
                _mediaUpdated = DateTimeOffset.UtcNow;
                WaveTimeline.SetOptimisticPosition(previousPosition);
            }
            AppLog.Write("Could not seek media playback", ex);
            ShowMediaActionError("seek", ex);
        }
    }

    private void ShowMediaActionError(string action, Exception exception)
    {
        MediaPlayerView.ShowActionError(action, exception);
    }

    private void StartEqualizer()
    {
        UpdateCompactAdaptiveLayout();
        if (CompactView.Visibility != Visibility.Visible || EqualizerPanel.Visibility != Visibility.Visible)
        {
            _equalizerTimer.Stop();
            return;
        }

        if (_settings.ReduceMotion)
        {
            _equalizerTimer.Stop();
            return;
        }

        if (!_equalizerTimer.IsEnabled)
            _equalizerTimer.Start();
    }

    private void ConfigureEqualizerBars(double compactWidth)
    {
        double scale = Math.Clamp((compactWidth - 130) / 150, 0, 1);
        double barWidth = 2.2 + scale * 0.9;
        double spacing = 2.3 + scale * 0.8;
        double panelHeight = 20 + scale * 2;
        double[] staticLevels = [0.08, 0.2, 0.38, 0.62, 0.5, 0.82, 0.72, 0.56, 0.78, 0.44, 0.22, 0.08];

        EqualizerPanel.Height = panelHeight;
        EqualizerPanel.Margin = new Thickness(0, 0, compactWidth < 150 ? 4 : 7, 0);

        for (int i = 0; i < _equalizerBars.Length; i++)
        {
            var bar = _equalizerBars[i];
            bar.Visibility = Visibility.Visible;
            bar.Width = barWidth;
            bar.Height = panelHeight;
            bar.RenderTransformOrigin = new Point(0.5, 0.5);
            if (bar.RenderTransform is not ScaleTransform)
                bar.RenderTransform = new ScaleTransform(1, 1);
            bar.CornerRadius = new CornerRadius(barWidth / 2);
            bar.Margin = i < _equalizerBars.Length - 1 ? new Thickness(0, 0, spacing, 0) : new Thickness(0);
            if (_settings.ReduceMotion)
            {
                ((ScaleTransform)bar.RenderTransform).ScaleY =
                    (3 + staticLevels[i] * (panelHeight - 3)) / panelHeight;
                bar.Opacity = 0.55 + 0.45 * staticLevels[i];
            }
        }
    }

    private void StopEqualizer()
    {
        _equalizerTimer.Stop();
        EqualizerPanel.Visibility = Visibility.Collapsed;
    }

    private void UpdateEqualizerBars()
    {
        if (!_mediaIsPlaying ||
            CompactView.Visibility != Visibility.Visible ||
            EqualizerPanel.Visibility != Visibility.Visible)
        {
            _equalizerTimer.Stop();
            return;
        }

        float audioPeak = _audioService.GetAudioPeak();
        double energy = audioPeak > 0.015f
            ? Math.Clamp(Math.Pow(audioPeak, 0.55) * 1.15, 0.24, 1.0)
            : 0.24;
        _equalizerPhase += 0.13 + energy * 0.17;

        double maxHeight = EqualizerPanel.Height;
        double minHeight = 3;
        for (int i = 0; i < _equalizerBars.Length; i++)
        {
            var bar = _equalizerBars[i];
            double position = i / (double)(_equalizerBars.Length - 1) * 2 - 1;
            double envelope = 1.0 - 0.36 * position * position;
            double waveA = Math.Sin(_equalizerPhase + i * 0.65);
            double waveB = Math.Sin(_equalizerPhase * 1.73 - i * 1.15);
            double waveC = Math.Cos(_equalizerPhase * 0.85 + i * 0.42);
            double variation = (Random.Shared.NextDouble() - 0.5) * 0.34 * energy;
            double target = Math.Clamp(
                (0.44 + 0.28 * waveA + 0.18 * waveB + 0.12 * waveC + variation) *
                envelope *
                (0.36 + 0.72 * energy),
                0.12,
                1.0);

            if (target > _equalizerLevels[i])
                _equalizerLevels[i] += (target - _equalizerLevels[i]) * 0.55;
            else
                _equalizerLevels[i] = Math.Max(target, _equalizerLevels[i] - 0.075);
            ((ScaleTransform)bar.RenderTransform).ScaleY =
                (minHeight + _equalizerLevels[i] * (maxHeight - minHeight)) / maxHeight;
            bar.Opacity = 0.55 + 0.45 * _equalizerLevels[i];
        }
    }

    private async void PlayPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        try { await _mediaService.TogglePlayPauseAsync(); }
        catch (Exception ex)
        {
            AppLog.Write("Could not toggle media playback", ex);
            ShowMediaActionError("change playback", ex);
        }
    }

    private async void PrevMediaBtn_Click(object sender, RoutedEventArgs e)
    {
        try { await _mediaService.PreviousAsync(); }
        catch (Exception ex)
        {
            AppLog.Write("Could not skip to previous media", ex);
            ShowMediaActionError("skip to the previous item", ex);
        }
    }

    private async void NextMediaBtn_Click(object sender, RoutedEventArgs e)
    {
        try { await _mediaService.NextAsync(); }
        catch (Exception ex)
        {
            AppLog.Write("Could not skip to next media", ex);
            ShowMediaActionError("skip to the next item", ex);
        }
    }
}
