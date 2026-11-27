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
        Dispatcher.Invoke(() =>
        {
            _mediaIsPlaying = info.IsPlaying;
            _mediaPosition = info.Position;
            _mediaDuration = info.Duration;
            _mediaUpdated = info.LastUpdated;
            _currentDominantColor = info.DominantColor;

            MediaTitleText.Text = info.Title;
            MediaArtistText.Text = info.Artist;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, UpdateMediaTitleMarquee);

            PlayIcon.Visibility = info.IsPlaying ? Visibility.Collapsed : Visibility.Visible;
            PauseIcon.Visibility = info.IsPlaying ? Visibility.Visible : Visibility.Collapsed;

            ExpandedAlbumArt.Source = info.AlbumArt;
            CompactAlbumArt.Source = info.AlbumArt;

            if (info.AlbumArt is not null)
            {
                CompactAlbumArt.Visibility = Visibility.Visible;
                CompactStatusDot.Visibility = Visibility.Collapsed;
            }
            else
            {
                CompactAlbumArt.Visibility = Visibility.Collapsed;
                CompactStatusDot.Visibility = Visibility.Visible;
                CompactStatusDot.Fill = info.IsPlaying
                    ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.AccentHex))
                    : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7A7A7A"));
            }

            CompactTitleText.Text = info.HasSession ? info.Title : string.Empty;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, UpdateCompactTitleMarquee);

            if (info.IsPlaying)
                StartEqualizer();
            else
                StopEqualizer();

            UpdateDynamicTheme();
            UpdateCompactBadge();
            RenderWaveProgress();
        });
    }

    private TimeSpan GetInterpolatedPosition()
    {
        if (_mediaDuration <= TimeSpan.Zero) return TimeSpan.Zero;
        if (!_mediaIsPlaying) return _mediaPosition > _mediaDuration ? _mediaDuration : _mediaPosition;

        var elapsed = DateTimeOffset.UtcNow - _mediaUpdated;
        var pos = _mediaPosition + (elapsed > TimeSpan.Zero ? elapsed : TimeSpan.Zero);
        return pos > _mediaDuration ? _mediaDuration : pos;
    }

    private void RenderWaveProgress()
    {
        double width = WaveProgressHost.ActualWidth;
        double height = WaveProgressHost.ActualHeight;
        if (width <= 4 || height <= 4) return;

        double midY = height / 2.0;
        var pos = GetInterpolatedPosition();
        double ratio = _mediaDuration.TotalSeconds > 0
            ? Math.Clamp(pos.TotalSeconds / _mediaDuration.TotalSeconds, 0.0, 1.0)
            : 0.0;

        MediaTimeElapsed.Text = FormatDuration(pos);
        MediaTimeDuration.Text = FormatDuration(_mediaDuration);

        double playedX = width * ratio;

        var trackGeo = new StreamGeometry();
        using (var ctx = trackGeo.Open())
        {
            ctx.BeginFigure(new Point(playedX, midY), false, false);
            ctx.LineTo(new Point(width, midY), true, false);
        }
        trackGeo.Freeze();
        WaveTrackPath.Data = trackGeo;

        var waveGeo = new StreamGeometry();
        using (var ctx = waveGeo.Open())
        {
            ctx.BeginFigure(new Point(0, midY), false, false);

            if (playedX > 1)
            {
                double amp = _mediaIsPlaying ? 2.6 : 1.1;
                const double step = 2.0;
                const double freq = 0.24;

                for (double x = step; x <= playedX; x += step)
                {
                    double edgeFade = Math.Min(1.0, Math.Min(x / 8.0, (playedX - x) / 6.0));
                    double y = midY + Math.Sin(x * freq - _wavePhase) * amp * Math.Max(0.15, edgeFade);
                    ctx.LineTo(new Point(x, y), true, false);
                }
                ctx.LineTo(new Point(playedX, midY), true, false);
            }
        }
        waveGeo.Freeze();
        WavePlayedPath.Data = waveGeo;

        Canvas.SetLeft(WaveThumb, Math.Clamp(playedX - 3, 0, width - 6));
        Canvas.SetTop(WaveThumb, midY - 3);
    }

    private static string FormatDuration(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}";
    }

    private void WaveProgressHost_SizeChanged(object sender, SizeChangedEventArgs e) => RenderWaveProgress();

    private async void WaveProgressHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_mediaDuration <= TimeSpan.Zero || WaveProgressHost.ActualWidth <= 0) return;

        double clickX = e.GetPosition(WaveProgressHost).X;
        double ratio = Math.Clamp(clickX / WaveProgressHost.ActualWidth, 0.0, 1.0);
        var target = TimeSpan.FromSeconds(_mediaDuration.TotalSeconds * ratio);

        _mediaPosition = target;
        _mediaUpdated = DateTimeOffset.UtcNow;
        RenderWaveProgress();
        await _mediaService.SeekAsync(target);
    }

    private void StartEqualizer()
    {
        UpdateCompactAdaptiveLayout();
        if (_equalizerRunning) return;
        _equalizerRunning = true;

        AnimateEqBar(EqBar1, 3, 11, 420);
        AnimateEqBar(EqBar2, 4, 12, 310);
        AnimateEqBar(EqBar3, 3, 10, 380);
    }

    private void StopEqualizer()
    {
        _equalizerRunning = false;
        EqBar1.BeginAnimation(HeightProperty, null);
        EqBar2.BeginAnimation(HeightProperty, null);
        EqBar3.BeginAnimation(HeightProperty, null);
        EqualizerPanel.Visibility = Visibility.Collapsed;
        StopCava();
    }

    private void StartCava()
    {
        CavaVisualizerPanel.Visibility = Visibility.Visible;
        if (!_cavaTimer.IsEnabled)
        {
            _cavaTimer.Start();
        }
    }

    private void StopCava()
    {
        if (_cavaTimer.IsEnabled)
        {
            _cavaTimer.Stop();
        }
        CavaVisualizerPanel.Visibility = Visibility.Collapsed;
    }

    private void UpdateCavaBars()
    {
        if (!_mediaIsPlaying || CavaVisualizerPanel.Visibility != Visibility.Visible)
        {
            StopCava();
            return;
        }

        float audioPeak = _audioService.GetAudioPeak();
        double energy = audioPeak > 0.015f
            ? Math.Clamp(Math.Pow(audioPeak, 0.55) * 1.15, 0.25, 1.0)
            : 0.24;

        _cavaPhase += 0.20 + energy * 0.18;

        int count = _cavaBars.Length;
        double half = (count - 1) / 2.0;

        for (int i = 0; i < count; i++)
        {
            double x = (i - half) / half; // -1..+1
            double envelope = 1.0 - 0.36 * (x * x);
            double wave1 = Math.Sin(_cavaPhase + i * 0.65);
            double wave2 = Math.Sin(_cavaPhase * 1.73 - i * 1.15);
            double wave3 = Math.Cos(_cavaPhase * 0.85 + i * 0.42);
            double jitter = (Random.Shared.NextDouble() - 0.5) * 0.34 * energy;

            double raw = (0.44 + 0.28 * wave1 + 0.18 * wave2 + 0.12 * wave3 + jitter)
                         * envelope
                         * (0.36 + 0.72 * energy);
            double target = Math.Clamp(raw, 0.12, 1.0);

            if (target > _cavaLevels[i])
            {
                _cavaLevels[i] += (target - _cavaLevels[i]) * 0.55;
            }
            else
            {
                _cavaLevels[i] = Math.Max(target, _cavaLevels[i] - 0.075);
            }

            _cavaBars[i].Height = 3.0 + _cavaLevels[i] * 17.0;
            _cavaBars[i].Opacity = 0.55 + 0.45 * _cavaLevels[i];
        }
    }

    private static void AnimateEqBar(FrameworkElement bar, double min, double max, int ms)
    {
        var anim = new DoubleAnimation(min, max, TimeSpan.FromMilliseconds(ms))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        bar.BeginAnimation(HeightProperty, anim);
    }

    private async void PlayPauseBtn_Click(object sender, RoutedEventArgs e) =>
        await _mediaService.TogglePlayPauseAsync();

    private async void PrevMediaBtn_Click(object sender, RoutedEventArgs e) =>
        await _mediaService.PreviousAsync();

    private async void NextMediaBtn_Click(object sender, RoutedEventArgs e) =>
        await _mediaService.NextAsync();
}
