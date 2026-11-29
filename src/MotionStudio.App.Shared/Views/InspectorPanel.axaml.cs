using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using MotionStudio.App.ViewModels;
using MotionStudio.Core;
using MotionStudio.Core.Animation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace MotionStudio.App.Views;

/// <summary>
/// インスペクター。トランスフォームとレイヤー種別ごとのプロパティを編集する。
/// テキスト入力の確定 (フォーカス喪失 / Enter) は Undo 可能な変更として ViewModel へ通知する。
/// </summary>
public partial class InspectorPanel : UserControl
{
    /// <summary>トランスフォーム系 TextBox 名 → アニメーション対応プロパティパス。</summary>
    private static readonly (string BoxName, string PropertyPath)[] TransformBoxes =
    {
        ("PositionXBox", "Transform.Position.X"),
        ("PositionYBox", "Transform.Position.Y"),
        ("ScaleXBox", "Transform.Scale.X"),
        ("ScaleYBox", "Transform.Scale.Y"),
        ("RotationBox", "Transform.RotationDegrees"),
        ("AnchorXBox", "Transform.AnchorPoint.X"),
        ("AnchorYBox", "Transform.AnchorPoint.Y"),
        ("OpacityBox", "Transform.Opacity"),
    };

    /// <summary>レイヤー種別ごとの TextBox 名 → プロパティキー。</summary>
    private static readonly (string BoxName, string PropertyKey)[] NamedBoxes =
    {
        ("TextContentBox", "Text.Content"),
        ("TextFontSizeBox", "Text.FontSize"),
        ("TextStrokeWidthBox", "Text.StrokeWidth"),
        ("ShapeSizeXBox", "Shape.SizeX"),
        ("ShapeSizeYBox", "Shape.SizeY"),
        ("ShapeCornerRadiusBox", "Shape.CornerRadius"),
        ("ShapeStrokeWidthBox", "Shape.StrokeWidth"),
        ("SolidWidthBox", "Solid.Width"),
        ("SolidHeightBox", "Solid.Height"),
    };

    private InspectorViewModel? _vm;
    private TextBox? _activeTransformBox;

    /// <summary>レイヤー種別プロパティの編集前スナップショット (TextBox)。</summary>
    private readonly Dictionary<string, string> _pendingNamedEdits = new();
    private string? _pendingShapeType;

    public InspectorPanel()
    {
        AvaloniaXamlLoader.Load(this);

        foreach (var (boxName, _) in TransformBoxes)
        {
            if (this.Find<TextBox>(boxName) is not { } box) continue;
            box.GotFocus += OnTransformBoxGotFocus;
            box.LostFocus += OnTransformBoxLostFocus;
            box.KeyDown += OnTransformBoxKeyDown;
        }

        foreach (var (boxName, _) in NamedBoxes)
        {
            if (this.Find<TextBox>(boxName) is not { } box) continue;
            box.GotFocus += OnNamedBoxGotFocus;
            box.LostFocus += OnNamedBoxLostFocus;
            box.KeyDown += OnNamedBoxKeyDown;
        }

        if (this.Find<ComboBox>("ShapeTypeBox") is { } shapeTypeBox)
        {
            shapeTypeBox.DropDownOpened += OnShapeTypeDropDownOpened;
            shapeTypeBox.SelectionChanged += OnShapeTypeSelectionChanged;
        }

        if (this.Find<Button>("ReplaceImageButton") is { } replaceImageButton)
        {
            replaceImageButton.Click += OnReplaceImageClick;
        }

        DataContextChanged += (_, _) =>
        {
            _vm = DataContext as InspectorViewModel;
            _activeTransformBox = null;
            _pendingNamedEdits.Clear();
            _pendingShapeType = null;
        };
    }

    // ---- トランスフォーム (アニメーション対応) ----

    private void OnTransformBoxGotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || _vm == null) return;
        var path = GetPath(TransformBoxes, box);
        if (path == null) return;

        _activeTransformBox = box;
        _vm.BeginPropertyEdit(path, Time.FromSeconds(_vm.PlayheadSeconds));
    }

    private void OnTransformBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || e.Key != Key.Enter) return;

        e.Handled = true;
        CommitTransformBox(box);
        MoveTransformFocusNext(box);
    }

    private void OnTransformBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox box) CommitTransformBox(box);
    }

    private void CommitTransformBox(TextBox box)
    {
        if (_vm == null) return;
        var path = GetPath(TransformBoxes, box);
        if (path == null) return;

        _activeTransformBox = null;

        if (!TryParseFloat(box.Text, out var value))
        {
            _vm.CancelPropertyEdit(path);
            return;
        }

        _vm.CommitPropertyEdit(path, value, Time.FromSeconds(_vm.PlayheadSeconds));
    }

    private void MoveTransformFocusNext(TextBox current)
    {
        for (var i = 0; i < TransformBoxes.Length; i++)
        {
            if (TransformBoxes[i].BoxName != current.Name) continue;
            if (i + 1 < TransformBoxes.Length && this.Find<TextBox>(TransformBoxes[i + 1].BoxName) is { } next)
            {
                next.Focus();
            }
            break;
        }
    }

    // ---- レイヤー種別ごとのプロパティ ----

    private void OnNamedBoxGotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || _vm == null) return;
        var key = GetPath(NamedBoxes, box);
        if (key == null) return;

        // 編集開始時の値をスナップショット (Undo 用)。
        _pendingNamedEdits[key] = box.Text ?? string.Empty;
    }

    private void OnNamedBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || e.Key != Key.Enter) return;

        e.Handled = true;
        CommitNamedBox(box);
    }

    private void OnNamedBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox box) CommitNamedBox(box);
    }

    private void CommitNamedBox(TextBox box)
    {
        if (_vm == null) return;
        var key = GetPath(NamedBoxes, box);
        if (key == null) return;

        var oldValue = _pendingNamedEdits.TryGetValue(key, out var snapshot) ? snapshot : box.Text ?? string.Empty;
        _pendingNamedEdits.Remove(key);

        var newValue = key == "Text.Content" ? box.Text ?? string.Empty : (TryParseFloat(box.Text, out _) ? box.Text!.Trim() : box.Text ?? string.Empty);
        _vm.CommitNamedProperty(key, oldValue, newValue);
    }

    private void OnShapeTypeDropDownOpened(object? sender, EventArgs e)
    {
        if (_vm?.SelectedLayer == null) return;
        _pendingShapeType = _vm.SelectedLayer.ShapeTypeName;
    }

    private void OnShapeTypeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_vm?.SelectedLayer == null) return;
        if (sender is not ComboBox { SelectedItem: string newType }) return;

        var oldValue = _pendingShapeType ?? newType;
        _pendingShapeType = null;
        _vm.CommitNamedProperty("Shape.ShapeType", oldValue, newType);
    }

    private async void OnReplaceImageClick(object? sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } provider) return;

        try
        {
            var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "画像を選択",
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("画像ファイル")
                    {
                        Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp" }
                    }
                },
                AllowMultiple = false,
            });

            if (files.Count >= 1)
            {
                _vm.RequestReplaceImageMedia(files[0].Path.LocalPath);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"画像選択に失敗しました: {ex.Message}");
        }
    }

    // ---- 共通 ----

    private static string? GetPath((string BoxName, string Path)[] table, Control box)
    {
        var name = box.Name;
        foreach (var (boxName, path) in table)
        {
            if (boxName == name) return path;
        }
        return null;
    }

    private static bool TryParseFloat(string? text, out float value)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            value = 0;
            return false;
        }

        if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return true;
        return float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
    }
}
