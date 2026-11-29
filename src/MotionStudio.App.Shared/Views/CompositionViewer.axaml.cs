using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using MotionStudio.App.ViewModels;
using MotionStudio.Core;
using MotionStudio.Core.Undo;

namespace MotionStudio.App.Views;

/// <summary>
/// コンポジションビューア。プレビュー上のクリックでレイヤーを選択し、
/// ドラッグで位置を移動できる (確定時に Undo コマンドとして登録)。
/// </summary>
public partial class CompositionViewer : UserControl
{
    private CompositionViewModel? _vm;
    private Image? _previewImage;

    private bool _dragging;
    private LayerViewModel? _dragLayer;
    private Point _dragStartPosition;
    private Vector2 _dragOriginalPosition;
    private AnimatedPropertySnapshot _beforeX;
    private AnimatedPropertySnapshot _beforeY;
    private Time _dragStartTime;

    public CompositionViewer()
    {
        AvaloniaXamlLoader.Load(this);
        _previewImage = this.Find<Image>("PreviewImage");

        DataContextChanged += (_, _) => _vm = DataContext as CompositionViewModel;
    }

    /// <summary>プレビュー画像上の位置をコンポジション座標へ変換する。</summary>
    private bool TryGetCompositionPoint(Image image, PointerEventArgs e, out Point compPoint)
    {
        compPoint = default;
        if (_vm?.Model == null) return false;

        var imageSize = image.Bounds.Size;
        if (imageSize.Width <= 0 || imageSize.Height <= 0) return false;

        var position = e.GetPosition(image);
        var scale = _vm.Model.Width / imageSize.Width;
        var scaleY = _vm.Model.Height / imageSize.Height;

        // Stretch=None なので縦横比は一致するはずだが、念のためそれぞれ計算する。
        compPoint = new Point(position.X * scale, position.Y * scaleY);
        return true;
    }

    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Image image || _vm?.Model == null) return;
        var point = e.GetCurrentPoint(image);
        if (!point.Properties.IsLeftButtonPressed) return;
        if (!TryGetCompositionPoint(image, e, out var compPoint)) return;

        var hit = _vm.FindLayerAt(compPoint.X, compPoint.Y);
        if (hit == null)
        {
            _vm.SelectedLayer = null;
            return;
        }

        // パネル全体と選択状態を共有する (タイムライン/インスペクターへも反映)。
        _vm.SelectedLayer = hit;

        if (hit.Model.IsLocked)
        {
            e.Handled = true;
            return;
        }

        var time = Time.FromSeconds(_vm.PlayheadSeconds);
        _dragLayer = hit;
        _dragStartPosition = point.Position;
        _dragOriginalPosition = hit.Model.Transform.Position;
        _beforeX = AnimatedPropertySnapshot.Capture(hit.Model, "Transform.Position.X", time);
        _beforeY = AnimatedPropertySnapshot.Capture(hit.Model, "Transform.Position.Y", time);
        _dragStartTime = time;
        _dragging = true;
        image.Cursor = new Cursor(StandardCursorType.SizeAll);
        e.Pointer.Capture(image);
        e.Handled = true;
    }

    private void OnPreviewPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || _dragLayer == null || _vm?.Model == null || sender is not Image image) return;
        if (!TryGetCompositionPoint(image, e, out var compPoint)) return;

        // ドラッグ中は静的な位置を直接動かし、確定時に Undo コマンドとして登録する。
        var startComp = new Point(
            _dragStartPosition.X * _vm.Model.Width / image.Bounds.Width,
            _dragStartPosition.Y * _vm.Model.Height / image.Bounds.Height);

        var newPosition = new Vector2(
            (float)(_dragOriginalPosition.X + (compPoint.X - startComp.X)),
            (float)(_dragOriginalPosition.Y + (compPoint.Y - startComp.Y)));

        _dragLayer.Model.Transform.Position = newPosition;
        _vm.InvalidatePreview();
        e.Handled = true;
    }

    private void OnPreviewPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        EndDrag();
    }

    private void OnPreviewPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        EndDrag();
    }

    private void EndDrag()
    {
        if (_dragging && _dragLayer != null && _vm != null)
        {
            var finalPosition = _dragLayer.Model.Transform.Position;
            if (finalPosition != _dragOriginalPosition)
            {
                _vm.CommitLayerVisual(_dragLayer.Model, _beforeX, _beforeY, finalPosition, _dragStartTime);
                _dragLayer.RefreshTransformValues();
            }
        }

        _dragging = false;
        _dragLayer = null;
        if (_previewImage != null) _previewImage.Cursor = Cursor.Default;
    }
}
