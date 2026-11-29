using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using MotionStudio.App.Controls;
using MotionStudio.App.ViewModels;
using System;
using System.Threading.Tasks;

namespace MotionStudio.App.Views;

/// <summary>
/// インスペクター。トランスフォーム (スライダー入力) とレイヤー種別ごとのプロパティを編集する。
/// 数値入力は SliderInput が EditStarted / EditCommitted を通知し、Undo 可能な変更として扱う。
/// </summary>
public partial class InspectorPanel : UserControl
{
    private InspectorViewModel? _vm;
    private string? _pendingTextContent;
    private string? _pendingShapeType;

    public InspectorPanel()
    {
        AvaloniaXamlLoader.Load(this);

        // スライダー入力の開始/確定は各コントロールからバブルアップするのでここで一括受信する。
        AddHandler(SliderInput.EditStartedEvent, OnSliderEditStarted);
        AddHandler(SliderInput.EditCommittedEvent, OnSliderEditCommitted);

        if (this.Get<TextBox>("TextContentBox") is { } contentBox)
        {
            contentBox.GotFocus += OnTextContentGotFocus;
            contentBox.LostFocus += OnTextContentLostFocus;
        }

        if (this.Get<ComboBox>("ShapeTypeBox") is { } shapeTypeBox)
        {
            shapeTypeBox.DropDownOpened += OnShapeTypeDropDownOpened;
            shapeTypeBox.SelectionChanged += OnShapeTypeSelectionChanged;
        }

        if (this.Get<Button>("ReplaceImageButton") is { } replaceImageButton)
        {
            replaceImageButton.Click += OnReplaceImageClick;
        }

        DataContextChanged += (_, _) =>
        {
            _vm = DataContext as InspectorViewModel;
            _pendingTextContent = null;
            _pendingShapeType = null;
        };
    }

    // ---- スライダー入力 (トランスフォーム + レイヤー種別の数値プロパティ) ----

    private void OnSliderEditStarted(object? sender, RoutedEventArgs e)
    {
        if (_vm == null || e.Source is not SliderInput input) return;
        _vm.BeginSliderEdit(input.EditKey);
    }

    private void OnSliderEditCommitted(object? sender, RoutedEventArgs e)
    {
        if (_vm == null || e.Source is not SliderInput input) return;
        _vm.CommitSliderEdit(input.EditKey, input.Value);
    }

    // ---- テキストレイヤーの内容 ----

    private void OnTextContentGotFocus(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedLayer == null) return;
        _pendingTextContent = _vm.SelectedLayer.TextContent;
    }

    private void OnTextContentLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        var oldValue = _pendingTextContent;
        _pendingTextContent = null;
        if (oldValue == null) return;
        _vm.CommitNamedProperty("Text.Content", oldValue, _vm.SelectedLayer?.TextContent ?? string.Empty);
    }

    // ---- 図形種別 ----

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

    // ---- 画像レイヤーの素材差し替え ----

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
}
