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
    private string? _pendingPathData;
    private string? _pendingLayerName;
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

        if (this.Get<TextBox>("LayerNameBox") is { } nameBox)
        {
            nameBox.GotFocus += OnLayerNameGotFocus;
            nameBox.LostFocus += OnLayerNameLostFocus;
        }

        if (this.Get<TextBox>("PathDataBox") is { } pathDataBox)
        {
            pathDataBox.GotFocus += OnPathDataGotFocus;
            pathDataBox.LostFocus += OnPathDataLostFocus;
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

        if (this.Get<Button>("ImportSvgPathButton") is { } importSvgButton)
        {
            importSvgButton.Click += OnImportSvgPathClick;
        }

        DataContextChanged += (_, _) =>
        {
            _vm = DataContext as InspectorViewModel;
            _pendingTextContent = null;
            _pendingPathData = null;
            _pendingLayerName = null;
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

    // ---- レイヤー名 ----

    private void OnLayerNameGotFocus(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedLayer == null) return;
        _pendingLayerName = _vm.SelectedLayer.Name;
    }

    private void OnLayerNameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        var oldValue = _pendingLayerName;
        _pendingLayerName = null;
        if (oldValue == null) return;
        _vm.CommitNamedProperty("Layer.Name", oldValue, _vm.SelectedLayer?.Name ?? string.Empty);
    }

    // ---- シェイプのパスデータ (SVG) ----

    private void OnPathDataGotFocus(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedLayer == null) return;
        _pendingPathData = _vm.SelectedLayer.ShapePathData;
    }

    private void OnPathDataLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        var oldValue = _pendingPathData;
        _pendingPathData = null;
        if (oldValue == null) return;
        _vm.CommitNamedProperty("Shape.PathData", oldValue, _vm.SelectedLayer?.ShapePathData ?? string.Empty);
    }

    /// <summary>SVG ファイルから最初の path 要素の d 属性を読み込む。</summary>
    private async void OnImportSvgPathClick(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedLayer == null) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } provider) return;

        try
        {
            var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "SVG を読み込む",
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("SVG ファイル") { Patterns = new[] { "*.svg" } },
                    FilePickerFileTypes.All,
                },
                AllowMultiple = false,
            });

            if (files.Count < 1) return;

            var text = await System.IO.File.ReadAllTextAsync(files[0].Path.LocalPath);
            var pathData = ExtractFirstPathData(text);
            if (string.IsNullOrEmpty(pathData))
            {
                System.Diagnostics.Debug.WriteLine("SVG 内に path 要素が見つかりませんでした。");
                return;
            }

            var oldValue = _vm.SelectedLayer.ShapePathData;
            if (oldValue == pathData) return;
            _vm.CommitNamedProperty("Shape.PathData", oldValue, pathData);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SVG の読み込みに失敗しました: {ex.Message}");
        }
    }

    /// <summary>SVG テキストから最初の &lt;path d="..."&gt; の d 属性を取り出す。</summary>
    private static string? ExtractFirstPathData(string svgText)
    {
        // 軽量な抽出: <path ... d="..."> の d 属性を正規表現で探す。
        var match = System.Text.RegularExpressions.Regex.Match(
            svgText,
            @"<path\b[^>]*?\bd\s*=\s*[""']([^""']+)[""']",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
        return match.Success ? System.Net.WebUtility.HtmlDecode(match.Groups[1].Value).Trim() : null;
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
