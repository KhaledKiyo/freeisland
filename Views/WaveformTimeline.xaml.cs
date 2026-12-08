using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace FreeIsland.Views;

public partial class WaveformTimeline : UserControl
{
    private readonly DispatcherTimer _animationTimer;
    private readonly TranslateTransform _thumbTransform = new();
    private readonly RectangleGeometry _playedClip = new();
    private readonly RectangleGeometry _trackClip = new();
    private bool _isSeeking;
    private bool _isHovered;
    private bool _isPlaying;
    private bool _reduceMotion;
    private bool _animationRequested;
    private TimeSpan _position;
    private TimeSpan _duration;
    private DateTimeOffset _updated = DateTimeOffset.UtcNow;
    private double _playbackRate = 1.0;
    private TimeSpan _seekPreviewPosition;
    private double _geometryWidth;
    private double _geometryHeight;
    private double _phase;

    public WaveformTimeline()
    {
        InitializeComponent();
        WaveTrackClipHost.Clip = _trackClip;
        WavePlayedClipHost.Clip = _playedClip;
        var startOpacityMask = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(0.04, 0.5),
            SpreadMethod = GradientSpreadMethod.Pad
        };
        startOpacityMask.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
        startOpacityMask.GradientStops.Add(new GradientStop(Colors.White, 1));
        startOpacityMask.Freeze();
        WavePlayedPath.OpacityMask = startOpacityMask;
        WaveThumb.RenderTransform = _thumbTransform;

        _animationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _animationTimer.Tick += (_, _) =>
        {
            _phase = (_phase + Math.PI * 2 * _animationTimer.Interval.TotalSeconds / 2.4) % (Math.PI * 2);
            RenderProgress();
        };
        Unloaded += (_, _) => _animationTimer.Stop();
    }

    public event Action<TimeSpan>? SeekRequested;

    public void SetPlaybackState(
        bool isPlaying,
        TimeSpan position,
        TimeSpan duration,
        DateTimeOffset updated,
        double playbackRate,
        bool canSeek)
    {
        _isPlaying = isPlaying;
        _position = position;
        _duration = duration;
        _updated = updated;
        _playbackRate = double.IsFinite(playbackRate) && playbackRate > 0 ? playbackRate : 1.0;
        WaveProgressHost.IsEnabled = canSeek;
        WaveProgressHost.Cursor = canSeek ? Cursors.Hand : Cursors.Arrow;
        Visibility = canSeek ? Visibility.Visible : Visibility.Collapsed;
        RefreshDisplay();
    }

    public void SetAnimationState(bool active, bool reduceMotion)
    {
        _animationRequested = active;
        _reduceMotion = reduceMotion;
        if (_animationRequested && !_reduceMotion && IsLoaded)
            _animationTimer.Start();
        else
            _animationTimer.Stop();
        RefreshDisplay();
    }

    public void ResetAnimation()
    {
        _animationTimer.Stop();
        _phase = 0;
        RebuildWaveGeometry();
        RefreshDisplay();
        if (_animationRequested && !_reduceMotion && IsLoaded)
            _animationTimer.Start();
    }

    public void SetAccentBrush(Brush brush)
    {
        WavePlayedPath.Stroke = brush;
        WaveThumb.Fill = brush;
    }

    public void SetOptimisticPosition(TimeSpan position)
    {
        _position = position;
        _updated = DateTimeOffset.UtcNow;
        RefreshDisplay();
    }

    public TimeSpan GetCurrentPosition() => GetInterpolatedPosition();

    public void RefreshDisplay() => RenderProgress();

    private TimeSpan GetInterpolatedPosition()
    {
        if (_duration <= TimeSpan.Zero) return TimeSpan.Zero;
        if (!_isPlaying) return _position > _duration ? _duration : _position;

        TimeSpan elapsed = DateTimeOffset.UtcNow - _updated;
        TimeSpan position = _position +
                            (elapsed > TimeSpan.Zero
                                ? TimeSpan.FromTicks((long)(elapsed.Ticks * _playbackRate))
                                : TimeSpan.Zero);
        return position > _duration ? _duration : position;
    }

    private void RenderProgress()
    {
        double width = WaveProgressHost.ActualWidth;
        double height = WaveProgressHost.ActualHeight;
        if (width <= 4 || height <= 4) return;

        double midY = height / 2.0;
        TimeSpan position = _isSeeking ? _seekPreviewPosition : GetInterpolatedPosition();
        double ratio = _duration.TotalSeconds > 0
            ? Math.Clamp(position.TotalSeconds / _duration.TotalSeconds, 0.0, 1.0)
            : 0.0;

        string elapsedText = FormatDuration(position);
        if (MediaTimeElapsed.Text != elapsedText)
            MediaTimeElapsed.Text = elapsedText;

        string durationText = FormatDuration(_duration);
        if (MediaTimeDuration.Text != durationText)
            MediaTimeDuration.Text = durationText;
        string accessiblePosition = $"Playback position {elapsedText} of {durationText}";
        if (!string.Equals(AutomationProperties.GetName(WaveProgressHost), accessiblePosition, StringComparison.Ordinal))
            AutomationProperties.SetName(WaveProgressHost, accessiblePosition);

        double playedX = width * ratio;
        double renderLeadSeconds = _isPlaying ? _animationTimer.Interval.TotalSeconds * _playbackRate : 0;
        double renderLeadX = _duration.TotalSeconds > 0
            ? width * renderLeadSeconds / _duration.TotalSeconds
            : 0;
        double waveEndX = Math.Min(width, playedX + renderLeadX);
        RebuildWaveGeometry(waveEndX);
        _playedClip.Rect = new Rect(0, 0, waveEndX, height);
        _trackClip.Rect = new Rect(waveEndX, 0, Math.Max(0, width - waveEndX), height);

        double thumbSize = _isHovered ? 9 : 7;
        WaveThumb.Width = thumbSize;
        WaveThumb.Height = thumbSize;
        Canvas.SetLeft(WaveThumb, -thumbSize / 2);
        Canvas.SetTop(WaveThumb, midY - thumbSize / 2);
        _thumbTransform.X = playedX;
    }

    private void RebuildWaveGeometry(double? renderedEndX = null)
    {
        double width = WaveProgressHost.ActualWidth;
        double height = WaveProgressHost.ActualHeight;
        if (width <= 4 || height <= 4) return;

        double midY = height / 2.0;
        double wavePeriod = width / 8.0;
        double waveFrequency = Math.PI * 2 / wavePeriod;
        double fadeInWidth = wavePeriod;
        double maxAmplitude = _reduceMotion ? 0 : Math.Max(0.6, height * 0.18);
        double phase = _phase;
        double progressPosition = _isSeeking ? _seekPreviewPosition.TotalSeconds : GetInterpolatedPosition().TotalSeconds;
        double progressRatio = _duration.TotalSeconds > 0
            ? Math.Clamp(progressPosition / _duration.TotalSeconds, 0, 1)
            : 0;
        double renderLeadSeconds = _isPlaying ? _animationTimer.Interval.TotalSeconds * _playbackRate : 0;
        double renderLeadX = _duration.TotalSeconds > 0
            ? width * renderLeadSeconds / _duration.TotalSeconds
            : 0;
        double renderEndX = Math.Clamp(renderedEndX ?? Math.Min(width, width * progressRatio + renderLeadX), 0, width);
        double fadeOutWidth = Math.Min(6, wavePeriod / 4.0);
        double fadeOutStartX = Math.Max(0, renderEndX - fadeOutWidth);
        double quarterWaveWidth = wavePeriod / 4.0;
        var waveGeometry = new StreamGeometry();
        using (var context = waveGeometry.Open())
        {
            double GetAmplitude(double x)
            {
                double fadeProgress = Math.Clamp(x / fadeInWidth, 0, 1);
                double fade = fadeProgress * fadeProgress * (3 - 2 * fadeProgress);
                double fadeOutProgress = Math.Clamp((renderEndX - x) / fadeOutWidth, 0, 1);
                double fadeOut = fadeOutProgress * fadeOutProgress * (3 - 2 * fadeOutProgress);
                return maxAmplitude * 0.75 * fade * fadeOut;
            }

            double GetWaveY(double x) => midY + Math.Sin(x * waveFrequency + phase) * GetAmplitude(x);

            double GetWaveSlope(double x)
            {
                double fadeProgress = Math.Clamp(x / fadeInWidth, 0, 1);
                double fadeInDerivative = fadeProgress is > 0 and < 1
                    ? 6 * fadeProgress * (1 - fadeProgress) / fadeInWidth
                    : 0;
                double fadeOutProgress = Math.Clamp((renderEndX - x) / fadeOutWidth, 0, 1);
                double fadeOut = fadeOutProgress * fadeOutProgress * (3 - 2 * fadeOutProgress);
                double fadeOutDerivative = fadeOutProgress is > 0 and < 1
                    ? -6 * fadeOutProgress * (1 - fadeOutProgress) / fadeOutWidth
                    : 0;
                double fadeIn = fadeProgress * fadeProgress * (3 - 2 * fadeProgress);
                double angle = x * waveFrequency + phase;
                double amplitude = maxAmplitude * 0.75 * fadeIn * fadeOut;
                double amplitudeDerivative = maxAmplitude * 0.75 *
                                             (fadeInDerivative * fadeOut + fadeIn * fadeOutDerivative);
                return Math.Cos(angle) * waveFrequency * amplitude +
                       Math.Sin(angle) * amplitudeDerivative;
            }

            double startX = 0;
            context.BeginFigure(new Point(startX, GetWaveY(startX)), false, false);
            for (double x = startX; x < width;)
            {
                double nextX = Math.Min(width, x + quarterWaveWidth);
                if (x < fadeOutStartX && nextX > fadeOutStartX)
                    nextX = fadeOutStartX;
                if (x < renderEndX && nextX > renderEndX)
                    nextX = renderEndX;
                double segmentWidth = nextX - x;
                double startY = GetWaveY(x);
                double endY = GetWaveY(nextX);
                var firstControlPoint = new Point(
                    x + segmentWidth / 3.0,
                    startY + GetWaveSlope(x) * segmentWidth / 3.0);
                var secondControlPoint = new Point(
                    nextX - segmentWidth / 3.0,
                    endY - GetWaveSlope(nextX) * segmentWidth / 3.0);
                context.BezierTo(firstControlPoint, secondControlPoint, new Point(nextX, endY), true, true);
                x = nextX;
            }
        }
        waveGeometry.Freeze();
        WavePlayedPath.Data = waveGeometry;

        if (WaveTrackPath.Data is null ||
            Math.Abs(_geometryWidth - width) > 0.5 ||
            Math.Abs(_geometryHeight - height) > 0.5)
        {
            var trackGeometry = new StreamGeometry();
            using (var context = trackGeometry.Open())
            {
                context.BeginFigure(new Point(0, midY), false, false);
                context.LineTo(new Point(width, midY), true, false);
            }
            trackGeometry.Freeze();
            WaveTrackPath.Data = trackGeometry;
        }

        _geometryWidth = width;
        _geometryHeight = height;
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
        RenderProgress();
    }

    private void WaveProgressHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_duration <= TimeSpan.Zero || WaveProgressHost.ActualWidth <= 0) return;
        if (!WaveProgressHost.CaptureMouse()) return;

        _isSeeking = true;
        _isHovered = true;
        Point pointer = e.GetPosition(WaveProgressHost);
        _seekPreviewPosition = GetPositionAt(pointer.X);
        ShowSeekPreview(pointer.X, _seekPreviewPosition);
        RenderProgress();
        e.Handled = true;
    }

    private void WaveProgressHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSeeking) return;

        TimeSpan target = _seekPreviewPosition;
        _isSeeking = false;
        _isHovered = WaveProgressHost.IsMouseOver;
        WaveProgressHost.ReleaseMouseCapture();
        if (_isHovered)
            ShowSeekPreview(e.GetPosition(WaveProgressHost).X, target);
        else
            WaveSeekPreview.Visibility = Visibility.Collapsed;
        e.Handled = true;
        SeekRequested?.Invoke(target);
        RenderProgress();
    }

    private void WaveProgressHost_MouseMove(object sender, MouseEventArgs e)
    {
        _isHovered = true;
        if (_duration > TimeSpan.Zero)
        {
            Point pointer = e.GetPosition(WaveProgressHost);
            TimeSpan pointerPosition = GetPositionAt(pointer.X);
            if (_isSeeking)
                _seekPreviewPosition = pointerPosition;
            ShowSeekPreview(pointer.X, pointerPosition);
        }
        else
        {
            WaveSeekPreview.Visibility = Visibility.Collapsed;
        }

        RenderProgress();
    }

    private void WaveProgressHost_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_isSeeking) return;
        _isHovered = false;
        WaveSeekPreview.Visibility = Visibility.Collapsed;
        RenderProgress();
    }

    private void WaveProgressHost_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_isSeeking) return;
        _isSeeking = false;
        _isHovered = WaveProgressHost.IsMouseOver;
        if (!_isHovered)
            WaveSeekPreview.Visibility = Visibility.Collapsed;
        RenderProgress();
    }

    private void ShowSeekPreview(double x, TimeSpan position)
    {
        WaveSeekPreviewText.Text = FormatDuration(position);
        WaveSeekPreview.Visibility = Visibility.Visible;
        Canvas.SetLeft(
            WaveSeekPreview,
            Math.Clamp(x - WaveSeekPreview.Width / 2, 0, Math.Max(0, WaveProgressHost.ActualWidth - WaveSeekPreview.Width)));
    }

    private TimeSpan GetPositionAt(double x)
    {
        if (WaveProgressHost.ActualWidth <= 0) return TimeSpan.Zero;
        double ratio = Math.Clamp(x / WaveProgressHost.ActualWidth, 0.0, 1.0);
        return TimeSpan.FromSeconds(_duration.TotalSeconds * ratio);
    }
}
