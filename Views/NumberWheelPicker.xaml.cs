using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace FreeIsland.Views;

public partial class NumberWheelPicker : UserControl
{
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(int), typeof(NumberWheelPicker), new PropertyMetadata(59, OnWheelPropertyChanged));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(int), typeof(NumberWheelPicker), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnWheelPropertyChanged));

    private readonly Button[] _rows;

    public NumberWheelPicker()
    {
        InitializeComponent();
        _rows = [Row0, Row1, Row2, Row3, Row4];
        Loaded += (_, _) => UpdateRows();
    }

    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public event EventHandler? ValueChanged;

    private static void OnWheelPropertyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var picker = (NumberWheelPicker)sender;
        if (e.Property == ValueProperty && picker.Maximum >= 0)
        {
            int normalized = ((picker.Value % (picker.Maximum + 1)) + picker.Maximum + 1) % (picker.Maximum + 1);
            if (normalized != picker.Value) picker.SetCurrentValue(ValueProperty, normalized);
            if (e.OldValue is int oldValue && oldValue != normalized) picker.ValueChanged?.Invoke(picker, EventArgs.Empty);
        }
        picker.UpdateRows();
    }

    private void UpdateRows()
    {
        if (_rows is null || Maximum < 0) return;
        for (int i = 0; i < _rows.Length; i++)
        {
            int offset = i - 2;
            int number = ((Value + offset) % (Maximum + 1) + Maximum + 1) % (Maximum + 1);
            _rows[i].Content = number.ToString("D2");
            AutomationProperties.SetName(_rows[i], number.ToString());
        }
    }

    private void Row_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string raw } && int.TryParse(raw, out int offset))
            SetCurrentValue(ValueProperty, (Value + offset + Maximum + 1) % (Maximum + 1));
    }

    private void Wheel_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0) return;
        int direction = e.Delta > 0 ? 1 : -1;
        SetCurrentValue(ValueProperty, (Value + direction + Maximum + 1) % (Maximum + 1));
        e.Handled = true;
    }

    private void Wheel_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Up || e.Key == Key.Right)
            SetCurrentValue(ValueProperty, (Value + 1) % (Maximum + 1));
        else if (e.Key == Key.Down || e.Key == Key.Left)
            SetCurrentValue(ValueProperty, (Value + Maximum) % (Maximum + 1));
        else if (e.Key == Key.Home)
            SetCurrentValue(ValueProperty, 0);
        else if (e.Key == Key.End)
            SetCurrentValue(ValueProperty, Maximum);
        else
            return;

        e.Handled = true;
    }
}
