using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using MotionStudio.App.ViewModels;
using MotionStudio.Core;
using MotionStudio.Core.Layers;
using Color = Avalonia.Media.Color;
using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;

namespace MotionStudio.App.Views;

/// <summary>
/// タイムラインパネル。ルーラー・レイヤートラック・波形・プレイヘッドを描画し、
/// ドラッグによる移動/トリム、クリックによるシークと選択を提供する。
/// </summary>
public partial class TimelinePanel : UserControl
{
    private enum DragMode { None, Seek, Move, TrimStart, TrimEnd, KeyframeMove }

    private TimelineViewModel? _vm;
    private Canvas? _canvas;
    private Rectangle? _playhead;

    private DragMode _dragMode = DragMode.None;
    private TimelineLayerViewModel? _dragItem;
    private Point _dragStartPoint;
    private MotionStudio.Core.Time _dragOriginalStart;
    private MotionStudio.Core.Time _dragOriginalEnd;

    /// <summary>ダイヤとそのキー情報 (ヒットテスト/ドラッグ移動用)。</summary>
    private readonly List<(Polygon Polygon, MotionStudio.Core.Time Time, TimelineLayerViewModel Item)> _keyframeDiamonds = new();

    /// <summary>ドラッグ中のキーフレーム移動状態。</summary>
    private TimelineLayerViewModel? _keyframeDragItem;
    private MotionStudio.Core.Time _keyframeDragOriginalTime;
    private MotionStudio.Core.Time _keyframeDragTime;
    private List<Polygon>? _keyframeDragPolys;

    public TimelinePanel()
    {
        AvaloniaXamlLoader.Load(this);
        _canvas = this.Find<Canvas>("TimelineCanvas");

        if (DataContext is TimelineViewModel vm)
        {
            _vm = vm;
            HookViewModel(vm);
        }

        DataContextChanged += (_, _) =>
        {
            if (DataContext is TimelineViewModel vm)
            {
                _vm = vm;
                HookViewModel(vm);
                Redraw();
            }
        };
    }

    private void HookViewModel(TimelineViewModel vm)
    {
        vm.PropertyChanged -= OnViewModelPropertyChanged;
        vm.PropertyChanged += OnViewModelPropertyChanged;

        if (_subscribedLayers is null)
        {
            _subscribedLayers = vm.TimelineLayers;
            _subscribedLayers.CollectionChanged += OnTimelineLayersChanged;
        }

        Redraw();
    }

    private ObservableCollection<TimelineLayerViewModel>? _subscribedLayers;

    private void OnTimelineLayersChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var item in _vm?.TimelineLayers ?? Enumerable.Empty<TimelineLayerViewModel>())
        {
            item.PropertyChanged -= OnLayerPropertyChanged;
            item.PropertyChanged += OnLayerPropertyChanged;
        }
        Redraw();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm == null) return;

        // 再生中はフレーム毎にプレイヘッド位置だけ動かす (全再描画は重い)。
        if (e.PropertyName == nameof(TimelineViewModel.PlayheadX))
        {
            if (_playhead != null) Canvas.SetLeft(_playhead, _vm.PlayheadX);
            return;
        }

        if (e.PropertyName == nameof(TimelineViewModel.WaveformData) ||
            e.PropertyName == nameof(TimelineViewModel.PixelsPerSecond) ||
            e.PropertyName == nameof(TimelineViewModel.RulerWidth) ||
            e.PropertyName == nameof(TimelineViewModel.DurationSeconds))
        {
            Redraw();
        }
    }

    private void OnLayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TimelineLayerViewModel.LeftPx)
            or nameof(TimelineLayerViewModel.WidthPx)
            or nameof(TimelineLayerViewModel.TopPx)
            or nameof(TimelineLayerViewModel.IsSelected))
        {
            Redraw();
        }
    }

    // ---- 描画 ----

    private void Redraw()
    {
        if (_canvas == null || _vm == null) return;

        var rulerHeight = TimelineViewModel.RulerHeight;
        var rowCount = Math.Max(1, _vm.TimelineLayers.Count);
        var height = Math.Max(200, rulerHeight + rowCount * TimelineViewModel.RowHeight + 24);
        _canvas.Height = height;

        var children = _canvas.Children;
        children.Clear();

        // ルーラー
        var ruler = new Rectangle
        {
            Width = Math.Max(_canvas.Width, 1),
            Height = rulerHeight,
            Fill = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x2A, 0x2A, 0x2A)),
        };
        Canvas.SetLeft(ruler, 0);
        Canvas.SetTop(ruler, 0);
        children.Add(ruler);

        foreach (var mark in _vm.TimeRulerMarks)
        {
            var tick = new Rectangle
            {
                Width = 1,
                Height = mark.IsMajor ? rulerHeight : rulerHeight / 2,
                Fill = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x55, 0x55, 0x55)),
            };
            Canvas.SetLeft(tick, mark.Position);
            Canvas.SetTop(tick, 0);
            children.Add(tick);

            if (mark.IsMajor && !string.IsNullOrEmpty(mark.Label))
            {
                var label = new TextBlock
                {
                    Text = mark.Label,
                    FontSize = 9,
                    Foreground = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xA9, 0xA9, 0xA9)),
                    Margin = new Thickness(3, 1, 0, 0),
                };
                Canvas.SetLeft(label, mark.Position);
                Canvas.SetTop(label, 2);
                children.Add(label);
            }
        }

        // レイヤー行のガイド線
        for (var i = 0; i <= _vm.TimelineLayers.Count; i++)
        {
            var line = new Rectangle
            {
                Width = Math.Max(_canvas.Width, 1),
                Height = 1,
                Fill = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x24, 0x24, 0x24)),
            };
            Canvas.SetLeft(line, 0);
            Canvas.SetTop(line, rulerHeight + i * TimelineViewModel.RowHeight);
            children.Add(line);
        }

        // レイヤーバー
        foreach (var item in _vm.TimelineLayers)
        {
            var color = Avalonia.Media.Color.Parse(item.ColorHex);
            var bar = new Border
            {
                Height = TimelineViewModel.RowHeight - 6,
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(color) { Opacity = item.IsSelected ? 0.95 : 0.65 },
                BorderBrush = item.IsSelected
                    ? new SolidColorBrush(Colors.White)
                    : new SolidColorBrush(color),
                BorderThickness = new Thickness(item.IsSelected ? 2 : 1),
                Child = new TextBlock
                {
                    Text = $"{item.Name}  ({item.KindName})",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Colors.White),
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 4, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
            };
            Canvas.SetLeft(bar, item.LeftPx);
            Canvas.SetTop(bar, rulerHeight + item.TopPx + 3);
            if (!item.Layer.Enabled)
            {
                bar.Opacity = 0.4;
            }
            children.Add(bar);
        }

        // 行頭の目/錠チップ (表示切替・ロック切替)
        foreach (var item in _vm.TimelineLayers)
        {
            var chipY = rulerHeight + item.TopPx + (TimelineViewModel.RowHeight - 16) / 2;
            children.Add(BuildEyeChip(item, 2, chipY));
            children.Add(BuildLockChip(item, 23, chipY));
        }

        // キーフレーム (レイヤー行の中央にダイヤで表示。ドラッグ移動/右クリック削除が可能)
        _keyframeDiamonds.Clear();
        foreach (var item in _vm.TimelineLayers)
        {
            var keyTimes = new List<MotionStudio.Core.Time>();
            foreach (var curve in item.Layer.Animation.Curves.Values)
            {
                keyTimes.AddRange(curve.Keys.Select(k => k.Time));
            }

            // シェイプのパスモーフィングキー
            if (item.Layer is MotionStudio.Core.Layers.ShapeLayer { } shape)
            {
                keyTimes.AddRange(shape.PathKeyframes.Select(k => k.Time));
            }

            foreach (var keyTime in keyTimes.Distinct())
            {
                if (keyTime < item.Layer.StartTime || keyTime > item.Layer.EndTime) continue;

                var x = keyTime.ToSeconds() * _vm.PixelsPerSecond;
                var y = rulerHeight + item.TopPx + TimelineViewModel.RowHeight / 2;
                var size = 5.0;
                var diamond = new Polygon
                {
                    Points = new Points
                    {
                        new Point(x, y - size),
                        new Point(x + size, y),
                        new Point(x, y + size),
                        new Point(x - size, y),
                    },
                    Fill = new SolidColorBrush(Colors.White),
                    Stroke = new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A)),
                    StrokeThickness = 1,
                    Tag = keyTime,
                };
                diamond.ContextMenu = BuildKeyframeContextMenu(item, keyTime);
                children.Add(diamond);
                _keyframeDiamonds.Add((diamond, keyTime, item));
            }
        }

        // 音声波形 (音声レイヤー行の中央に描画)
        if (_vm.WaveformData is { Length: > 0 } peaks)
        {
            var audioRow = _vm.TimelineLayers.FirstOrDefault(l => l.Layer is AudioLayer)
                        ?? _vm.TimelineLayers.FirstOrDefault();
            if (audioRow != null)
            {
                var path = BuildWaveformPath(peaks, audioRow);
                if (path != null) children.Add(path);
            }
        }

        // プレイヘッド
        _playhead = new Rectangle
        {
            Width = 2,
            Height = height,
            Fill = new SolidColorBrush(Avalonia.Media.Color.Parse("#FF0044")),
            IsHitTestVisible = false,
        };
        Canvas.SetLeft(_playhead, _vm.PlayheadX);
        Canvas.SetTop(_playhead, 0);
        children.Add(_playhead);
    }

    private Avalonia.Controls.Shapes.Path? BuildWaveformPath(float[] peaks, TimelineLayerViewModel row)
    {
        if (_vm == null || _canvas == null) return null;
        var durationSec = _vm.DurationSeconds;
        if (durationSec <= 0) return null;

        var centerY = TimelineViewModel.RulerHeight + row.TopPx + TimelineViewModel.RowHeight / 2;
        var amplitude = (TimelineViewModel.RowHeight - 8) / 2f;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var first = true;
            for (var i = 0; i < peaks.Length; i++)
            {
                var seconds = i * durationSec / peaks.Length;
                var x = seconds * _vm.PixelsPerSecond;
                var p = Math.Clamp(peaks[i], 0f, 1f);
                var y = centerY - p * amplitude;

                if (first)
                {
                    ctx.BeginFigure(new Point(x, centerY), false);
                    first = false;
                }
                ctx.LineTo(new Point(x, y));
            }
        }

        return new Avalonia.Controls.Shapes.Path
        {
            Data = geometry,
            Stroke = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x00, 0xC8, 0xFF)),
            StrokeThickness = 1,
            Opacity = 0.8,
            IsHitTestVisible = false,
        };
    }

    // ---- ポインタ操作 ----

    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_canvas == null || _vm == null) return;
        var point = e.GetCurrentPoint(_canvas);
        if (!point.Properties.IsLeftButtonPressed) return;

        var position = point.Position;
        var rulerHeight = TimelineViewModel.RulerHeight;

        // ルーラー上はシーク
        if (position.Y <= rulerHeight)
        {
            _dragMode = DragMode.Seek;
            _dragStartPoint = position;
            _vm.SeekToPixel(position.X);
            _canvas.Cursor = new Cursor(StandardCursorType.SizeWestEast);
            e.Pointer.Capture(_canvas);
            return;
        }

        // 行頭チップ (目/錠) のトグル
        if (position.X <= 44)
        {
            var chipRowIndex = (int)((position.Y - rulerHeight) / TimelineViewModel.RowHeight);
            if (chipRowIndex >= 0 && chipRowIndex < _vm.TimelineLayers.Count)
            {
                var chipItem = _vm.TimelineLayers[chipRowIndex];
                _vm.RequestLayerToggle(chipItem.Layer, toggleVisibility: position.X <= 22);
                return;
            }
        }

        // キーフレームダイヤのヒットテスト (バーより優先)
        if (HitTestKeyframe(position) is { } keyframeHit)
        {
            _keyframeDragItem = keyframeHit.Item;
            _keyframeDragOriginalTime = keyframeHit.Time;
            _keyframeDragTime = keyframeHit.Time;
            _keyframeDragPolys = _keyframeDiamonds
                .Where(d => ReferenceEquals(d.Item, keyframeHit.Item) && d.Time == keyframeHit.Time)
                .Select(d => d.Polygon)
                .ToList();
            _dragMode = DragMode.KeyframeMove;
            _dragStartPoint = position;
            _canvas.Cursor = new Cursor(StandardCursorType.SizeWestEast);
            e.Pointer.Capture(_canvas);
            return;
        }

        // レイヤーバーのヒットテスト
        var item = HitTest(position);
        if (item == null)
        {
            _vm.ClearSelection();
            return;
        }

        _vm.SelectLayer(item);

        var grip = DragMode.Move;
        if (position.X <= item.LeftPx + 8) grip = DragMode.TrimStart;
        else if (position.X >= item.LeftPx + item.WidthPx - 8) grip = DragMode.TrimEnd;

        _dragMode = grip;
        _dragItem = item;
        _dragStartPoint = position;
        _dragOriginalStart = item.Layer.StartTime;
        _dragOriginalEnd = item.Layer.EndTime;
        _canvas.Cursor = grip switch
        {
            DragMode.TrimStart => new Cursor(StandardCursorType.SizeWestEast),
            DragMode.TrimEnd => new Cursor(StandardCursorType.SizeWestEast),
            _ => new Cursor(StandardCursorType.SizeAll),
        };
        e.Pointer.Capture(_canvas);
    }

    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_canvas == null || _vm == null || _dragMode == DragMode.None) return;
        var position = e.GetPosition(_canvas);

        if (_dragMode == DragMode.Seek)
        {
            _vm.SeekToPixel(position.X);
            return;
        }

        if (_dragMode == DragMode.KeyframeMove)
        {
            if (_keyframeDragItem == null || _keyframeDragPolys == null) return;

            // スナップした移動先時間をダイヤの移動 (ゴースト) として表示する。
            var kfDxSeconds = (position.X - _dragStartPoint.X) / _vm.PixelsPerSecond;
            var kfSnap = 1.0 / _vm.FramesPerSecond;
            var deltaSeconds = Math.Round(kfDxSeconds / kfSnap) * kfSnap;
            var newTime = MotionStudio.Core.Time.FromSeconds(Math.Max(0, _keyframeDragOriginalTime.ToSeconds() + deltaSeconds));
            _keyframeDragTime = newTime;

            var dxPx = newTime.ToSeconds() * _vm.PixelsPerSecond - _keyframeDragOriginalTime.ToSeconds() * _vm.PixelsPerSecond;
            foreach (var poly in _keyframeDragPolys)
            {
                poly.RenderTransform = new TranslateTransform(dxPx, 0);
            }
            return;
        }

        if (_dragItem == null) return;
        var dxSeconds = (position.X - _dragStartPoint.X) / _vm.PixelsPerSecond;
        var snap = 1.0 / _vm.FramesPerSecond;

        var newStart = _dragOriginalStart;
        var newEnd = _dragOriginalEnd;

        switch (_dragMode)
        {
            case DragMode.Move:
            {
                // 0 秒より前に移動させない
                var rawDeltaSeconds = Math.Round(dxSeconds / snap) * snap;
                var maxBackSeconds = -_dragOriginalStart.ToSeconds();
                if (rawDeltaSeconds < maxBackSeconds) rawDeltaSeconds = maxBackSeconds;
                var delta = Time.FromSeconds(rawDeltaSeconds);
                newStart = _dragOriginalStart + delta;
                newEnd = _dragOriginalEnd + delta;
                break;
            }
            case DragMode.TrimStart:
            {
                var delta = Time.FromSeconds(Math.Round(dxSeconds / snap) * snap);
                var candidate = _dragOriginalStart + delta;
                var limit = _dragOriginalEnd - Time.FromSeconds(snap);
                if (candidate < Time.Zero) candidate = Time.Zero;
                if (candidate > limit) candidate = limit;
                newStart = candidate;
                break;
            }
            case DragMode.TrimEnd:
            {
                var delta = Time.FromSeconds(Math.Round(dxSeconds / snap) * snap);
                var candidate = _dragOriginalEnd + delta;
                var limit = _dragOriginalStart + Time.FromSeconds(snap);
                if (candidate < limit) candidate = limit;
                newEnd = candidate;
                break;
            }
        }

        // ドラッグ中は即時モデルへ反映 (確定時に Undo コマンドとして登録)
        _dragItem.Layer.StartTime = newStart;
        _dragItem.Layer.EndTime = newEnd;
        _dragItem.StartSeconds = newStart.ToSeconds();
        _dragItem.EndSeconds = newEnd.ToSeconds();
        _dragItem.LeftPx = newStart.ToSeconds() * _vm.PixelsPerSecond;
        _dragItem.WidthPx = Math.Max(3, (newEnd.ToSeconds() - newStart.ToSeconds()) * _vm.PixelsPerSecond);
    }

    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragMode == DragMode.KeyframeMove)
        {
            EndKeyframeDrag(cancelled: false);
            return;
        }
        EndDrag();
    }

    private void OnCanvasPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_dragMode == DragMode.KeyframeMove)
        {
            EndKeyframeDrag(cancelled: true);
            return;
        }
        EndDrag();
    }

    private void EndKeyframeDrag(bool cancelled)
    {
        if (_keyframeDragPolys != null)
        {
            foreach (var poly in _keyframeDragPolys)
            {
                poly.RenderTransform = null;
            }
        }

        var item = _keyframeDragItem;
        var oldTime = _keyframeDragOriginalTime;
        var newTime = _keyframeDragTime;

        _keyframeDragItem = null;
        _keyframeDragPolys = null;
        _dragMode = DragMode.None;
        if (_canvas != null) _canvas.Cursor = Cursor.Default;

        if (!cancelled && item != null && newTime != oldTime)
        {
            _vm?.CommitKeyframeMove(item.Layer, oldTime, newTime);
        }
        else
        {
            Redraw();
        }
    }

    /// <summary>キーフレームダイヤのヒットテスト (近い順)。</summary>
    private (Polygon Polygon, MotionStudio.Core.Time Time, TimelineLayerViewModel Item)? HitTestKeyframe(Point position)
    {
        if (_vm == null) return null;
        var rulerHeight = TimelineViewModel.RulerHeight;

        for (var i = _keyframeDiamonds.Count - 1; i >= 0; i--)
        {
            var (polygon, time, item) = _keyframeDiamonds[i];
            var centerY = rulerHeight + item.TopPx + TimelineViewModel.RowHeight / 2;
            if (Math.Abs(position.Y - centerY) > TimelineViewModel.RowHeight / 2) continue;

            var centerX = time.ToSeconds() * _vm.PixelsPerSecond;
            if (Math.Abs(position.X - centerX) <= 7)
            {
                return (polygon, time, item);
            }
        }
        return null;
    }

    private ContextMenu BuildKeyframeContextMenu(TimelineLayerViewModel item, MotionStudio.Core.Time time)
    {
        var menu = new ContextMenu();
        var delete = new MenuItem { Header = "キーフレームを削除" };
        delete.Click += (_, _) => _vm?.RequestKeyframeDelete(item.Layer, time);
        menu.Items.Add(delete);
        return menu;
    }

    // ---- 行頭チップ (目/錠) ----

    /// <summary>表示状態チップ。有効 = 明るい目、無効 = 暗い目に斜線。</summary>
    private Border BuildEyeChip(TimelineLayerViewModel item, double x, double y)
    {
        var enabled = item.Layer.Enabled;
        var color = enabled ? Color.FromRgb(0x9A, 0xB0, 0xC4) : Color.FromRgb(0x4A, 0x4A, 0x4A);

        var content = new Panel();
        var eye = new Ellipse
        {
            Width = 11,
            Height = 7,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 1.2,
        };
        var pupil = new Ellipse
        {
            Width = 3.4,
            Height = 3.4,
            Fill = new SolidColorBrush(color),
        };
        content.Children.Add(eye);
        content.Children.Add(pupil);
        if (!enabled)
        {
            content.Children.Add(new Line
            {
                StartPoint = new Point(1, 13),
                EndPoint = new Point(17, 3),
                Stroke = new SolidColorBrush(Color.FromRgb(0xE0, 0x60, 0x60)),
                StrokeThickness = 1.4,
            });
        }

        var chip = new Border
        {
            Width = 19,
            Height = 16,
            Background = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)),
            CornerRadius = new CornerRadius(2),
            Child = content,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        Canvas.SetLeft(chip, x);
        Canvas.SetTop(chip, y);
        return chip;
    }

    /// <summary>ロック状態チップ。ロック中 = 錠が閉じ (黄)、解除 = 開き (灰)。</summary>
    private Border BuildLockChip(TimelineLayerViewModel item, double x, double y)
    {
        var locked = item.Layer.IsLocked;
        var color = locked ? Color.FromRgb(0xE3, 0xB3, 0x41) : Color.FromRgb(0x4A, 0x4A, 0x4A);

        var content = new Panel();
        // 錠の体。
        content.Children.Add(new Rectangle
        {
            Width = 9,
            Height = 6.5,
            Fill = new SolidColorBrush(color),
            RadiusX = 1,
            RadiusY = 1,
        });
        // 錠の輪 (閉: 丸 / 開: 位置を上げて開口)。
        content.Children.Add(new Ellipse
        {
            Width = 7,
            Height = 8,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 1.2,
        });

        var chip = new Border
        {
            Width = 19,
            Height = 16,
            Background = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)),
            CornerRadius = new CornerRadius(2),
            Child = content,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        Canvas.SetLeft(chip, x);
        Canvas.SetTop(chip, y);
        return chip;
    }

    private void EndDrag()
    {
        if (_vm != null && _dragMode != DragMode.None && _dragMode != DragMode.Seek && _dragItem != null)
        {
            _vm.CommitLayerTime(_dragItem, _dragOriginalStart, _dragOriginalEnd, _dragItem.Layer.StartTime, _dragItem.Layer.EndTime);
        }

        _dragMode = DragMode.None;
        _dragItem = null;
        if (_canvas != null) _canvas.Cursor = Cursor.Default;
    }

    private TimelineLayerViewModel? HitTest(Point position)
    {
        if (_vm == null) return null;
        var rulerHeight = TimelineViewModel.RulerHeight;

        foreach (var item in _vm.TimelineLayers)
        {
            var top = rulerHeight + item.TopPx;
            if (position.Y < top || position.Y > top + TimelineViewModel.RowHeight) continue;
            if (position.X >= item.LeftPx - 4 && position.X <= item.LeftPx + item.WidthPx + 4)
                return item;
        }
        return null;
    }
}
