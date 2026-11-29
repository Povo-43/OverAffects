using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using MotionStudio.App.ViewModels;
using System;
using System.ComponentModel;
using System.Linq;

namespace MotionStudio.App.Views;

public partial class TimelinePanel : UserControl
{
    private TimelineViewModel? _vm;
    private Canvas? _canvas;

    public TimelinePanel()
    {
        AvaloniaXamlLoader.Load(this);
        _canvas = this.Find<Canvas>("TimelineCanvas");
        if (DataContext is TimelineViewModel vm)
        {
            _vm = vm;
            vm.PropertyChanged += OnViewModelPropertyChanged;
            DrawWaveform(vm.WaveformData);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TimelineViewModel.WaveformData) && sender is TimelineViewModel vm)
        {
            DrawWaveform(vm.WaveformData);
        }
    }

    private void DrawWaveform(float[]? peaks)
    {
        if (_canvas == null || peaks == null || peaks.Length == 0 || _vm == null) return;

        // 既存の波形パスを削除。
        var existing = _canvas.Children.OfType<Avalonia.Controls.Shapes.Path>().Where(p => p.Name == "WaveformPath").ToList();
        foreach (var p in existing) _canvas.Children.Remove(p);

        var durationSec = _vm.DurationSeconds;
        if (durationSec <= 0) return;

        var pixelsPerSecond = _vm.PixelsPerSecond;
        var centerY = 14f;
        var amplitude = 10f;

        var stream = new StreamGeometry();
        using (var ctx = stream.Open())
        {
            var first = true;
            for (var i = 0; i < peaks.Length; i++)
            {
                var seconds = i * durationSec / peaks.Length;
                var x = seconds * pixelsPerSecond;
                var p = Math.Clamp(peaks[i], 0f, 1f);
                var y = centerY - p * amplitude;

                if (first)
                {
                    ctx.BeginFigure(new Point(x, centerY), false);
                    ctx.LineTo(new Point(x, y));
                    first = false;
                }
                else
                {
                    ctx.LineTo(new Point(x, y));
                }
            }
        }

        var path = new Avalonia.Controls.Shapes.Path
        {
            Name = "WaveformPath",
            Data = stream,
            Stroke = new SolidColorBrush(Color.FromRgb(0, 200, 255)),
            StrokeThickness = 1,
            Opacity = 0.8,
        };
        Canvas.SetLeft(path, 0);
        Canvas.SetTop(path, 0);
        _canvas.Children.Add(path);
    }
}
