using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using MotionStudio.App.ViewModels;
using MotionStudio.Core;
using MotionStudio.Core.Animation;
using System;
using System.Globalization;

namespace MotionStudio.App.Views;

/// <summary>
/// インスペクター。テキスト入力の確定 (フォーカス喪失 / Enter) を
/// Undo 可能なプロパティ変更として ViewModel へ通知する。
/// </summary>
public partial class InspectorPanel : UserControl
{
    /// <summary>TextBox 名 → プロパティパス。</summary>
    private static readonly (string BoxName, string PropertyPath)[] EditableBoxes =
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

    private InspectorViewModel? _vm;
    private TextBox? _activeBox;

    public InspectorPanel()
    {
        AvaloniaXamlLoader.Load(this);

        foreach (var (boxName, _) in EditableBoxes)
        {
            if (this.Find<TextBox>(boxName) is not { } box) continue;
            box.GotFocus += OnEditBoxGotFocus;
            box.LostFocus += OnEditBoxLostFocus;
            box.KeyDown += OnEditBoxKeyDown;
        }

        DataContextChanged += (_, _) =>
        {
            _vm = DataContext as InspectorViewModel;
            _activeBox = null;
        };
    }

    private void OnEditBoxGotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || _vm == null) return;
        var path = GetPropertyPath(box);
        if (path == null) return;

        _activeBox = box;
        _vm.BeginPropertyEdit(path, Time.FromSeconds(_vm.PlayheadSeconds));
    }

    private void OnEditBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box) return;
        if (e.Key != Key.Enter) return;

        e.Handled = true;
        CommitIfChanged(box);
        // 次の入力欄へフォーカスを進める (After Effects 風)。
        MoveFocusNext(box);
    }

    private void OnEditBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box) return;
        CommitIfChanged(box);
    }

    private void CommitIfChanged(TextBox box)
    {
        if (_vm == null) return;
        var path = GetPropertyPath(box);
        if (path == null) return;

        _activeBox = null;

        if (!TryParseFloat(box.Text, out var value))
        {
            _vm.CancelPropertyEdit(path);
            return;
        }

        _vm.CommitPropertyEdit(path, value, Time.FromSeconds(_vm.PlayheadSeconds));
    }

    private void MoveFocusNext(TextBox current)
    {
        for (var i = 0; i < EditableBoxes.Length; i++)
        {
            if (EditableBoxes[i].BoxName != current.Name) continue;
            if (i + 1 < EditableBoxes.Length && this.Find<TextBox>(EditableBoxes[i + 1].BoxName) is { } next)
            {
                next.Focus();
            }
            break;
        }
    }

    private static string? GetPropertyPath(TextBox box)
    {
        var name = box.Name;
        foreach (var (boxName, path) in EditableBoxes)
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
