using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
        MediaArtistText.ToolTip = info.StatusMessage;
        bool playbackChanged = _mediaIsPlaying != info.IsPlaying;
        bool dominantColorChanged = _currentDominantColor != info.DominantColor;
        bool titleChanged = !string.Equals(MediaTitleText.Text, info.Title, StringComparison.Ordinal);
        bool artistChanged = !string.Equals(MediaArtistText.Text, info.Artist, StringComparison.Ordinal);
        string compactTitle = info.HasSession ? info.Title : string.Empty;
        bool compactTitleChanged = !string.Equals(CompactTitleText.Text, compactTitle, StringComparison.Ordinal);
        bool albumArtChanged = info.AlbumArtIdentity is { } identity
            ? !string.Equals(_currentMediaArtIdentity, identity, StringComparison.Ordinal)
            : !ReferenceEquals(ExpandedAlbumArt.Source, info.AlbumArt);

        _mediaIsPlaying = info.IsPlaying;
        _mediaPosition = info.Position;
        _mediaDuration = info.Duration;
        _mediaUpdated = info.LastUpdated;
        _mediaPlaybackRate = double.IsFinite(info.PlaybackRate) && info.PlaybackRate > 0 ? info.PlaybackRate : 1.0;
        _currentDominantColor = info.DominantColor;
        if (playbackChanged)
            RebuildWaveGeometry();
        UpdateWaveTimerState();

        void ApplyMetadata()
        {
            if (titleChanged)
            {
                MediaTitleText.Text = info.Title;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, UpdateMediaTitleMarquee);
            }
            if (artistChanged)
                MediaArtistText.Text = info.Artist;

            if (playbackChanged)
            {
                PlayIcon.Visibility = info.IsPlaying ? Visibility.Collapsed : Visibility.Visible;
                PauseIcon.Visibility = info.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
            }

            if (albumArtChanged)
            {
                ExpandedAlbumArt.Source = info.AlbumArt;
                CompactAlbumArt.Source = info.AlbumArt;
                _currentMediaArtIdentity = info.AlbumArtIdentity;
            }

            if (albumArtChanged || playbackChanged)
            {
                bool hasAlbumArt = info.AlbumArt is not null;
                CompactAlbumArt.Visibility = hasAlbumArt ? Visibility.Visible : Visibility.Collapsed;
                CompactStatusDot.Visibility = hasAlbumArt ? Visibility.Collapsed : Visibility.Visible;
                if (!hasAlbumArt)
                {
                    CompactStatusDot.Fill = info.IsPlaying
                        ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.AccentHex))
                        : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7A7A7A"));
                }
            }

            if (compactTitleChanged)
            {
                CompactTitleText.Text = compactTitle;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, UpdateCompactTitleMarquee);
            }
        }

        if (titleChanged || artistChanged || albumArtChanged)
            TransitionMediaMetadata(ApplyMetadata);
        else
            ApplyMetadata();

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
        RenderWaveProgress();
    }

    private void TransitionMediaMetadata(Action applyMetadata)
    {
        FrameworkElement[] visuals =
        [
            MediaTitleText,
            MediaArtistText,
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

    private TimeSpan GetInterpolatedPosition()
    {
        if (_mediaDuration <= TimeSpan.Zero) return TimeSpan.Zero;
        if (!_mediaIsPlaying) return _mediaPosition > _mediaDuration ? _mediaDuration : _mediaPosition;

        var elapsed = DateTimeOffset.UtcNow - _mediaUpdated;
        var pos = _mediaPosition + (elapsed > TimeSpan.Zero ? TimeSpan.FromTicks((long)(elapsed.Ticks * _mediaPlaybackRate)) : TimeSpan.Zero);
        return pos > _mediaDuration ? _mediaDuration : pos;
    }

    private void RenderWaveProgress()
    {
        double width = WaveProgressHost.ActualWidth;
        double height = WaveProgressHost.ActualHeight;
        if (width <= 4 || height <= 4) return;
        if (WavePlayedPath.Data is null ||
            WaveTrackPath.Data is null ||
            Math.Abs(_waveGeometryWidth - width) > 0.5 ||
            Math.Abs(_waveGeometryHeight - height) > 0.5)
            RebuildWaveGeometry();

        double midY = height / 2.0;
        var pos = _isWaveSeeking ? _waveSeekPreviewPosition : GetInterpolatedPosition();
        var displayedPosition = pos;
        double ratio = _mediaDuration.TotalSeconds > 0
            ? Math.Clamp(pos.TotalSeconds / _mediaDuration.TotalSeconds, 0.0, 1.0)
            : 0.0;

        string elapsedText = FormatDuration(displayedPosition);
        if (MediaTimeElapsed.Text != elapsedText)
            MediaTimeElapsed.Text = elapsedText;

        string durationText = FormatDuration(_mediaDuration);
        if (MediaTimeDuration.Text != durationText)
            MediaTimeDuration.Text = durationText;

        double playedX = width * ratio;
        _wavePlayedClip.Rect = new Rect(0, 0, Math.Clamp(playedX, 0, width), height);
        _waveTrackClip.Rect = new Rect(Math.Clamp(playedX, 0, width), 0, Math.Max(0, width - playedX), height);

        double thumbSize = _isWaveHovered ? 9 : 7;
        double glowSize = _isWaveHovered ? 20 : 16;
        WaveThumb.Width = thumbSize;
        WaveThumb.Height = thumbSize;
        WaveThumbGlow.Width = glowSize;
        WaveThumbGlow.Height = glowSize;
        WaveThumbGlow.Opacity = _isWaveHovered ? 1 : 0.65;
        Canvas.SetLeft(WaveThumb, -thumbSize / 2);
        Canvas.SetTop(WaveThumb, midY - thumbSize / 2);
        Canvas.SetLeft(WaveThumbGlow, -glowSize / 2);
        Canvas.SetTop(WaveThumbGlow, midY - glowSize / 2);

        _waveThumbTransform.X = playedX;
    }

    private void RebuildWaveGeometry()
    {
        double width = WaveProgressHost.ActualWidth;
        double height = WaveProgressHost.ActualHeight;
        if (width <= 4 || height <= 4) return;

        double midY = height / 2.0;
        var trackGeometry = new StreamGeometry();
        using (var context = trackGeometry.Open())
        {
            context.BeginFigure(new Point(0, midY), false, false);
            context.LineTo(new Point(width, midY), true, false);
        }
        trackGeometry.Freeze();

        double amplitude = _settings.ReduceMotion ? 0 : _mediaIsPlaying ? 2.6 : 1.1;
        var waveGeometry = new StreamGeometry();
        using (var context = waveGeometry.Open())
        {
            context.BeginFigure(new Point(0, midY), false, false);
            double endX = width + WavePeriod;
            for (double x = 2; x < endX; x += 2)
            {
                double y = midY + Math.Sin(x * WaveFrequency) * amplitude;
                context.LineTo(new Point(x, y), true, false);
            }
            context.LineTo(
                new Point(endX, midY + Math.Sin(endX * WaveFrequency) * amplitude),
                true,
                false);
        }
        waveGeometry.Freeze();
        WaveTrackPath.Data = trackGeometry;
        WavePlayedPath.Data = waveGeometry;
        _waveGeometryWidth = width;
        _waveGeometryHeight = height;
    }

    private void StartWavePhaseAnimation()
    {
        if (_wavePhaseAnimationRunning || _settings.ReduceMotion) return;

        double from = _wavePhaseTransform.X;
        var animation = new DoubleAnimation(from, from - WavePeriod, TimeSpan.FromSeconds(2.4))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        _wavePhaseTransform.BeginAnimation(TranslateTransform.XProperty, animation);
        _wavePhaseAnimationRunning = true;
    }

    private void StopWavePhaseAnimation()
    {
        if (!_wavePhaseAnimationRunning) return;

        double currentOffset = _wavePhaseTransform.X;
        _wavePhaseTransform.BeginAnimation(TranslateTransform.XProperty, null);
        _wavePhaseTransform.X = currentOffset;
        _wavePhaseAnimationRunning = false;
    }

    private static string FormatDuration(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}";
    }

    private void WaveProgressHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        RebuildWaveGeometry();
        RenderWaveProgress();
    }

    private void WaveProgressHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_mediaDuration <= TimeSpan.Zero || WaveProgressHost.ActualWidth <= 0) return;
        if (!WaveProgressHost.CaptureMouse()) return;

        _isWaveSeeking = true;
        _isWaveHovered = true;
        _waveSeekPreviewPosition = GetWavePositionAt(e.GetPosition(WaveProgressHost).X);
        ShowWaveSeekPreview(e.GetPosition(WaveProgressHost).X, _waveSeekPreviewPosition);
        RenderWaveProgress();
        e.Handled = true;
    }

    private async void WaveProgressHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isWaveSeeking) return;

        TimeSpan target = _waveSeekPreviewPosition;
        _mediaPosition = target;
        _mediaUpdated = DateTimeOffset.UtcNow;
        _isWaveSeeking = false;
        _isWaveHovered = WaveProgressHost.IsMouseOver;
        WaveProgressHost.ReleaseMouseCapture();
        if (_isWaveHovered)
            ShowWaveSeekPreview(e.GetPosition(WaveProgressHost).X, target);
        else
            WaveSeekPreview.Visibility = Visibility.Collapsed;
        RenderWaveProgress();
        e.Handled = true;
        try
        {
            await _mediaService.SeekAsync(target);
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not seek media playback", ex);
        }
    }

    private void WaveProgressHost_MouseMove(object sender, MouseEventArgs e)
    {
        _isWaveHovered = true;
        if (_mediaDuration > TimeSpan.Zero)
        {
            TimeSpan pointerPosition = GetWavePositionAt(e.GetPosition(WaveProgressHost).X);
            if (_isWaveSeeking)
                _waveSeekPreviewPosition = pointerPosition;
            ShowWaveSeekPreview(e.GetPosition(WaveProgressHost).X, pointerPosition);
        }
        else
        {
            WaveSeekPreview.Visibility = Visibility.Collapsed;
        }

        RenderWaveProgress();
    }

    private void WaveProgressHost_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_isWaveSeeking) return;
        _isWaveHovered = false;
        WaveSeekPreview.Visibility = Visibility.Collapsed;
        RenderWaveProgress();
    }

    private void WaveProgressHost_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_isWaveSeeking) return;
        _isWaveSeeking = false;
        _isWaveHovered = WaveProgressHost.IsMouseOver;
        if (!_isWaveHovered)
            WaveSeekPreview.Visibility = Visibility.Collapsed;
        RenderWaveProgress();
    }

    private void ShowWaveSeekPreview(double x, TimeSpan position)
    {
        WaveSeekPreviewText.Text = FormatDuration(position);
        WaveSeekPreview.Visibility = Visibility.Visible;
        Canvas.SetLeft(
            WaveSeekPreview,
            Math.Clamp(x - WaveSeekPreview.Width / 2, 0, Math.Max(0, WaveProgressHost.ActualWidth - WaveSeekPreview.Width)));
    }

    private TimeSpan GetWavePositionAt(double x)
    {
        if (WaveProgressHost.ActualWidth <= 0) return TimeSpan.Zero;
        double ratio = Math.Clamp(x / WaveProgressHost.ActualWidth, 0.0, 1.0);
        return TimeSpan.FromSeconds(_mediaDuration.TotalSeconds * ratio);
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
        catch (Exception ex) { AppLog.Write("Could not toggle media playback", ex); }
    }

    private async void PrevMediaBtn_Click(object sender, RoutedEventArgs e)
    {
        try { await _mediaService.PreviousAsync(); }
        catch (Exception ex) { AppLog.Write("Could not skip to previous media", ex); }
    }

    private async void NextMediaBtn_Click(object sender, RoutedEventArgs e)
    {
        try { await _mediaService.NextAsync(); }
        catch (Exception ex) { AppLog.Write("Could not skip to next media", ex); }
    }
}
