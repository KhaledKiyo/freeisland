using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FreeIsland.Services;
using FreeIsland.Views;
using Microsoft.Win32;
using DragEventArgs = System.Windows.DragEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace FreeIsland;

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
    private const int WmDpiChanged = 0x02E0;
    private const int WmDeviceChange = 0x0219;

    private readonly IApplicationServices _services;
    private readonly IMediaSessionService _mediaService;
    private readonly IAudioController _audioService;
    private readonly IBrightnessController _brightnessService;
    private readonly IClipboardMonitor _clipboardService;
    private readonly IFullscreenMonitor _fullscreenService;
    private readonly ILockKeyMonitor _lockKeyService;
    private readonly IGlobalHotkey _hotkeyService;
    private readonly ISpeedTestRunner _speedTestService;
    private readonly DispatcherTimer _collapseTimer;
    private readonly DispatcherTimer _hoverExpandTimer;
    private readonly DispatcherTimer _focusTimer;
    private readonly DispatcherTimer _focusCompletionDisplayTimer;
    private readonly DispatcherTimer _equalizerTimer;
    private readonly DispatcherTimer _systemStatusTimer;
    private readonly DispatcherTimer _osdTimer;
    private readonly DispatcherTimer _badgeTimer;
    private readonly DispatcherTimer _notesSaveTimer;
    private readonly DispatcherTimer _clipRetentionTimer;
    private readonly DispatcherTimer _audioDeviceRefreshTimer;

    private readonly ClipsViewModel _clipsViewModel = new();
    private readonly NotesViewModel _notesViewModel;
    private ObservableCollection<ClipItem> _clipHistory => _clipsViewModel.Items;
    private readonly ObservableCollection<PinnedAppViewItem> _pinnedApps = [];
    private readonly System.Windows.Controls.Button[] _tabButtons;
    private readonly FrameworkElement[] _tabPanels;
    private readonly TranslateTransform[] _tabSlideTransforms;
    private readonly TranslateTransform _compactBadgeTransform;
    private readonly object _mediaUpdateLock = new();
    private readonly AppSettings _settings;

    private Grid MediaPanel => MediaPlayerView.MediaPanel;
    private FrameworkElement ToolsPanel => SystemPanel;
    private System.Windows.Controls.ComboBox AudioOutputCombo => SystemPanel.AudioOutputCombo;
    private System.Windows.Controls.TextBlock NetworkStatusText => SystemPanel.NetworkStatusText;
    private System.Windows.Controls.TextBlock AudioOutputStatusText => SystemPanel.AudioOutputStatusText;
    private System.Windows.Controls.Button MuteBtn => SystemPanel.MuteBtn;
    private System.Windows.Controls.Slider VolumeSlider => SystemPanel.VolumeSlider;
    private System.Windows.Controls.TextBlock VolumePercentText => SystemPanel.VolumePercentText;
    private System.Windows.Shapes.Path VolumeOnIcon => SystemPanel.VolumeOnIcon;
    private System.Windows.Shapes.Path VolumeMuteIcon => SystemPanel.VolumeMuteIcon;
    private System.Windows.Controls.Slider BrightnessSlider => SystemPanel.BrightnessSlider;
    private System.Windows.Controls.TextBlock BrightnessUnavailableText => SystemPanel.BrightnessUnavailableText;
    private System.Windows.Controls.TextBlock BrightnessPercentText => SystemPanel.BrightnessPercentText;
    private System.Windows.Controls.TextBlock BrightnessStatusText => SystemPanel.BrightnessStatusText;
    private System.Windows.Controls.TextBlock BatteryStatusText => SystemPanel.BatteryStatusText;
    private System.Windows.Controls.Button TimerOptionsBtn => SystemPanel.TimerOptionsBtn;
    private System.Windows.Controls.Button TimerStartPauseBtn => SystemPanel.TimerStartPauseBtn;
    private System.Windows.Controls.Primitives.Popup TimerOptionsPopup => SystemPanel.TimerOptionsPopup;
    private System.Windows.Controls.Primitives.Popup CustomTimerPopup => SystemPanel.CustomTimerPopup;
    private System.Windows.Controls.TextBlock CustomTimerErrorText => SystemPanel.CustomTimerErrorText;
    private System.Windows.Controls.TextBlock SystemActionStatusText => SystemPanel.SystemActionStatusText;
    private System.Windows.Controls.Image ExpandedAlbumArt => MediaPlayerView.AlbumArtImage;
    private Grid MediaTitleHost => MediaPlayerView.TitleHost;
    private System.Windows.Controls.TextBlock MediaTitleText => MediaPlayerView.TitleText;
    private System.Windows.Controls.TextBlock MediaArtistText => MediaPlayerView.ArtistText;
    private System.Windows.Controls.TextBlock MediaContextText => MediaPlayerView.ContextText;
    private TranslateTransform MediaTitleScrollTransform => MediaPlayerView.TitleScrollTransform;
    private System.Windows.Controls.Button PrevMediaBtn => MediaPlayerView.PreviousButton;
    private System.Windows.Controls.Button PlayPauseBtn => MediaPlayerView.PlayPauseButton;
    private System.Windows.Controls.Button NextMediaBtn => MediaPlayerView.NextButton;
    private System.Windows.Shapes.Path PlayIcon => MediaPlayerView.PlayPath;
    private System.Windows.Shapes.Path PauseIcon => MediaPlayerView.PausePath;
    private WaveformTimeline WaveTimeline => MediaPlayerView.Timeline;

    private IslandPresentationState _islandPresentation;
    private bool _isExpanded => _islandPresentation.IsExpanded;
    private bool _isFullscreenCompact => _islandPresentation.IsFullscreenCompact;
    private bool _osdActive => _islandPresentation.IsOsdActive;

    private bool TransitionPresentation(Func<IslandPresentationState, IslandPresentationState> transition)
    {
        var next = transition(_islandPresentation);
        if (next == _islandPresentation) return false;
        _islandPresentation = next;
        return true;
    }
    private bool _isDraggingOver;
    private bool _isDraggingApp;
    private bool _isDialogOpen;
    private bool _updatingVolumeFromOs;
    private bool _updatingBrightnessFromOs;
    private bool _updatingAudioOutputSelection;
    private SettingsWindow? _settingsWindow;
    private int _expandedTransitionVersion;
    private int _islandSizeTransitionVersion;
    private int _compactSurfaceTransitionVersion;
    private int _tabTransitionVersion;
    private int _tabSelectionTransitionVersion;
    private int _mediaTransitionVersion;
    private int _compactBadgeTransitionVersion;
    private bool _hasInitialVolume;
    private bool _clipboardInitialized;
    private HwndSource? _windowHwndSource;
    private bool _lastPowerLineOnline;
    private MediaInfo? _pendingMediaInfo;
    private MediaInfo? _latestMediaInfo;
    private bool _mediaUpdateScheduled;
    private string _osdText = string.Empty;
    private TabId _currentTab = TabId.Media;

    private TimeSpan _focusRemaining = TimeSpan.FromMinutes(25);
    private DateTimeOffset _focusDeadlineUtc;
    private TimeSpan _focusPresetDuration = TimeSpan.FromMinutes(25);
    private bool _focusRunning;
    private bool _timerCompletionVisible;
    private SoundPlayer? _timerCompletionPlayer;
    private int _systemStatusRefreshVersion;
    private int _currentVolume = 100;
    private int _currentBrightness = 100;
    private bool _isMuted;
    private IntPtr _previousForegroundWindow;
    private Task _pendingClipSave = Task.CompletedTask;
    private bool _closeAfterClipSave;
    private bool _closeAfterNotesSave;

    // Media timeline state
    private DateTimeOffset _mediaUpdated = DateTimeOffset.UtcNow;
    private bool _mediaIsPlaying;
    private double _equalizerPhase;
    private readonly double[] _equalizerLevels = new double[12];
    private readonly System.Windows.Controls.Border[] _equalizerBars;
    private Color? _currentDominantColor;
    private double _monitorBaseTop;

    public MainWindow(IApplicationServices services)
    {
        _services = services;
        _mediaService = services.Media;
        _audioService = services.Audio;
        _brightnessService = services.Brightness;
        _clipboardService = services.Clipboard;
        _fullscreenService = services.Fullscreen;
        _lockKeyService = services.LockKeys;
        _hotkeyService = services.Hotkey;
        _speedTestService = services.SpeedTest;
        _notesViewModel = new NotesViewModel(services.Notes);
        InitializeComponent();
        SystemPanel.AudioOutputChanged += AudioOutputCombo_SelectionChanged;
        SystemPanel.VolumeChanged += VolumeSlider_ValueChanged;
        SystemPanel.BrightnessChanged += BrightnessSlider_ValueChanged;
        SystemPanel.MuteRequested += MuteBtn_Click;
        SystemPanel.SnipRequested += SnipBtn_Click;
        SystemPanel.TimerOptionsRequested += TimerOptionsBtn_Click;
        SystemPanel.TimerToggleRequested += TimerStartPauseBtn_Click;
        SystemPanel.TimerPresetRequested += TimerPresetBtn_Click;
        SystemPanel.CustomTimerRequested += CustomTimerOptionBtn_Click;
        SystemPanel.CustomTimerStartRequested += CustomTimerStartBtn_Click;
        ShelfPanel.Configure(_services.Shelf, ExtractAppIcon, ExtractDirectoryIcon);
        ShelfPanel.ItemCountChanged += count =>
            TabShelfBtn.Content = count > 0 ? $"Shelf ({count})" : "Shelf";
        MediaPlayerView.PreviousRequested += PrevMediaBtn_Click;
        MediaPlayerView.PlayPauseRequested += PlayPauseBtn_Click;
        MediaPlayerView.NextRequested += NextMediaBtn_Click;
        WaveTimeline.SeekRequested += target => _ = SeekMediaAsync(target);

        _tabButtons = [TabMediaBtn, TabShelfBtn, TabClipsBtn, TabNotesBtn, TabAppsBtn, TabToolsBtn, TabSpeedBtn];
        _tabPanels = [MediaPanel, ShelfPanel, ClipsPanel, NotesPanel, AppsPanel, SystemPanel, SpeedPanel];
        _tabSlideTransforms = new TranslateTransform[_tabPanels.Length];
        for (int i = 0; i < _tabPanels.Length; i++)
        {
            _tabSlideTransforms[i] = new TranslateTransform();
            _tabPanels[i].RenderTransform = _tabSlideTransforms[i];
        }
        _compactBadgeTransform = new TranslateTransform(0, 0);
        CompactBadgeText.RenderTransform = _compactBadgeTransform;
        _settings = SettingsService.Load();
        ClipsPanel.DataContext = _clipsViewModel;
        NotesPanel.DataContext = _notesViewModel;
        ClipsPanel.ItemSelected += ClipItem_MouseLeftButtonDown;
        ClipsPanel.CopyRequested += CopyClipItem_Click;
        ClipsPanel.PinRequested += PinClipItem_Click;
        ClipsPanel.RemoveRequested += RemoveClipItem_Click;
        ClipsPanel.ClearUnpinnedRequested += ClearClipsBtn_Click;
        ClipsPanel.ClearAllRequested += ClearAllClips_Click;
        ClipsPanel.ClearSearchRequested += ClearClipsSearchBtn_Click;
        ClipsPanel.SearchFocusRequested += ClipsSearchBox_PreviewMouseLeftButtonDown;
        ClipsPanel.SearchLostFocus += ClipsSearchBox_LostFocus;
        ClipsPanel.SearchTextChanged += ClipsSearchBox_TextChanged;
        ClipsPanel.ListPreviewMouseWheel += ListScrollViewer_PreviewMouseWheel;
        NotesPanel.PrefixFormatRequested += NotesPrefixFormat_Click;
        NotesPanel.WrapFormatRequested += NotesWrapFormat_Click;
        NotesPanel.EditModeRequested += NotesEditModeBtn_Click;
        NotesPanel.PreviewModeRequested += NotesPreviewModeBtn_Click;
        NotesPanel.CopyRequested += CopyNotesBtn_Click;
        NotesPanel.ClearRequested += ClearNotesBtn_Click;
        NotesPanel.ZoomInRequested += NotesZoomInBtn_Click;
        NotesPanel.ZoomOutRequested += NotesZoomOutBtn_Click;
        NotesPanel.EditorFocusRequested += NotesTextBox_PreviewMouseLeftButtonDown;
        NotesPanel.EditorKeyDown += NotesTextBox_PreviewKeyDown;
        NotesPanel.EditorLostFocus += NotesTextBox_LostFocus;
        NotesPanel.EditorTextChanged += NotesTextBox_TextChanged;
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

        _hoverExpandTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _hoverExpandTimer.Tick += (_, _) =>
        {
            _hoverExpandTimer.Stop();
            if (IslandBorder.IsMouseOver && _settings.ExpandOnHover)
                SetExpanded(true);
        };

        _focusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _focusTimer.Tick += FocusTimer_Tick;
        _focusCompletionDisplayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _focusCompletionDisplayTimer.Tick += (_, _) =>
        {
            _focusCompletionDisplayTimer.Stop();
            _timerCompletionVisible = false;
            UpdateTimerUi();
        };

        _systemStatusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _systemStatusTimer.Tick += (_, _) =>
        {
            if (_isExpanded && _currentTab == TabId.System)
                RefreshSystemStatus();
        };

        _notesSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _notesSaveTimer.Tick += (_, _) => SavePendingNotesBackground();

        _clipRetentionTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        _clipRetentionTimer.Tick += (_, _) => ExpireOldClips();

        _audioDeviceRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _audioDeviceRefreshTimer.Tick += (_, _) =>
        {
            _audioDeviceRefreshTimer.Stop();
            _audioService.Initialize();
            RefreshAudioOutputDevices();
        };

        _equalizerBars =
        [
            EqBar1, EqBar2, EqBar3, EqBar4, EqBar5, EqBar6,
            EqBar7, EqBar8, EqBar9, EqBar10, EqBar11, EqBar12
        ];
        _equalizerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _equalizerTimer.Tick += (_, _) => UpdateEqualizerBars();

        _osdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _osdTimer.Tick += (_, _) => HideCompactOsd();

        _badgeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _badgeTimer.Tick += (_, _) =>
        {
            if (!_osdActive && !_focusRunning)
                UpdateCompactBadge();
        };

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
        Deactivated += MainWindow_Deactivated;

        ApplySettings();
        SelectTab(TabId.Media);
        UpdateTimerUi();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        CenterAtTop();
        WindowHelper.ConfigureNotchWindow(this);

        _mediaService.MediaChanged += OnMediaChanged;
        _audioService.VolumeChanged += OnVolumeChanged;
        _brightnessService.BrightnessChanged += OnBrightnessChanged;
        _brightnessService.OperationFailed += OnBrightnessOperationFailed;
        _clipboardService.TextCopied += OnClipboardTextCopied;
        _fullscreenService.DisplayStateChanged += OnDisplayStateChanged;
        _lockKeyService.LockKeyChanged += OnLockKeyChanged;
        _hotkeyService.HotkeyPressed += ToggleFromHotkey;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        _windowHwndSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _windowHwndSource?.AddHook(MainWindowWindowProc);

        _lastPowerLineOnline = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus ==
                               System.Windows.Forms.PowerLineStatus.Online;

        LoadSavedClips();
        LoadNotes();
        await LoadPinnedAppsAsync();
        await ShelfPanel.LoadAsync();
        _audioService.Initialize();
        RefreshAudioOutputDevices();
        RefreshSystemStatus();
        _systemStatusTimer.Start();
        _brightnessService.Initialize(new WindowInteropHelper(this).Handle);
        if (SettingsService.LastLoadWarning is { } settingsWarning)
        {
            MessageBox.Show(this, settingsWarning, "FreeIsland settings", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        _clipboardService.Initialize(this);
        _clipboardInitialized = true;
        ApplyClipboardCaptureSetting();
        _fullscreenService.Initialize(this);
        _lockKeyService.Initialize();
        _hotkeyService.Initialize(this, _settings.HotkeyKey);
        _settingsWindow?.SetHotkeyWarning(_hotkeyService.RegistrationError);
        await _mediaService.InitializeAsync();
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _collapseTimer.Stop();
        _hoverExpandTimer.Stop();
        _focusTimer.Stop();
        _focusCompletionDisplayTimer.Stop();
        _systemStatusTimer.Stop();
        _osdTimer.Stop();
        _badgeTimer.Stop();
        _clipRetentionTimer.Stop();
        _audioDeviceRefreshTimer.Stop();
        SavePendingNotes();
        StopEqualizer();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _windowHwndSource?.RemoveHook(MainWindowWindowProc);
        _windowHwndSource = null;
        _timerCompletionPlayer?.Dispose();
        _timerCompletionPlayer = null;
        DisposeSpeedTest();
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!_pendingClipSave.IsCompleted)
        {
            e.Cancel = true;
            if (!_closeAfterClipSave)
            {
                _closeAfterClipSave = true;
                _ = _pendingClipSave.ContinueWith(_ => Dispatcher.BeginInvoke(() =>
                {
                    _closeAfterClipSave = false;
                    Close();
                }));
            }
            return;
        }

        if (_notesSaveInProgress)
        {
            e.Cancel = true;
            _closeAfterNotesSave = true;
            return;
        }

        if (SavePendingNotes()) return;

        var result = MessageBox.Show(
            this,
            "Your latest note changes could not be saved. Close FreeIsland anyway?",
            "FreeIsland",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        e.Cancel = result != MessageBoxResult.Yes;
    }

    private IntPtr MainWindowWindowProc(
        IntPtr hwnd,
        int msg,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (msg == WmDeviceChange)
        {
            _audioDeviceRefreshTimer.Stop();
            _audioDeviceRefreshTimer.Start();
        }

        if (msg == WmDpiChanged)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (!IsLoaded) return;
                CenterAtTop();
                _brightnessService.Refresh(new WindowInteropHelper(this).Handle);
                _brightnessService.SetPollingEnabled(_isExpanded && _currentTab == TabId.System);
                RefreshSystemControls();
                UpdateFullscreenVisibility();
            });
        }

        return IntPtr.Zero;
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
            var workArea = targetScreen.WorkingArea;
            var transform = GetTargetMonitorTransform(targetScreen);
            var topLeft = transform.Transform(new Point(bounds.Left, workArea.Top));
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

    private static Matrix GetTargetMonitorTransform(System.Windows.Forms.Screen screen)
    {
        try
        {
            var bounds = screen.Bounds;
            var monitorPoint = new MonitorNativePoint { X = bounds.Left + bounds.Width / 2, Y = bounds.Top + 1 };
            IntPtr monitor = MonitorFromPoint(monitorPoint, 2);
            int result = GetDpiForMonitor(monitor, 0, out uint dpiX, out uint dpiY);
            if (result == 0 && dpiX > 0 && dpiY > 0)
                return new Matrix(96.0 / dpiX, 0, 0, 96.0 / dpiY, 0, 0);
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }

        return Matrix.Identity;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorNativePoint { public int X; public int Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(MonitorNativePoint point, uint flags);

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    // =========================================================================
    // EXPAND / COLLAPSE ANIMATIONS
    // =========================================================================

    private void IslandBorder_MouseEnter(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        if (_settings.ExpandOnHover)
        {
            _hoverExpandTimer.Stop();
            _hoverExpandTimer.Start();
        }
    }

    private void MainWindow_Deactivated(object? sender, EventArgs e)
    {
        WindowHelper.SetNoActivate(this, true);
        if (!_isDialogOpen && !_isDraggingOver && !_isDraggingApp)
        {
            _collapseTimer.Stop();
            _collapseTimer.Start();
        }
    }

    private bool IsInteracting() =>
        _isDraggingOver
        || _isDraggingApp
        || _isDialogOpen
        || _appsIsAdding
        || NotesTextBox.IsKeyboardFocusWithin
        || ClipsSearchBox.IsKeyboardFocusWithin
        || CustomTimerPopup.IsOpen
        || Mouse.Captured is not null;

    private void IslandBorder_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoverExpandTimer.Stop();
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
            try
            {
                await _mediaService.TogglePlayPauseAsync();
            }
            catch (Exception ex)
            {
                AppLog.Write("Could not toggle media playback from the island", ex);
            }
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
        UpdateMarquee(
            CompactTitleHost,
            CompactTitleText,
            CompactTitleScrollTransform,
            _settings.ReduceMotion || _isExpanded ||
            CompactView.Visibility != Visibility.Visible ||
            CompactTitleHost.Visibility != Visibility.Visible);

    private void UpdateMediaTitleMarquee() =>
        UpdateMarquee(
            MediaTitleHost,
            MediaTitleText,
            MediaTitleScrollTransform,
            _settings.ReduceMotion || !_isExpanded ||
            _currentTab != TabId.Media ||
            MediaPanel.Visibility != Visibility.Visible);

    private static void UpdateMarquee(
        FrameworkElement host,
        System.Windows.Controls.TextBlock text,
        TranslateTransform transform,
        bool reduceMotion)
    {
        transform.BeginAnimation(TranslateTransform.XProperty, null);
        transform.X = 0;

        if (reduceMotion || string.IsNullOrEmpty(text.Text)) return;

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

    private void UpdateWaveTimerState()
    {
        bool animateWave = _isExpanded && _currentTab == TabId.Media && _mediaIsPlaying;
        WaveTimeline.SetAnimationState(animateWave, _settings.ReduceMotion);
    }

    private void SetExpanded(bool expand)
    {
        if (_islandPresentation.IsExpanded == expand) return;
        int transitionVersion = ++_expandedTransitionVersion;
        bool expandedViewWasVisible = ExpandedView.Visibility == Visibility.Visible;
        double expandedViewOpacity = ExpandedView.Opacity;
        double expandedViewOffset = ExpandedSlideTransform.Y;
        TransitionPresentation(state => expand ? state.Expand() : state.Collapse());

        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var sizeDuration = TimeSpan.FromMilliseconds(220);

        var (tabWidth, tabHeight) = GetTabSize(_currentTab);
        bool collapseToNotch = _isFullscreenCompact && !_osdActive;
        double targetWidth = expand
            ? tabWidth
            : (collapseToNotch ? FullscreenNotchWidth : _settings.CompactWidth);
        double targetHeight = expand
            ? tabHeight
            : (collapseToNotch ? FullscreenNotchHeight : CompactHeight);

        if (expand)
        {
            AnimateIslandSize(targetWidth, targetHeight, sizeDuration, ease);
            ExpandedView.BeginAnimation(OpacityProperty, null);
            ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            ExpandedView.Opacity = expandedViewWasVisible ? expandedViewOpacity : 0;
            ExpandedSlideTransform.Y = expandedViewWasVisible ? expandedViewOffset : 8;
            IslandBorder.CornerRadius = new CornerRadius(20);
            IslandBorder.BeginAnimation(OpacityProperty, null);
            IslandBorder.Opacity = 1.0;
            if (_isFullscreenCompact)
            {
                // Keep the expanded surface under a pointer at the screen edge; moving it down
                // for the floating-top preference makes hover expansion immediately collapse.
                AnimateDouble(this, TopProperty, _monitorBaseTop, TimeSpan.FromMilliseconds(180), ease);
            }

            FullscreenNotchView.Visibility = Visibility.Collapsed;
            CompactView.Visibility = Visibility.Collapsed;
            CompactView.BeginAnimation(OpacityProperty, null);
            CompactView.Opacity = 1;
            UpdateTabPanelVisibility(_currentTab, _currentTab);
            ExpandedView.Visibility = Visibility.Visible;
            CompactTitleScrollTransform.BeginAnimation(TranslateTransform.XProperty, null);
            CompactTitleScrollTransform.X = 0;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, UpdateMediaTitleMarquee);
            StopEqualizer();

            if (_settings.ReduceMotion)
            {
                ExpandedView.Opacity = 1;
                ExpandedSlideTransform.Y = 0;
            }
            else
            {
                var fadeIn = new DoubleAnimation(ExpandedView.Opacity, 1.0, TimeSpan.FromMilliseconds(180))
                {
                    BeginTime = TimeSpan.FromMilliseconds(30),
                    EasingFunction = ease
                };
                var slideUp = new DoubleAnimation(ExpandedSlideTransform.Y, 0, TimeSpan.FromMilliseconds(200))
                {
                    BeginTime = TimeSpan.FromMilliseconds(20),
                    EasingFunction = ease
                };
                ExpandedView.BeginAnimation(OpacityProperty, fadeIn);
                ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, slideUp);
            }

            UpdateWaveTimerState();
            WaveTimeline.RefreshDisplay();
            if (ToolsPanel.Visibility == Visibility.Visible)
            {
                RefreshSystemControls();
            }
            _brightnessService.SetPollingEnabled(_currentTab == TabId.System);
        }
        else
        {
            if (_previousForegroundWindow != IntPtr.Zero)
            {
                WindowHelper.RestoreForegroundWindow(_previousForegroundWindow);
                _previousForegroundWindow = IntPtr.Zero;
            }
            WindowHelper.SetNoActivate(this, true);
            _brightnessService.SetPollingEnabled(false);
            WaveTimeline.SetAnimationState(false, _settings.ReduceMotion);
            UpdateCompactAdaptiveLayout();

            void BeginCollapseResize()
            {
                if (transitionVersion != _expandedTransitionVersion || _isExpanded) return;

                if (collapseToNotch)
                    AnimateDouble(this, TopProperty, _monitorBaseTop, TimeSpan.FromMilliseconds(180), ease);

                AnimateIslandSize(
                    targetWidth,
                    targetHeight,
                    sizeDuration,
                    ease,
                    () => CompleteCollapseTransition(transitionVersion, collapseToNotch));
            }

            if (collapseToNotch)
            {
                IslandBorder.CornerRadius = new CornerRadius(17);
                IslandBorder.BeginAnimation(OpacityProperty, null);
                IslandBorder.Opacity = 1.0;
                CompactView.Visibility = Visibility.Collapsed;
                FullscreenNotchView.Visibility = _settings.ReduceMotion ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                IslandBorder.CornerRadius = new CornerRadius(17);
                FullscreenNotchView.Visibility = Visibility.Collapsed;
                CompactView.Visibility = _settings.ReduceMotion ? Visibility.Visible : Visibility.Collapsed;
            }
            MediaTitleScrollTransform.BeginAnimation(TranslateTransform.XProperty, null);
            MediaTitleScrollTransform.X = 0;

            if (_settings.ReduceMotion)
            {
                ExpandedView.BeginAnimation(OpacityProperty, null);
                ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
                ExpandedView.Opacity = 0;
                ExpandedSlideTransform.Y = 8;
                ExpandedView.Visibility = Visibility.Collapsed;
                BeginCollapseResize();
            }
            else
            {
                var fadeOut = new DoubleAnimation(expandedViewOpacity, 0, TimeSpan.FromMilliseconds(100))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                fadeOut.Completed += (_, _) =>
                {
                    if (transitionVersion != _expandedTransitionVersion || _isExpanded) return;

                    ExpandedView.BeginAnimation(OpacityProperty, null);
                    ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
                    ExpandedView.Opacity = 0;
                    ExpandedSlideTransform.Y = 8;
                    ExpandedView.Visibility = Visibility.Collapsed;
                    BeginCollapseResize();
                };
                var slideDown = new DoubleAnimation(expandedViewOffset, 8, TimeSpan.FromMilliseconds(100))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                ExpandedView.BeginAnimation(OpacityProperty, fadeOut);
                ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, slideDown);
            }
        }
    }

    private void CompleteCollapseTransition(int transitionVersion, bool collapseToNotch)
    {
        if (transitionVersion != _expandedTransitionVersion || _isExpanded) return;

        if (collapseToNotch)
            IslandBorder.CornerRadius = new CornerRadius(0, 0, 8, 8);
        FullscreenNotchView.Visibility = collapseToNotch ? Visibility.Visible : Visibility.Collapsed;
        if (collapseToNotch)
            CompactView.Visibility = Visibility.Collapsed;
        else
            RevealCompactView();
        if (!collapseToNotch)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, UpdateCompactTitleMarquee);
            if (_mediaIsPlaying)
                StartEqualizer();
        }
    }

    private void RevealCompactView()
    {
        CompactView.BeginAnimation(OpacityProperty, null);
        CompactView.Visibility = Visibility.Visible;
        if (_settings.ReduceMotion)
        {
            CompactView.Opacity = 1;
            return;
        }

        CompactView.Opacity = 0;
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(80))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        fadeIn.Completed += (_, _) =>
        {
            CompactView.BeginAnimation(OpacityProperty, null);
            CompactView.Opacity = 1;
        };
        CompactView.BeginAnimation(OpacityProperty, fadeIn);
    }

    private void AnimateDouble(UIElement target, DependencyProperty prop, double to, TimeSpan duration, IEasingFunction ease)
    {
        if (_settings.ReduceMotion)
        {
            target.BeginAnimation(prop, null);
            target.SetValue(prop, to);
            return;
        }

        double from = (double)target.GetValue(prop);
        var anim = new DoubleAnimation(from, to, duration) { EasingFunction = ease };
        target.BeginAnimation(prop, anim);
    }

    private void AnimateIslandSize(
        double width,
        double height,
        TimeSpan duration,
        IEasingFunction easing,
        Action? onCompleted = null)
    {
        int transitionVersion = ++_islandSizeTransitionVersion;
        double currentWidth = IslandBorder.ActualWidth;
        double currentHeight = IslandBorder.ActualHeight;
        if (currentWidth <= 0) currentWidth = IslandBorder.Width;
        if (currentHeight <= 0) currentHeight = IslandBorder.Height;

        IslandBorder.BeginAnimation(WidthProperty, null);
        IslandBorder.BeginAnimation(HeightProperty, null);
        IslandBorder.Width = currentWidth;
        IslandBorder.Height = currentHeight;

        if (_settings.ReduceMotion || width <= 0 || height <= 0)
        {
            IslandBorder.Width = width;
            IslandBorder.Height = height;
            onCompleted?.Invoke();
            return;
        }

        var widthAnimation = new DoubleAnimation(currentWidth, width, duration) { EasingFunction = easing };
        widthAnimation.Completed += (_, _) =>
        {
            if (transitionVersion != _islandSizeTransitionVersion) return;
            IslandBorder.BeginAnimation(WidthProperty, null);
            IslandBorder.BeginAnimation(HeightProperty, null);
            IslandBorder.Width = width;
            IslandBorder.Height = height;
            onCompleted?.Invoke();
        };
        IslandBorder.BeginAnimation(WidthProperty, widthAnimation);
        IslandBorder.BeginAnimation(
            HeightProperty,
            new DoubleAnimation(currentHeight, height, duration) { EasingFunction = easing });
    }

    private void SetIslandSizeImmediately(double width, double height)
    {
        _islandSizeTransitionVersion++;
        IslandBorder.BeginAnimation(WidthProperty, null);
        IslandBorder.BeginAnimation(HeightProperty, null);
        IslandBorder.Width = width;
        IslandBorder.Height = height;
    }

    // =========================================================================
    // TABS
    // =========================================================================

    private static (double Width, double Height) GetTabSize(TabId tab) => tab switch
    {
        TabId.Media => (420, 176),
        TabId.Shelf => (446, 248),
        TabId.Clips => (424, 300),
        TabId.Notes => (432, 275),
        TabId.Apps => (444, 220),
        TabId.System => (440, 252),
        TabId.Speed => (424, 186),
        _ => (420, 182)
    };

    private void SelectTab(TabId tab)
    {
        TabId previousTab = _currentTab;
        int index = (int)tab;
        _currentTab = tab;
        UpdateWaveTimerState();
        _brightnessService.SetPollingEnabled(_isExpanded && tab == TabId.System);

        if (_isExpanded)
        {
            var (tabWidth, tabHeight) = GetTabSize(tab);
            SetIslandSizeImmediately(tabWidth, tabHeight);
        }

        UpdateTabPanelVisibility(previousTab, tab);

        if (tab == TabId.System && IsLoaded)
        {
            RefreshSystemControls();
        }
        if (tab == TabId.Notes && _isExpanded && !_notesPreviewMode)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => FocusTextInput(NotesTextBox, moveCaretToEnd: true));
        }
        else if (tab != TabId.Notes && IsLoaded)
        {
            WindowHelper.SetNoActivate(this, true);
        }

        Color activeBg = (Color)ColorConverter.ConvertFromString("#3D3D3D");
        Color activeFg = (Color)ColorConverter.ConvertFromString("#F5F5F5");
        Color inactiveFg = (Color)ColorConverter.ConvertFromString("#808080");
        var activeBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#686868"));
        int selectionTransitionVersion = ++_tabSelectionTransitionVersion;

        for (int i = 0; i < _tabButtons.Length; i++)
        {
            bool isSelected = i == index;
            AnimateTabBrush(_tabButtons[i], Control.BackgroundProperty, isSelected ? activeBg : Colors.Transparent, selectionTransitionVersion);
            AnimateTabBrush(_tabButtons[i], Control.ForegroundProperty, isSelected ? activeFg : inactiveFg, selectionTransitionVersion);
            _tabButtons[i].BorderBrush = isSelected ? activeBorder : Brushes.Transparent;
            _tabButtons[i].FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Medium;
        }

        if (_isExpanded && tab == TabId.Media)
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, UpdateMediaTitleMarquee);
        else
        {
            MediaTitleScrollTransform.BeginAnimation(TranslateTransform.XProperty, null);
            MediaTitleScrollTransform.X = 0;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => GetActiveTabButton().BringIntoView());
    }

    private void UpdateTabPanelVisibility(TabId previousTab, TabId selectedTab)
    {
        int previousIndex = (int)previousTab;
        int selectedIndex = (int)selectedTab;
        int transitionVersion = ++_tabTransitionVersion;
        var outgoingPanel = _tabPanels[previousIndex];
        var incomingPanel = _tabPanels[selectedIndex];
        bool animate = _isExpanded
            && previousIndex != selectedIndex
            && outgoingPanel.Visibility == Visibility.Visible
            && !_settings.ReduceMotion
            && IsLoaded;

        if (!animate)
        {
            for (int i = 0; i < _tabPanels.Length; i++)
            {
                var panel = _tabPanels[i];
                panel.BeginAnimation(OpacityProperty, null);
                _tabSlideTransforms[i].BeginAnimation(TranslateTransform.YProperty, null);
                panel.Opacity = 1;
                _tabSlideTransforms[i].Y = 0;
                panel.Visibility = i == selectedIndex ? Visibility.Visible : Visibility.Collapsed;
                panel.IsHitTestVisible = i == selectedIndex;
            }
            return;
        }

        double outgoingOpacity = outgoingPanel.Opacity;
        double outgoingOffset = _tabSlideTransforms[previousIndex].Y;
        bool incomingWasVisible = incomingPanel.Visibility == Visibility.Visible;
        double incomingOpacity = incomingWasVisible ? incomingPanel.Opacity : 0;
        double incomingOffset = incomingWasVisible ? _tabSlideTransforms[selectedIndex].Y : 8;

        for (int i = 0; i < _tabPanels.Length; i++)
        {
            if (i == previousIndex || i == selectedIndex) continue;
            _tabPanels[i].BeginAnimation(OpacityProperty, null);
            _tabSlideTransforms[i].BeginAnimation(TranslateTransform.YProperty, null);
            _tabPanels[i].Opacity = 1;
            _tabSlideTransforms[i].Y = 0;
            _tabPanels[i].Visibility = Visibility.Collapsed;
            _tabPanels[i].IsHitTestVisible = false;
        }

        outgoingPanel.Visibility = Visibility.Visible;
        outgoingPanel.IsHitTestVisible = false;
        incomingPanel.Visibility = Visibility.Visible;
        incomingPanel.IsHitTestVisible = true;

        var fadeOut = new DoubleAnimation(outgoingOpacity, 0, TimeSpan.FromMilliseconds(110))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (transitionVersion != _tabTransitionVersion || _currentTab != selectedTab) return;
            outgoingPanel.BeginAnimation(OpacityProperty, null);
            _tabSlideTransforms[previousIndex].BeginAnimation(TranslateTransform.YProperty, null);
            outgoingPanel.Opacity = 1;
            _tabSlideTransforms[previousIndex].Y = 0;
            outgoingPanel.Visibility = Visibility.Collapsed;
        };
        outgoingPanel.BeginAnimation(OpacityProperty, fadeOut);
        _tabSlideTransforms[previousIndex].BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(outgoingOffset, -3, TimeSpan.FromMilliseconds(110))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            });

        incomingPanel.Opacity = incomingOpacity;
        _tabSlideTransforms[selectedIndex].Y = incomingOffset;
        incomingPanel.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(incomingOpacity, 1, TimeSpan.FromMilliseconds(165))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        var slideIn = new DoubleAnimation(incomingOffset, 0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        slideIn.Completed += (_, _) =>
        {
            if (transitionVersion != _tabTransitionVersion || _currentTab != selectedTab) return;
            incomingPanel.BeginAnimation(OpacityProperty, null);
            _tabSlideTransforms[selectedIndex].BeginAnimation(TranslateTransform.YProperty, null);
            incomingPanel.Opacity = 1;
            _tabSlideTransforms[selectedIndex].Y = 0;
        };
        _tabSlideTransforms[selectedIndex].BeginAnimation(TranslateTransform.YProperty, slideIn);
    }

    private void AnimateTabBrush(
        System.Windows.Controls.Button button,
        DependencyProperty property,
        Color targetColor,
        int transitionVersion)
    {
        var currentBrush = button.GetValue(property) as SolidColorBrush;
        if (currentBrush is null || currentBrush.IsFrozen)
        {
            Color startColor = currentBrush?.Color ?? Colors.Transparent;
            currentBrush = new SolidColorBrush(startColor);
            button.SetValue(property, currentBrush);
        }

        if (_settings.ReduceMotion || !IsLoaded)
        {
            currentBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            currentBrush.Color = targetColor;
            return;
        }

        var animation = new ColorAnimation(currentBrush.Color, targetColor, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        animation.Completed += (_, _) =>
        {
            if (transitionVersion != _tabSelectionTransitionVersion) return;
            currentBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            currentBrush.Color = targetColor;
        };
        currentBrush.BeginAnimation(SolidColorBrush.ColorProperty, animation);
    }

    private void TabScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        double targetOffset = TabScrollViewer.HorizontalOffset - e.Delta;
        TabScrollViewer.ScrollToHorizontalOffset(Math.Clamp(targetOffset, 0, TabScrollViewer.ScrollableWidth));
        e.Handled = true;
    }

    private void TabMediaBtn_Click(object sender, RoutedEventArgs e) => SelectTab(TabId.Media);
    private void TabShelfBtn_Click(object sender, RoutedEventArgs e) => SelectTab(TabId.Shelf);
    private void TabClipsBtn_Click(object sender, RoutedEventArgs e) => SelectTab(TabId.Clips);
    private void TabNotesBtn_Click(object sender, RoutedEventArgs e) => SelectTab(TabId.Notes);
    private void TabAppsBtn_Click(object sender, RoutedEventArgs e) => SelectTab(TabId.Apps);
    private void TabToolsBtn_Click(object sender, RoutedEventArgs e) => SelectTab(TabId.System);
    private void TabSpeedBtn_Click(object sender, RoutedEventArgs e) => SelectTab(TabId.Speed);

    private void ToggleFromHotkey()
    {
        if (_isExpanded)
        {
            SetExpanded(false);
            return;
        }

        _previousForegroundWindow = WindowHelper.GetForegroundWindowHandle();
        WindowHelper.SetNoActivate(this, false);
        Activate();
        SetExpanded(true);
        if (_currentTab != TabId.Notes)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => GetActiveTabButton().Focus());
        }
    }

    private System.Windows.Controls.Button GetActiveTabButton() => _currentTab switch
    {
        TabId.Media => TabMediaBtn,
        TabId.Shelf => TabShelfBtn,
        TabId.Clips => TabClipsBtn,
        TabId.Notes => TabNotesBtn,
        TabId.Apps => TabAppsBtn,
        TabId.System => TabToolsBtn,
        TabId.Speed => TabSpeedBtn,
        _ => TabMediaBtn
    };

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_isExpanded) return;

        if (ClearAllConfirmationOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                CloseClearAllConfirmation();
                e.Handled = true;
            }
            else if (e.Key == Key.Tab)
            {
                if (ClearAllCancelBtn.IsKeyboardFocused)
                    ClearAllConfirmBtn.Focus();
                else
                    ClearAllCancelBtn.Focus();
                e.Handled = true;
            }

            return;
        }

        if (NotesClearConfirmationOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                CloseNotesClearConfirmation();
                e.Handled = true;
            }
            else if (e.Key == Key.Tab)
            {
                if (NotesClearCancelBtn.IsKeyboardFocused)
                    NotesClearConfirmBtn.Focus();
                else
                    NotesClearCancelBtn.Focus();
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.Escape)
        {
            SetExpanded(false);
            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key == Key.Tab)
        {
            int step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1;
            SelectTab(_currentTab.Cycle(step));
            GetActiveTabButton().Focus();
            e.Handled = true;
        }
    }
    private void TabSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(false);
        OpenSettingsWindow();
    }

    public void OpenSettingsWindow()
    {
        if (_settingsWindow is { IsLoaded: true })
        {
            _settingsWindow.BringToFrontTemporarily();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, ApplySettings, CenterAtTop, _hotkeyService.RegistrationError);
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
        _settings.Opacity = Math.Clamp(_settings.Opacity, 0.8, 1.0);
        if (_windowHwndSource is not null)
        {
            _hotkeyService.Initialize(this, _settings.HotkeyKey);
            _settingsWindow?.SetHotkeyWarning(_hotkeyService.RegistrationError);
        }
        ApplyClipboardCaptureSetting();
        ApplyClipboardRetentionSetting();
        UpdateClipsHeader();

        if (!_isFullscreenCompact)
        {
            BeginAnimation(TopProperty, null);
            Top = _monitorBaseTop + (_settings.FloatingTop ? 6 : 0);
            IslandBorder.BeginAnimation(OpacityProperty, null);
            IslandBorder.Opacity = 1.0;
        }
        if (!_isExpanded && !_isFullscreenCompact)
        {
            SetIslandSizeImmediately(_settings.CompactWidth, CompactHeight);
        }

        _collapseTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_settings.CollapseDelayMs, 120, 1200));

        if (_settings.BadgeTime || _settings.BadgeBattery)
            _badgeTimer.Start();
        else
            _badgeTimer.Stop();

        if (_settings.ReduceMotion)
            ApplyReducedMotionImmediately();
        else
        {
            if (_mediaIsPlaying)
                StartEqualizer();
            UpdateWaveTimerState();
        }

        UpdateFullscreenVisibility();
        UpdateDynamicTheme();
        UpdateCompactBadge();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, UpdateCompactTitleMarquee);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, UpdateMediaTitleMarquee);
    }

    private void ApplyReducedMotionImmediately()
    {
        WaveTimeline.SetAnimationState(false, reduceMotion: true);
        WaveTimeline.ResetAnimation();
        _equalizerTimer.Stop();
        double[] equalizerHeights = [4, 6, 9, 13, 11, 16, 14, 12, 15, 10, 7, 4];
        for (int i = 0; i < _equalizerBars.Length; i++)
            _equalizerBars[i].Height = equalizerHeights[i];

        CompactTitleScrollTransform.BeginAnimation(TranslateTransform.XProperty, null);
        CompactTitleScrollTransform.X = 0;
        MediaTitleScrollTransform.BeginAnimation(TranslateTransform.XProperty, null);
        MediaTitleScrollTransform.X = 0;

        _mediaTransitionVersion++;
        foreach (FrameworkElement visual in new FrameworkElement[]
                 {
                     MediaTitleText, MediaArtistText, CompactTitleText,
                     ExpandedAlbumArt, CompactAlbumArt, CompactStatusDot
                 })
        {
            visual.BeginAnimation(OpacityProperty, null);
            visual.Opacity = 1;
        }

        _compactBadgeTransitionVersion++;
        CompactBadgeText.BeginAnimation(OpacityProperty, null);
        _compactBadgeTransform.BeginAnimation(TranslateTransform.YProperty, null);
        CompactBadgeText.Opacity = 1;
        _compactBadgeTransform.Y = 0;
        CompactView.BeginAnimation(OpacityProperty, null);
        CompactView.Opacity = 1;

        _tabSelectionTransitionVersion++;
        Color activeBg = (Color)ColorConverter.ConvertFromString("#3D3D3D");
        Color activeFg = (Color)ColorConverter.ConvertFromString("#F5F5F5");
        Color inactiveFg = (Color)ColorConverter.ConvertFromString("#808080");
        var activeBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#686868"));
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            bool selected = (TabId)i == _currentTab;
            AnimateTabBrush(_tabButtons[i], Control.BackgroundProperty, selected ? activeBg : Colors.Transparent, _tabSelectionTransitionVersion);
            AnimateTabBrush(_tabButtons[i], Control.ForegroundProperty, selected ? activeFg : inactiveFg, _tabSelectionTransitionVersion);
            _tabButtons[i].BorderBrush = selected ? activeBorder : Brushes.Transparent;
            _tabButtons[i].FontWeight = selected ? FontWeights.SemiBold : FontWeights.Medium;
        }
        UpdateTabPanelVisibility(_currentTab, _currentTab);

        ExpandedView.BeginAnimation(OpacityProperty, null);
        ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
        ExpandedView.Opacity = _isExpanded ? 1 : 0;
        ExpandedSlideTransform.Y = _isExpanded ? 0 : 8;
        bool showCompactSurface = !_isExpanded && (!_isFullscreenCompact || _osdActive);
        ExpandedView.Visibility = _isExpanded ? Visibility.Visible : Visibility.Collapsed;
        CompactView.Visibility = showCompactSurface ? Visibility.Visible : Visibility.Collapsed;
        FullscreenNotchView.Visibility = !_isExpanded && _isFullscreenCompact && !_osdActive
            ? Visibility.Visible
            : Visibility.Collapsed;
        IslandBorder.CornerRadius = _isExpanded
            ? new CornerRadius(20)
            : !_isFullscreenCompact || _osdActive
                ? new CornerRadius(17)
                : new CornerRadius(0, 0, 8, 8);

        IslandBorder.BeginAnimation(OpacityProperty, null);
        var (width, height) = _isExpanded
            ? GetTabSize(_currentTab)
            : _isFullscreenCompact && !_osdActive
                ? (FullscreenNotchWidth, FullscreenNotchHeight)
                : (_settings.CompactWidth, CompactHeight);
        SetIslandSizeImmediately(width, height);
        IslandBorder.Opacity = 1;

        BeginAnimation(TopProperty, null);
        Top = _monitorBaseTop + ((!_isFullscreenCompact || _osdActive) && _settings.FloatingTop ? 6 : 0);

        double currentOsdBarWidth = OsdBarFill.ActualWidth;
        OsdBarTrack.BeginAnimation(OpacityProperty, null);
        OsdBarTrack.Opacity = _osdActive ? 1 : 0;
        OsdBarFill.BeginAnimation(WidthProperty, null);
        OsdBarFill.Width = currentOsdBarWidth;
    }

    private void ApplyClipboardRetentionSetting()
    {
        if (_settings.ClipboardHistoryRetentionDays is not (0 or 1 or 7 or 30))
            _settings.ClipboardHistoryRetentionDays = 0;

        if (_settings.ClipboardHistoryRetentionDays == 0)
        {
            _clipRetentionTimer.Stop();
            return;
        }

        _clipRetentionTimer.Start();
        ExpireOldClips();
    }

    private void ExpireOldClips()
    {
        int retentionDays = _settings.ClipboardHistoryRetentionDays;
        if (retentionDays <= 0) return;

        DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
        bool migrated = _clipHistory.Any(clip => clip.CopiedAtUtc == default);
        if (migrated)
            _clipsViewModel.Load(_clipHistory.Select(clip => clip.CopiedAtUtc == default
                ? clip with { CopiedAtUtc = nowUtc }
                : clip));
        int before = _clipHistory.Count;
        _clipsViewModel.Expire(retentionDays, nowUtc);
        bool changedAny = migrated || before != _clipHistory.Count;

        if (changedAny)
        {
            UpdateClipsHeader();
            SaveClipHistory();
        }
    }

    private void ApplyClipboardCaptureSetting()
    {
        if (!_clipboardInitialized) return;
        if (_clipboardService.SetMonitoring(_settings.CaptureClipboardHistory)) return;

        _settings.CaptureClipboardHistory = _clipboardService.IsMonitoring;
        try
        {
            SettingsService.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(
                this,
                $"Clipboard monitoring changed for this session, but the setting could not be saved: {ex.Message}",
                "FreeIsland settings",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        MessageBox.Show(
            this,
            "Windows could not update clipboard monitoring. The previous setting has been restored.",
            "FreeIsland",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void UpdateDynamicTheme()
    {
        bool useDynamic = _settings.DynamicColor && _mediaIsPlaying && _currentDominantColor.HasValue;

        byte surfaceAlpha = (byte)Math.Round(_settings.Opacity * 255);
        byte borderAlpha = (byte)Math.Round(surfaceAlpha * 0.28);
        Color baseBg = Color.FromArgb(surfaceAlpha, 0x16, 0x16, 0x16);
        Color baseBorder = Color.FromArgb(borderAlpha, 0x00, 0x00, 0x00);
        Color targetBg = baseBg;
        Color targetBorder = baseBorder;
        Color targetAccent = (Color)ColorConverter.ConvertFromString(_settings.AccentHex);

        if (useDynamic && _currentDominantColor is { } dom)
        {
            targetBg = WithAlpha(LerpColor(baseBg, dom, 0.12), surfaceAlpha);
            targetAccent = LerpColor(dom, Colors.White, 0.38);
        }

        var animDuration = TimeSpan.FromMilliseconds(350);

        if (IslandBorder.Background is not SolidColorBrush bgBrush || bgBrush.IsFrozen)
        {
            bgBrush = new SolidColorBrush(targetBg);
            IslandBorder.Background = bgBrush;
        }
        else if (_settings.ReduceMotion)
        {
            bgBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            bgBrush.Color = targetBg;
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
        else if (_settings.ReduceMotion)
        {
            borderBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            borderBrush.Color = targetBorder;
        }
        else
        {
            borderBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(targetBorder, animDuration));
        }

        var accentBrush = new SolidColorBrush(targetAccent);
        WaveTimeline.SetAccentBrush(accentBrush);
        foreach (var bar in _equalizerBars)
            bar.Background = accentBrush;
        MediaPlayerView.ApplyAccentBrush(accentBrush);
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

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
}
