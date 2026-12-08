using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace FreeIsland.Views;

public partial class SystemView : UserControl
{
    public SystemView() => InitializeComponent();

    public ComboBox AudioOutputCombo => AudioOutputComboBox;
    public TextBlock NetworkStatusText => NetworkStatusLabel;
    public TextBlock AudioOutputStatusText => AudioOutputError;
    public Button MuteBtn => MuteButton;
    public Slider VolumeSlider => VolumeControl;
    public TextBlock VolumePercentText => VolumePercentLabel;
    public System.Windows.Shapes.Path VolumeOnIcon => VolumeOnGlyph;
    public System.Windows.Shapes.Path VolumeMuteIcon => VolumeMuteGlyph;
    public Slider BrightnessSlider => BrightnessControl;
    public TextBlock BrightnessUnavailableText => BrightnessUnavailableLabel;
    public TextBlock BrightnessPercentText => BrightnessPercentLabel;
    public TextBlock BrightnessStatusText => BrightnessError;
    public TextBlock BatteryStatusText => BatteryStatusLabel;
    public TextBlock SystemActionStatusText => SystemActionStatusLabel;
    public TextBlock TimerCompletionStatusText => TimerCompletionStatusLabel;
    public Button TimerOptionsBtn => TimerOptionsButton;
    public Button TimerStartPauseBtn => TimerStartPauseButton;
    public Popup TimerOptionsPopup => TimerOptionsMenu;
    public Popup CustomTimerPopup => CustomTimerDialog;
    public TextBlock CustomTimerErrorText => CustomTimerErrorLabel;
    public NumberWheelPicker HoursWheel => TimerHoursWheel;
    public NumberWheelPicker MinutesWheel => TimerMinutesWheel;
    public NumberWheelPicker SecondsWheel => TimerSecondsWheel;

    public TimeSpan SelectedTimerDuration => TimeSpan.FromHours(HoursWheel.Value)
        + TimeSpan.FromMinutes(MinutesWheel.Value)
        + TimeSpan.FromSeconds(SecondsWheel.Value);

    public void SetTimerDuration(TimeSpan duration)
    {
        HoursWheel.Value = Math.Clamp((int)duration.TotalHours, 0, HoursWheel.Maximum);
        MinutesWheel.Value = duration.Minutes;
        SecondsWheel.Value = duration.Seconds;
    }

    public void SetTimerCompleted(bool completed)
    {
        TimerCompletionStatusText.Text = completed ? "Timer finished" : string.Empty;
        TimerCompletionStatusText.Visibility = completed ? Visibility.Visible : Visibility.Collapsed;
    }

    public event RoutedPropertyChangedEventHandler<double>? VolumeChanged;
    public event RoutedPropertyChangedEventHandler<double>? BrightnessChanged;
    public event SelectionChangedEventHandler? AudioOutputChanged;
    public event RoutedEventHandler? MuteRequested;
    public event RoutedEventHandler? SnipRequested;
    public event RoutedEventHandler? TimerOptionsRequested;
    public event RoutedEventHandler? TimerToggleRequested;
    public event RoutedEventHandler? TimerPresetRequested;
    public event RoutedEventHandler? CustomTimerRequested;
    public event RoutedEventHandler? CustomTimerStartRequested;

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => VolumeChanged?.Invoke(sender, e);
    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => BrightnessChanged?.Invoke(sender, e);
    private void AudioOutputCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => AudioOutputChanged?.Invoke(sender, e);
    private void MuteBtn_Click(object sender, RoutedEventArgs e) => MuteRequested?.Invoke(sender, e);
    private void SnipBtn_Click(object sender, RoutedEventArgs e) => SnipRequested?.Invoke(sender, e);
    private void TimerOptionsBtn_Click(object sender, RoutedEventArgs e) => TimerOptionsRequested?.Invoke(sender, e);
    private void TimerStartPauseBtn_Click(object sender, RoutedEventArgs e) => TimerToggleRequested?.Invoke(sender, e);
    private void TimerPresetBtn_Click(object sender, RoutedEventArgs e) => TimerPresetRequested?.Invoke(sender, e);
    private void CustomTimerOptionBtn_Click(object sender, RoutedEventArgs e) => CustomTimerRequested?.Invoke(sender, e);
    private void CustomTimerStartBtn_Click(object sender, RoutedEventArgs e) => CustomTimerStartRequested?.Invoke(sender, e);
}
