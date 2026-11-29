using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using MotionStudio.App.ViewModels;
using MotionStudio.Core;
using MotionStudio.Core.Animation;
using Color = Avalonia.Media.Color;
using System;
using System.Linq;

namespace MotionStudio.App.Views;

/// <summary>
/// グラフエディター。選択中プロパティのアニメーションカーブを描画し、
/// キーフレームの追加/削除/移動/補間変更を操作できる。
/// </summary>
public partial class GraphEditorView : UserControl
{
    private GraphEditorViewModel? _vm;
    private Canvas? _canvas;

    private KeyframeViewModel? _dragKeyframe;
    private MotionStudio.Core.Time _dragOriginalTime;
    private float _dragOriginalValue;
    private Point _dragStartPosition;
    private bool _dragging;

    public GraphEditorView()
    {
        AvaloniaXamlLoader.Load(this);
        _canvas = this.Find<Canvas>("GraphCanvas");

        if (DataContext is GraphEditorViewModel vm)
        {
            _vm = vm;
            HookViewModel(vm);
        }

        DataContextChanged += (_, _) =>
        {
            if (DataContext is GraphEditorViewModel vm)
            {
                _vm = vm;
                HookViewModel(vm);
                Redraw();
            }
        };
    }

    private void HookViewModel(GraphEditorViewModel vm)
    {
        vm.PropertyChanged -= OnViewModelPropertyChanged;
        vm.PropertyChanged += OnViewModelPropertyChanged;
        Redraw();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GraphEditorViewModel.SelectedCurve)
            or nameof(GraphEditorViewModel.PlayheadSeconds))
        {
            Redraw();
        }
    }

    private void OnCanvasSizeChanged(object? sender, SizeChangedEventArgs e) => Redraw();

    // ---- 描画 ----

    private void Redraw()
    {
        if (_canvas == null || _vm == null) return;

        var width = Math.Max(_canvas.Bounds.Width, 1);
        var height = Math.Max(_canvas.Bounds.Height, 1);
        if (double.IsNaN(width) || double.IsNaN(height)) return;

        var children = _canvas.Children;
        children.Clear();

        var duration = Math.Max(_vm.PlayheadSeconds, 0.001);
        if (_vm.Curves.Count > 0)
        {
            var maxKeyTime = _vm.Curves.SelectMany(c => c.Keyframes).Select(k => k.TimeSeconds).DefaultIfEmpty(0).Max();
            if (maxKeyTime > duration) duration = maxKeyTime;
        }
        duration = Math.Max(duration, 1) * 1.1;

        // 目盛りグリッド (時間軸)
        for (var i = 0; i <= 10; i++)
        {
            var x = width * i / 10.0;
            children.Add(new Line
            {
                StartPoint = new Point(x, 0),
                EndPoint = new Point(x, height),
                Stroke = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2A)),
                StrokeThickness = 1,
                IsHitTestVisible = false,
            });
        }

        var (min, max) = GetValueRange();
        var range = Math.Max(max - min, 0.0001f);

        // 0 ライン
        if (min < 0 && max > 0)
        {
            var y0 = ValueToY(0f, min, range, height);
            children.Add(new Line
            {
                StartPoint = new Point(0, y0),
                EndPoint = new Point(width, y0),
                Stroke = new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44)),
                StrokeThickness = 1,
                IsHitTestVisible = false,
            });
        }

        // 非選択カーブ (薄く)
        foreach (var curve in _vm.Curves)
        {
            if (ReferenceEquals(curve, _vm.SelectedCurve)) continue;
            var dim = BuildCurvePath(curve, width, height, min, range, Avalonia.Media.Color.FromRgb(0x3A, 0x3A, 0x4A), 1);
            if (dim != null) children.Add(dim);
        }

        // 選択カーブ
        if (_vm.SelectedCurve is { } selected)
        {
            var path = BuildCurvePath(selected, width, height, min, range, Avalonia.Media.Color.FromRgb(0x00, 0xA8, 0xFF), 2);
            if (path != null) children.Add(path);

            // キーフレーム
            foreach (var key in selected.Keyframes)
            {
                var isDragged = _dragging && _dragKeyframe != null && ReferenceEquals(key, selected.SelectedKeyframe);
                var keyData = isDragged ? _dragKeyframe : key;
                var x = keyData.TimeSeconds / duration * width;
                var y = ValueToY(keyData.Value, min, range, height);
                var isSelected = ReferenceEquals(key, selected.SelectedKeyframe);
                children.Add(new Ellipse
                {
                    Width = isSelected ? 12 : 9,
                    Height = isSelected ? 12 : 9,
                    Fill = new SolidColorBrush(isSelected ? Colors.White : Color.FromRgb(0x00, 0xA8, 0xFF)),
                    Stroke = new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A)),
                    StrokeThickness = 1,
                    [Canvas.LeftProperty] = x - (isSelected ? 6 : 4.5),
                    [Canvas.TopProperty] = y - (isSelected ? 6 : 4.5),
                    Tag = key,
                });
            }
        }

        // プレイヘッド
        var playheadX = _vm.PlayheadSeconds / duration * width;
        children.Add(new Line
        {
            StartPoint = new Point(playheadX, 0),
            EndPoint = new Point(playheadX, height),
            Stroke = new SolidColorBrush(Color.Parse("#FF0044")),
            StrokeThickness = 2,
            IsHitTestVisible = false,
        });
    }

    private Avalonia.Controls.Shapes.Path? BuildCurvePath(CurveViewModel curve, double width, double height, double min, double range, Avalonia.Media.Color color, double thickness)
    {
        if (curve.Keyframes.Count == 0) return null;

        var duration = GetGraphDuration();
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var first = true;
            const double stepPx = 3;
            for (var x = 0.0; x <= width; x += stepPx)
            {
                var t = x / width * duration;
                var v = curve.Curve.Evaluate(Time.FromSeconds(t));
                var y = ValueToY(v, min, range, height);
                if (first)
                {
                    ctx.BeginFigure(new Point(x, y), false);
                    first = false;
                }
                else
                {
                    ctx.LineTo(new Point(x, y));
                }
            }
        }

        return new Avalonia.Controls.Shapes.Path
        {
            Data = geometry,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = thickness,
            IsHitTestVisible = false,
        };
    }

    private (double Min, double Max) GetValueRange()
    {
        if (_vm?.SelectedCurve is not { } selected)
            return (0, 1);

        var min = selected.Keyframes.Count > 0 ? selected.Keyframes.Min(k => k.Value) : 0f;
        var max = selected.Keyframes.Count > 0 ? selected.Keyframes.Max(k => k.Value) : 1f;
        var pad = Math.Max((max - min) * 0.15f, 0.5f);
        return (min - pad, max + pad);
    }

    private double GetGraphDuration()
    {
        if (_vm == null) return 1;
        var duration = Math.Max(_vm.PlayheadSeconds, 0.001);
        if (_vm.Curves.Count > 0)
        {
            var maxKeyTime = _vm.Curves.SelectMany(c => c.Keyframes).Select(k => k.TimeSeconds).DefaultIfEmpty(0).Max();
            if (maxKeyTime > duration) duration = maxKeyTime;
        }
        return Math.Max(duration, 1) * 1.1;
    }

    private double ValueToY(double value, double min, double range, double height)
        => height - (value - min) / range * height;

    // ---- 操作 ----

    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_canvas == null || _vm?.SelectedCurve == null) return;
        var point = e.GetCurrentPoint(_canvas);
        if (!point.Properties.IsLeftButtonPressed) return;

        var selected = _vm.SelectedCurve;
        var position = point.Position;
        var width = Math.Max(_canvas.Bounds.Width, 1);

        // 近くのキーフレームを探す
        KeyframeViewModel? nearest = null;
        var nearestDistance = double.MaxValue;
        var (min, max) = GetValueRange();
        var range = Math.Max(max - min, 0.0001f);
        var duration = GetGraphDuration();

        foreach (var key in selected.Keyframes)
        {
            var kx = key.TimeSeconds / duration * width;
            var ky = ValueToY(key.Value, min, range, _canvas.Bounds.Height);
            var distance = Math.Sqrt(Math.Pow(position.X - kx, 2) + Math.Pow(position.Y - ky, 2));
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = key;
            }
        }

        if (nearest != null && nearestDistance <= 10)
        {
            selected.SelectedKeyframe = nearest;
            _dragKeyframe = nearest;
            _dragOriginalTime = nearest.Time;
            _dragOriginalValue = nearest.Value;
            _dragStartPosition = position;
            _dragging = true;
            _canvas.Cursor = new Cursor(StandardCursorType.SizeAll);
            e.Pointer.Capture(_canvas);
            Redraw();
        }
    }

    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || _canvas == null || _vm?.SelectedCurve == null || _dragKeyframe == null) return;
        var position = e.GetPosition(_canvas);
        var width = Math.Max(_canvas.Bounds.Width, 1);
        var duration = GetGraphDuration();

        // ドラッグ中は表示だけ動かし、確定時に Undo コマンドとして登録する
        var deltaTime = (position.X - _dragStartPosition.X) / width * duration;
        var deltaValue = -(position.Y - _dragStartPosition.Y) / Math.Max(_canvas.Bounds.Height, 1) * (GetValueRange().Max - GetValueRange().Min);

        var newTime = Time.FromSeconds(Math.Max(0, (_dragOriginalTime.ToSeconds() + deltaTime)));
        _dragKeyframe = new KeyframeViewModel(new Keyframe(newTime, _dragOriginalValue + (float)deltaValue, _dragKeyframe.Interpolation));
        Redraw();
    }

    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging || _vm == null || _vm.SelectedCurve == null) return;

        if (_dragKeyframe != null)
        {
            var newTime = _dragKeyframe.Time;
            var newValue = _dragKeyframe.Value;
            if (newTime != _dragOriginalTime || Math.Abs(newValue - _dragOriginalValue) > 1e-4)
            {
                _vm.RequestKeyframeChange(KeyframeChangeEventArgs.Move(
                    _vm.SelectedCurve.PropertyPath,
                    new Keyframe(_dragOriginalTime, _dragOriginalValue, _dragKeyframe.Interpolation),
                    new Keyframe(newTime, newValue, _dragKeyframe.Interpolation)));
            }
        }

        EndDrag();
    }

    private void OnCanvasPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndDrag();

    private void EndDrag()
    {
        _dragging = false;
        _dragKeyframe = null;
        if (_canvas != null) _canvas.Cursor = Cursor.Default;
        Redraw();
    }
}
