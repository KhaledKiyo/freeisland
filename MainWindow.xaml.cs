using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FreeIsland.Services;
using Microsoft.Win32;
using DragEventArgs = System.Windows.DragEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace FreeIsland;

public sealed record ShelfFileItem(
    string FileName,
    string FullPath,
    string Subtitle,
    ImageSource? Thumbnail,
    bool IsDirectory,
    bool Exists,
    long SizeBytes,
    bool IsManagedTemp = false)
{
    public string TooltipText => $"{FileName}\n{Subtitle}\n{FullPath}";
}
public sealed record ClipItem(string Preview, string FullText, bool IsPinned = false);

    internal enum OsdIconKind
    {
        Volume,
        VolumeMute,
        Brightness,
        CapsLock,
        NumLock,
        PowerCharging,
        PowerBattery,
        Timer
    }

public partial class MainWindow : Window
{
    private const double CompactHeight = 34;
    private const double MaxExpandedWidth = 468;
    private const double MaxExpandedHeight = 320;
    private const double FullscreenNotchWidth = 76;
    private const double FullscreenNotchHeight = 14;

    private readonly MediaService _mediaService = new();
    private readonly AudioService _audioService = new();
    private readonly BrightnessService _brightnessService = new();
    private readonly ClipboardService _clipboardService = new();
    private readonly FullscreenService _fullscreenService = new();
    private readonly LockKeyService _lockKeyService = new();
    private readonly HotkeyService _hotkeyService = new();
    private readonly SpeedTestService _speedTestService = new();
    private readonly DispatcherTimer _collapseTimer;
    private readonly DispatcherTimer _focusTimer;
    private readonly DispatcherTimer _waveTimer;
    private readonly DispatcherTimer _cavaTimer;
    private readonly DispatcherTimer _osdTimer;
    private readonly DispatcherTimer _badgeTimer;

    private readonly ObservableCollection<ShelfFileItem> _shelfFiles = [];
    private readonly ObservableCollection<ClipItem> _clipHistory = [];
    private readonly ObservableCollection<PinnedAppViewItem> _pinnedApps = [];
    private readonly AppSettings _settings;

    private Point _dragStartPoint;
    private bool _isExpanded;
    private bool _isDraggingOver;
    private bool _isDraggingApp;
    private bool _isDialogOpen;
    private bool _updatingVolumeFromOs;
    private bool _updatingBrightnessFromOs;
    private SettingsWindow? _settingsWindow;
    private bool _equalizerRunning;
    private bool _isFullscreenCompact;
    private bool _hasInitialVolume;
    private bool _lastPowerLineOnline;
    private bool _osdActive;
    private string _osdText = string.Empty;
    private int _currentTabIndex;

    private TimeSpan _focusRemaining = TimeSpan.FromMinutes(25);
    private int _focusPresetMinutes = 25;
    private bool _focusRunning;
    private int _currentVolume = 100;
    private int _currentBrightness = 100;
    private bool _isMuted;

    // Media timeline state
    private TimeSpan _mediaPosition = TimeSpan.Zero;
    private TimeSpan _mediaDuration = TimeSpan.Zero;
    private DateTimeOffset _mediaUpdated = DateTimeOffset.UtcNow;
    private bool _mediaIsPlaying;
    private double _wavePhase;
    private double _cavaPhase;
    private readonly double[] _cavaLevels = new double[12];
    private readonly System.Windows.Controls.Border[] _cavaBars;
    private Color? _currentDominantColor;
    private double _monitorBaseTop;

    public MainWindow()
    {
        InitializeComponent();

        _settings = SettingsService.Load();
        ShelfItemsControl.ItemsSource = _shelfFiles;
        ClipsItemsControl.ItemsSource = _clipHistory;
        AppsItemsControl.ItemsSource = _pinnedApps;

        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        _collapseTimer.Tick += (_, _) =>
        {
            _collapseTimer.Stop();
            if (!IslandBorder.IsMouseOver && !IsInteracting())
            {
                SetExpanded(false);
            }
        };

        _focusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _focusTimer.Tick += FocusTimer_Tick;

        _waveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _waveTimer.Tick += (_, _) =>
        {
            if (_mediaIsPlaying)
                _wavePhase += 0.22;
            RenderWaveProgress();
        };

        _cavaBars =
        [
            CavaBar0, CavaBar1, CavaBar2, CavaBar3, CavaBar4, CavaBar5,
            CavaBar6, CavaBar7, CavaBar8, CavaBar9, CavaBar10, CavaBar11
        ];
        _cavaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _cavaTimer.Tick += (_, _) => UpdateCavaBars();

        _osdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _osdTimer.Tick += (_, _) => HideCompactOsd();

        _badgeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _badgeTimer.Tick += (_, _) =>
        {
            if (!_osdActive && !_focusRunning)
                UpdateCompactBadge();
        };

        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;

        ApplySettings();
        SelectTab(0);
        UpdateTimerUi();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        CenterAtTop();
        WindowHelper.ConfigureNotchWindow(this);

        _mediaService.MediaChanged += OnMediaChanged;
        _audioService.VolumeChanged += OnVolumeChanged;
        _brightnessService.BrightnessChanged += OnBrightnessChanged;
        _clipboardService.TextCopied += OnClipboardTextCopied;
        _fullscreenService.FullscreenChanged += OnFullscreenChanged;
        _lockKeyService.LockKeyChanged += OnLockKeyChanged;
        _hotkeyService.HotkeyPressed += () => SetExpanded(!_isExpanded);
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        _lastPowerLineOnline = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus ==
                               System.Windows.Forms.PowerLineStatus.Online;

        LoadSavedClips();
        LoadNotes();
        LoadPinnedApps();
        LoadShelfItems();
        _audioService.Initialize();
        _brightnessService.Initialize(new WindowInteropHelper(this).Handle);
        _clipboardService.Initialize(this);
        _fullscreenService.Initialize(this);
        _lockKeyService.Initialize();
        _hotkeyService.Initialize(this);
        RefreshSystemControls();
        await _mediaService.InitializeAsync();
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _collapseTimer.Stop();
        _focusTimer.Stop();
        _waveTimer.Stop();
        _cavaTimer.Stop();
        _osdTimer.Stop();
        _badgeTimer.Stop();
        StopEqualizer();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _hotkeyService.Dispose();
        _lockKeyService.Dispose();
        _fullscreenService.Dispose();
        _clipboardService.Dispose();
        _brightnessService.Dispose();
        _mediaService.Dispose();
        _audioService.Dispose();
        DisposeSpeedTest();
    }

    public void CenterAtTop()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        var targetScreen = screens.FirstOrDefault(s =>
            string.Equals(s.DeviceName, _settings.MonitorDeviceName, StringComparison.OrdinalIgnoreCase))
            ?? System.Windows.Forms.Screen.PrimaryScreen
            ?? screens.FirstOrDefault();

        if (targetScreen is not null)
        {
            var bounds = targetScreen.Bounds;
            var source = PresentationSource.FromVisual(this);
            var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var topLeft = transform.Transform(new Point(bounds.Left, bounds.Top));
            var bottomRight = transform.Transform(new Point(bounds.Right, bounds.Bottom));

            _monitorBaseTop = topLeft.Y;
            Left = topLeft.X + (bottomRight.X - topLeft.X - MaxExpandedWidth) / 2.0;
        }
        else
        {
            _monitorBaseTop = 0;
            Left = (SystemParameters.PrimaryScreenWidth - MaxExpandedWidth) / 2.0;
        }

        BeginAnimation(TopProperty, null);
        Top = _monitorBaseTop + (_isFullscreenCompact && !_isExpanded ? 0 : (_settings.FloatingTop ? 6 : 0));
        WindowHelper.EnsureTopMost(this);
    }

    // =========================================================================
    // EXPAND / COLLAPSE ANIMATIONS
    // =========================================================================

    private void IslandBorder_MouseEnter(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        if (_settings.ExpandOnHover)
            SetExpanded(true);
    }

    private bool IsInteracting() =>
        _isDraggingOver
        || _isDraggingApp
        || _isDialogOpen
        || NotesTextBox.IsKeyboardFocusWithin
        || Mouse.Captured is not null;

    private void IslandBorder_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!IsInteracting())
            _collapseTimer.Start();
    }

    private void IslandBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isExpanded && !_settings.ExpandOnHover)
        {
            SetExpanded(true);
        }
    }

    private async void IslandBorder_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isExpanded && e.ChangedButton == MouseButton.Middle)
        {
            e.Handled = true;
            await _mediaService.TogglePlayPauseAsync();
        }
    }

    private void IslandBorder_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_isExpanded || !_settings.ScrollVolume) return;
        e.Handled = true;
        int delta = e.Delta > 0 ? 4 : -4;
        _audioService.SetVolume(Math.Clamp(_currentVolume + delta, 0, 100));
    }

    private void CompactTitle_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateCompactTitleMarquee();
    private void MediaTitle_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateMediaTitleMarquee();

    private void UpdateCompactTitleMarquee() =>
        UpdateMarquee(CompactTitleHost, CompactTitleText, CompactTitleScrollTransform);

    private void UpdateMediaTitleMarquee() =>
        UpdateMarquee(MediaTitleHost, MediaTitleText, MediaTitleScrollTransform);

    private static void UpdateMarquee(FrameworkElement host, System.Windows.Controls.TextBlock text, TranslateTransform transform)
    {
        transform.BeginAnimation(TranslateTransform.XProperty, null);
        transform.X = 0;

        if (string.IsNullOrEmpty(text.Text)) return;

        double hostWidth = host.ActualWidth;
        double textWidth = text.ActualWidth;
        if (hostWidth <= 0 || textWidth <= hostWidth + 2) return;

        double overflow = textWidth - hostWidth + 6;
        double scrollSeconds = Math.Max(1.8, overflow / 28.0);
        const double pauseSeconds = 1.2;

        var t1 = TimeSpan.FromSeconds(pauseSeconds);
        var t2 = t1 + TimeSpan.FromSeconds(scrollSeconds);
        var t3 = t2 + TimeSpan.FromSeconds(pauseSeconds);
        var t4 = t3 + TimeSpan.FromSeconds(scrollSeconds);

        var anim = new DoubleAnimationUsingKeyFrames
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(t1)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(t2)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(t3)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(t4)));

        transform.BeginAnimation(TranslateTransform.XProperty, anim);
    }

    private void ListScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not System.Windows.Controls.ScrollViewer sv) return;
        e.Handled = true;
        double step = -e.Delta * 0.18;
        sv.ScrollToVerticalOffset(Math.Clamp(sv.VerticalOffset + step, 0, sv.ScrollableHeight));
    }

    private void SetExpanded(bool expand)
    {
        if (_isExpanded == expand) return;
        _isExpanded = expand;

        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var sizeDuration = TimeSpan.FromMilliseconds(220);

        var (tabWidth, tabHeight) = GetTabSize(_currentTabIndex);
        double targetWidth = expand
            ? tabWidth
            : (_isFullscreenCompact ? FullscreenNotchWidth : _settings.CompactWidth);
        double targetHeight = expand
            ? tabHeight
            : (_isFullscreenCompact ? FullscreenNotchHeight : CompactHeight);

        AnimateDouble(IslandBorder, WidthProperty, targetWidth, sizeDuration, ease);
        AnimateDouble(IslandBorder, HeightProperty, targetHeight, sizeDuration, ease);

        if (expand)
        {
            IslandBorder.CornerRadius = new CornerRadius(20);
            IslandBorder.BeginAnimation(OpacityProperty, null);
            IslandBorder.Opacity = 1.0;
            if (_isFullscreenCompact)
            {
                AnimateDouble(this, TopProperty, _monitorBaseTop + (_settings.FloatingTop ? 6 : 0), TimeSpan.FromMilliseconds(180), ease);
            }

            FullscreenNotchView.Visibility = Visibility.Collapsed;
            CompactView.Visibility = Visibility.Collapsed;
            ExpandedView.Visibility = Visibility.Visible;
            ExpandedView.Opacity = 0;
            ExpandedSlideTransform.Y = 8;

            var fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180))
            {
                BeginTime = TimeSpan.FromMilliseconds(30),
                EasingFunction = ease
            };
            var slideUp = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200))
            {
                BeginTime = TimeSpan.FromMilliseconds(20),
                EasingFunction = ease
            };
            Timeline.SetDesiredFrameRate(fadeIn, 120);
            Timeline.SetDesiredFrameRate(slideUp, 120);

            ExpandedView.BeginAnimation(OpacityProperty, fadeIn);
            ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, slideUp);

            _waveTimer.Start();
            StopCava();
            RenderWaveProgress();
            if (ToolsPanel.Visibility == Visibility.Visible)
            {
                RefreshSystemControls();
            }
            if (_currentTabIndex == 3 && !_notesPreviewMode)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () => FocusTextInput(NotesTextBox, moveCaretToEnd: true));
            }
        }
        else
        {
            WindowHelper.SetNoActivate(this, true);
            _waveTimer.Stop();
            UpdateCompactAdaptiveLayout();
            ExpandedView.BeginAnimation(OpacityProperty, null);
            ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            ExpandedView.Visibility = Visibility.Collapsed;
            ExpandedView.Opacity = 0;

            if (_isFullscreenCompact)
            {
                IslandBorder.CornerRadius = new CornerRadius(0, 0, 8, 8);
                IslandBorder.BeginAnimation(OpacityProperty, null);
                IslandBorder.Opacity = 1.0;
                AnimateDouble(this, TopProperty, _monitorBaseTop, TimeSpan.FromMilliseconds(180), ease);
                CompactView.Visibility = Visibility.Collapsed;
                FullscreenNotchView.Visibility = Visibility.Visible;
            }
            else
            {
                IslandBorder.CornerRadius = new CornerRadius(17);
                FullscreenNotchView.Visibility = Visibility.Collapsed;
                CompactView.Visibility = Visibility.Visible;
            }
        }
    }

    private static void AnimateDouble(UIElement target, DependencyProperty prop, double to, TimeSpan duration, IEasingFunction ease)
    {
        var anim = new DoubleAnimation(to, duration) { EasingFunction = ease };
        Timeline.SetDesiredFrameRate(anim, 120);
        target.BeginAnimation(prop, anim);
    }

    // =========================================================================
    // TABS
    // =========================================================================

    private static (double Width, double Height) GetTabSize(int index) => index switch
    {
        0 => (420, 176), // Media
        1 => (446, 248), // Shelf
        2 => (424, 300), // Clips
        3 => (432, 275), // Notes
        4 => (446, 217), // Apps
        5 => (420, 182), // System
        6 => (424, 186), // Speed
        _ => (420, 182)
    };

    private void SelectTab(int index)
    {
        _currentTabIndex = index;

        if (_isExpanded)
        {
            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            var (tabWidth, tabHeight) = GetTabSize(index);
            AnimateDouble(IslandBorder, WidthProperty, tabWidth, TimeSpan.FromMilliseconds(200), ease);
            AnimateDouble(IslandBorder, HeightProperty, tabHeight, TimeSpan.FromMilliseconds(200), ease);
        }

        MediaPanel.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShelfPanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        ClipsPanel.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        NotesPanel.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
        AppsPanel.Visibility = index == 4 ? Visibility.Visible : Visibility.Collapsed;
        ToolsPanel.Visibility = index == 5 ? Visibility.Visible : Visibility.Collapsed;
        SpeedPanel.Visibility = index == 6 ? Visibility.Visible : Visibility.Collapsed;

        if (index == 5 && IsLoaded)
        {
            RefreshSystemControls();
        }
        if (index == 3 && _isExpanded && !_notesPreviewMode)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => FocusTextInput(NotesTextBox, moveCaretToEnd: true));
        }
        else if (index != 3 && IsLoaded)
        {
            WindowHelper.SetNoActivate(this, true);
        }

        var activeBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A2A2A"));
        var activeFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F5F5F5"));
        var inactiveBg = Brushes.Transparent;
        var inactiveFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#808080"));

        TabMediaBtn.Background = index == 0 ? activeBg : inactiveBg;
        TabMediaBtn.Foreground = index == 0 ? activeFg : inactiveFg;

        TabShelfBtn.Background = index == 1 ? activeBg : inactiveBg;
        TabShelfBtn.Foreground = index == 1 ? activeFg : inactiveFg;

        TabClipsBtn.Background = index == 2 ? activeBg : inactiveBg;
        TabClipsBtn.Foreground = index == 2 ? activeFg : inactiveFg;

        TabNotesBtn.Background = index == 3 ? activeBg : inactiveBg;
        TabNotesBtn.Foreground = index == 3 ? activeFg : inactiveFg;

        TabAppsBtn.Background = index == 4 ? activeBg : inactiveBg;
        TabAppsBtn.Foreground = index == 4 ? activeFg : inactiveFg;

        TabToolsBtn.Background = index == 5 ? activeBg : inactiveBg;
        TabToolsBtn.Foreground = index == 5 ? activeFg : inactiveFg;

        TabSpeedBtn.Background = index == 6 ? activeBg : inactiveBg;
        TabSpeedBtn.Foreground = index == 6 ? activeFg : inactiveFg;
    }

    private void TabMediaBtn_Click(object sender, RoutedEventArgs e) => SelectTab(0);
    private void TabShelfBtn_Click(object sender, RoutedEventArgs e) => SelectTab(1);
    private void TabClipsBtn_Click(object sender, RoutedEventArgs e) => SelectTab(2);
    private void TabNotesBtn_Click(object sender, RoutedEventArgs e) => SelectTab(3);
    private void TabAppsBtn_Click(object sender, RoutedEventArgs e) => SelectTab(4);
    private void TabToolsBtn_Click(object sender, RoutedEventArgs e) => SelectTab(5);
    private void TabSpeedBtn_Click(object sender, RoutedEventArgs e) => SelectTab(6);
    private void TabSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(false);
        if (_settingsWindow is { IsLoaded: true })
        {
            _settingsWindow.BringToFrontTemporarily();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, ApplySettings, CenterAtTop);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.BringToFrontTemporarily();
    }

    private void PickColorBtn_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(false);
        var picker = new ColorPickerWindow(async picked =>
        {
            if (picked is not { } c) return;

            string hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            _clipboardService.CopyText(hex);
            OnClipboardTextCopied(hex);

            var previousTitle = CompactTitleText.Text;
            var previousDotVis = CompactStatusDot.Visibility;
            var previousArtVis = CompactAlbumArt.Visibility;

            CompactAlbumArt.Visibility = Visibility.Collapsed;
            CompactStatusDot.Visibility = Visibility.Visible;
            CompactStatusDot.Fill = new SolidColorBrush(c);
            CompactTitleText.Text = $"Copied {hex}";

            await Task.Delay(1800);

            if (CompactTitleText.Text == $"Copied {hex}")
            {
                CompactTitleText.Text = previousTitle;
                CompactStatusDot.Visibility = previousDotVis;
                CompactAlbumArt.Visibility = previousArtVis;
            }
        });
        picker.Show();
    }


    // =========================================================================
    // SETTINGS & CUSTOMIZATION
    // =========================================================================

    private void ApplySettings()
    {
        if (!_isFullscreenCompact)
        {
            BeginAnimation(TopProperty, null);
            Top = _monitorBaseTop + (_settings.FloatingTop ? 6 : 0);
            IslandBorder.BeginAnimation(OpacityProperty, null);
            IslandBorder.Opacity = 1.0;
        }
        if (!_isExpanded && !_isFullscreenCompact)
        {
            IslandBorder.BeginAnimation(WidthProperty, null);
            IslandBorder.Width = _settings.CompactWidth;
        }

        _collapseTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_settings.CollapseDelayMs, 120, 1200));

        if (_settings.BadgeTime || _settings.BadgeBattery)
            _badgeTimer.Start();
        else
            _badgeTimer.Stop();

        UpdateFullscreenVisibility();
        UpdateDynamicTheme();
        UpdateCompactBadge();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, UpdateCompactTitleMarquee);
    }

    private void UpdateDynamicTheme()
    {
        bool useDynamic = _settings.DynamicColor && _mediaIsPlaying && _currentDominantColor.HasValue;

        byte surfaceAlpha = (byte)Math.Round(Math.Clamp(_settings.Opacity, 0.75, 1.0) * 255);
        Color baseBg = Color.FromArgb(surfaceAlpha, 0x20, 0x20, 0x20);
        Color baseBorder = Color.FromArgb(surfaceAlpha, 0x32, 0x32, 0x32);
        Color targetBg = baseBg;
        Color targetBorder = baseBorder;
        Color targetAccent = (Color)ColorConverter.ConvertFromString(_settings.AccentHex);

        if (useDynamic && _currentDominantColor is { } dom)
        {
            targetBg = LerpColor(baseBg, dom, 0.22);
            targetBorder = LerpColor(baseBorder, dom, 0.34);
            targetAccent = LerpColor(dom, Colors.White, 0.38);
        }

        var animDuration = TimeSpan.FromMilliseconds(350);

        if (IslandBorder.Background is not SolidColorBrush bgBrush || bgBrush.IsFrozen)
        {
            bgBrush = new SolidColorBrush(targetBg);
            IslandBorder.Background = bgBrush;
        }
        else
        {
            bgBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(targetBg, animDuration));
        }

        if (IslandBorder.BorderBrush is not SolidColorBrush borderBrush || borderBrush.IsFrozen)
        {
            borderBrush = new SolidColorBrush(targetBorder);
            IslandBorder.BorderBrush = borderBrush;
        }
        else
        {
            borderBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(targetBorder, animDuration));
        }

        var accentBrush = new SolidColorBrush(targetAccent);
        WavePlayedPath.Stroke = accentBrush;
        WaveThumb.Fill = accentBrush;
        EqBar1.Background = accentBrush;
        EqBar2.Background = accentBrush;
        EqBar3.Background = accentBrush;
        foreach (var bar in _cavaBars)
        {
            bar.Background = accentBrush;
        }
        PlayPauseBtn.Background = accentBrush;
        SpeedProgressFill.Background = accentBrush;
        UpdateMiniNotchIndicator(targetAccent);
    }

    private void UpdateMiniNotchIndicator(Color? accentOverride = null)
    {
        bool active = _mediaIsPlaying || _focusRunning;
        MiniNotchDot.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (!active) return;

        Color dotColor = accentOverride ?? (Color)ColorConverter.ConvertFromString(_settings.AccentHex);
        if (accentOverride is null && _settings.DynamicColor && _mediaIsPlaying && _currentDominantColor is { } dom)
        {
            dotColor = LerpColor(dom, Colors.White, 0.38);
        }
        MiniNotchDot.Fill = new SolidColorBrush(dotColor);
    }

    private static Color LerpColor(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Clamp(a.R + (b.R - a.R) * t, 0, 255),
        (byte)Math.Clamp(a.G + (b.G - a.G) * t, 0, 255),
        (byte)Math.Clamp(a.B + (b.B - a.B) * t, 0, 255));
}
