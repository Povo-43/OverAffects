using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using System;
using System.Globalization;

namespace MotionStudio.App.Controls;

/// <summary>
/// 数値入力欄。スピナー付き数値入力 (NumericUpDown) とスライダーを併記する。
/// 数字以外の直接入力はブロックする。
/// <see cref="EditKey"/> で編集対象プロパティを識別し、ユーザー操作の開始/確定を
/// <see cref="EditStarted"/> / <see cref="EditCommitted"/> ルーティングイベントで通知する
/// (Undo スナップショットは上位層が EditStarted 〜 EditCommitted の間に取得する)。
/// </summary>
public partial class SliderInput : UserControl
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<SliderInput, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<SliderInput, double>(nameof(Minimum), 0d);

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<SliderInput, double>(nameof(Maximum), 100d);

    public static readonly StyledProperty<double> IncrementProperty =
        AvaloniaProperty.Register<SliderInput, double>(nameof(Increment), 1d);

    public static readonly StyledProperty<string> FormatStringProperty =
        AvaloniaProperty.Register<SliderInput, string>(nameof(FormatString), "0.#");

    public static readonly StyledProperty<string> EditKeyProperty =
        AvaloniaProperty.Register<SliderInput, string>(nameof(EditKey), string.Empty);

    /// <summary>ユーザーが編集を始めた (スライダー押下 / 数値欄フォーカス)。</summary>
    public static readonly RoutedEvent<RoutedEventArgs> EditStartedEvent =
        RoutedEvent.Register<SliderInput, RoutedEventArgs>(nameof(EditStarted), RoutingStrategies.Bubble);

    /// <summary>ユーザーの編集が確定した (ドラッグ終了 / スピナー・入力で値が変わった)。</summary>
    public static readonly RoutedEvent<RoutedEventArgs> EditCommittedEvent =
        RoutedEvent.Register<SliderInput, RoutedEventArgs>(nameof(EditCommitted), RoutingStrategies.Bubble);

    /// <summary>内部コントロールと外部バインディングの循環更新を防ぐガード。</summary>
    private bool _syncing;
    private bool _sliderDragging;

    public SliderInput()
    {
        InitializeComponent();

        NumericBox.ValueChanged += OnNumericValueChanged;
        SliderBox.ValueChanged += OnSliderValueChanged;

        // スライダーの押下〜放すまでを 1 回の編集として扱う。
        // Thumb がポインタイベントを処理済みにするため handledEventsToo で受け取る。
        SliderBox.AddHandler(InputElement.PointerPressedEvent, OnSliderPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        SliderBox.AddHandler(InputElement.PointerReleasedEvent, OnSliderPointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        SliderBox.PointerCaptureLost += OnSliderPointerCaptureLost;

        // 数値欄へは数字と記号 (+-.,) 以外を入力させない。
        NumericBox.AddHandler(InputElement.TextInputEvent, OnNumericTextInput, RoutingStrategies.Tunnel);
        NumericBox.GotFocus += OnNumericBoxGotFocus;

        // 既定値と等しい値はプロパティ変更イベントが来ないので、ここで明示的に反映する。
        NumericBox.Minimum = ToDecimal(Minimum);
        NumericBox.Maximum = ToDecimal(Maximum);
        NumericBox.Increment = ToDecimal(Increment);
        NumericBox.FormatString = FormatString;
        SliderBox.Minimum = Minimum;
        SliderBox.Maximum = Maximum;
        SliderBox.LargeChange = Increment;
        SliderBox.SmallChange = Increment;
    }

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Increment
    {
        get => GetValue(IncrementProperty);
        set => SetValue(IncrementProperty, value);
    }

    public string FormatString
    {
        get => GetValue(FormatStringProperty);
        set => SetValue(FormatStringProperty, value);
    }

    /// <summary>編集対象のプロパティキー (例: "Transform.Position.X", "Text.FontSize")。</summary>
    public string EditKey
    {
        get => GetValue(EditKeyProperty);
        set => SetValue(EditKeyProperty, value);
    }

    public event EventHandler<RoutedEventArgs>? EditStarted
    {
        add => AddHandler(EditStartedEvent, value);
        remove => RemoveHandler(EditStartedEvent, value);
    }

    public event EventHandler<RoutedEventArgs>? EditCommitted
    {
        add => AddHandler(EditCommittedEvent, value);
        remove => RemoveHandler(EditCommittedEvent, value);
    }

    // x:Name 付きコントロールは NameGenerator がフィールドを生成する (NumericBox / SliderBox)。

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (e.Property == ValueProperty)
        {
            SyncInnerControls(e.GetNewValue<double>());
        }
        else if (e.Property == MinimumProperty)
        {
            var v = e.GetNewValue<double>();
            NumericBox.Minimum = ToDecimal(v);
            SliderBox.Minimum = v;
        }
        else if (e.Property == MaximumProperty)
        {
            var v = e.GetNewValue<double>();
            NumericBox.Maximum = ToDecimal(v);
            SliderBox.Maximum = v;
        }
        else if (e.Property == IncrementProperty)
        {
            var v = e.GetNewValue<double>();
            NumericBox.Increment = ToDecimal(v);
            SliderBox.LargeChange = v;
            SliderBox.SmallChange = v;
        }
        else if (e.Property == FormatStringProperty)
        {
            NumericBox.FormatString = e.GetNewValue<string>();
        }
    }

    private static decimal ToDecimal(double value)
        => (decimal)Math.Clamp(value, -1e28, 1e28);

    private void SyncInnerControls(double value)
    {
        if (_syncing || !double.IsFinite(value)) return;
        var clamped = Math.Clamp(value, Minimum, Maximum);
        _syncing = true;
        try
        {
            NumericBox.Value = ToDecimal(clamped);
            SliderBox.Value = clamped;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnNumericValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (e.NewValue is not { } decimalValue) return;
        OnUserValueChanged((double)decimalValue);
    }

    private void OnSliderValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
        => OnUserValueChanged(e.NewValue);

    private void OnUserValueChanged(double newValue)
    {
        if (_syncing || !double.IsFinite(newValue)) return;
        var clamped = Math.Clamp(newValue, Minimum, Maximum);
        if (Math.Abs(clamped - Value) < 1e-9) return;

        // ユーザー操作による変更: 内部を同期してからバインディング経由でモデルへ反映する。
        _syncing = true;
        try
        {
            if (NumericBox.Value != ToDecimal(clamped)) NumericBox.Value = ToDecimal(clamped);
            if (!Equals(SliderBox.Value, clamped)) SliderBox.Value = clamped;
        }
        finally
        {
            _syncing = false;
        }

        SetCurrentValue(ValueProperty, clamped);

        // スライダーをドラッグしている間はドラッグ終了時に 1 回だけ確定する。
        if (!_sliderDragging)
            RaiseEvent(new RoutedEventArgs(EditCommittedEvent, this));
    }

    private void OnSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _sliderDragging = true;
        RaiseEvent(new RoutedEventArgs(EditStartedEvent, this));
    }

    private void OnSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
        => EndSliderDrag();

    private void OnSliderPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
        => EndSliderDrag();

    private void EndSliderDrag()
    {
        if (!_sliderDragging) return;
        _sliderDragging = false;
        RaiseEvent(new RoutedEventArgs(EditCommittedEvent, this));
    }

    private void OnNumericBoxGotFocus(object? sender, RoutedEventArgs e)
        => RaiseEvent(new RoutedEventArgs(EditStartedEvent, this));

    private void OnNumericTextInput(object? sender, TextInputEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text)) return;
        foreach (var ch in e.Text)
        {
            if (char.IsDigit(ch) || ch is '-' or '+' or '.' or ',') continue;
            e.Handled = true;
            return;
        }
    }
}
