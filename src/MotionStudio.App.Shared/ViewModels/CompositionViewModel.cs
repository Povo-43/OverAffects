namespace MotionStudio.App.ViewModels;

using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotionStudio.Core;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Effects;
using MotionStudio.Core.Media;
using MotionStudio.Core.Undo;
using MotionStudio.Rendering.Rendering;
using SkiaSharp;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;

/// <summary>コンポジションを編集するViewModel。レイヤー一覧と選択状態を管理。</summary>
public partial class CompositionViewModel : ObservableObject
{
    private Composition? _model;

    public Composition? Model => _model;

    [ObservableProperty]
    private ObservableCollection<LayerViewModel> _layers = new();

    [ObservableProperty]
    private LayerViewModel? _selectedLayer;

    /// <summary>レイヤーが選択されているか (エフェクトパネルのガイド表示用)。</summary>
    public bool HasSelectedLayer => SelectedLayer != null;

    partial void OnSelectedLayerChanged(LayerViewModel? value)
        => OnPropertyChanged(nameof(HasSelectedLayer));

    [ObservableProperty]
    private WriteableBitmap? _previewFrame;

    /// <summary>再生ヘッドの現在時刻 (ビューアでのキーフレーム追加/ヒットテストに使う)。</summary>
    [ObservableProperty]
    private double _playheadSeconds;

    /// <summary>プレビューの描画に使うレンダラー。</summary>
    public CompositionRenderer? PreviewRenderer { get; set; }

    /// <summary>レイヤーやコンポジション設定が変わり、プレビューの再描画が必要になったときに発火する。</summary>
    public event EventHandler? PreviewInvalidated;

    public string Name => _model?.Name ?? "None";
    public int Width
    {
        get => _model?.Width ?? 0;
        set { if (_model != null) { _model.Width = value; OnPropertyChanged(); InvalidatePreview(); } }
    }
    public int Height
    {
        get => _model?.Height ?? 0;
        set { if (_model != null) { _model.Height = value; OnPropertyChanged(); InvalidatePreview(); } }
    }
    public double FrameRate
    {
        get => _model?.FrameRate.Value ?? 30;
        set { if (_model != null) _model.FrameRate = new FrameRate(value); OnPropertyChanged(); }
    }
    public double DurationSeconds
    {
        get => _model?.Duration.ToSeconds() ?? 0;
        set { if (_model != null) _model.Duration = Time.FromSeconds(value); OnPropertyChanged(); }
    }

    public void SetComposition(Composition comp)
    {
        _model = comp;
        RefreshLayers();
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Width));
        OnPropertyChanged(nameof(Height));
        OnPropertyChanged(nameof(FrameRate));
        OnPropertyChanged(nameof(DurationSeconds));
        InvalidatePreview();
    }

    public void RefreshLayers()
    {
        foreach (var existing in Layers)
            existing.PropertyChanged -= OnLayerPropertyChanged;

        Layers.Clear();
        if (_model == null) return;
        foreach (var layer in _model.Layers)
        {
            var vm = new LayerViewModel(layer);
            vm.PropertyChanged += OnLayerPropertyChanged;
            Layers.Add(vm);
        }
        SelectedLayer = Layers.FirstOrDefault();
        InvalidatePreview();
    }

    private void OnLayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
        => InvalidatePreview();

    /// <summary>プレビューの再描画を要求する。</summary>
    public void InvalidatePreview() => PreviewInvalidated?.Invoke(this, EventArgs.Empty);

    public CompositionViewModel()
    {
        AddEffectCommand = new RelayCommand<string>(RequestAddEffect);
    }

    public IRelayCommand<string> AddEffectCommand { get; }

    // ---- エフェクト操作 (Undo 履歴は MainViewModel 側で管理) ----

    /// <summary>エフェクトの追加/削除/有効トグルを Undo 履歴へ積んでほしい (MainViewModel が処理する)。</summary>
    public event EventHandler<EffectChangeEventArgs>? EffectChangeRequested;

    /// <summary>ビューアでのドラッグ移動が確定した (Undo 対象)。</summary>
    public event EventHandler<LayerVisualChangeEventArgs>? LayerVisualCommitted;

    /// <summary>ビューアからドラッグ移動の確定を通知する (MainViewModel が Undo 履歴へ積む)。</summary>
    public void CommitLayerVisual(Layer layer, AnimatedPropertySnapshot beforeX, AnimatedPropertySnapshot beforeY,
        Vector2 newPosition, Time time)
        => LayerVisualCommitted?.Invoke(this, new LayerVisualChangeEventArgs(layer, beforeX, beforeY, newPosition, time));

    public void RequestAddEffect(string? effectTypeName)
    {
        if (SelectedLayer == null) return;
        if (!Enum.TryParse<EffectType>(effectTypeName, out var type)) return;
        EffectChangeRequested?.Invoke(this, EffectChangeEventArgs.Add(type));
    }

    public void SetEffectEnabled(EffectViewModel effectVm, bool enabled)
    {
        if (effectVm.Enabled == enabled) return;
        var oldEnabled = effectVm.Enabled;
        effectVm.Enabled = enabled;
        OnPropertyChanged(nameof(SelectedLayer));
        EffectChangeRequested?.Invoke(this, EffectChangeEventArgs.SetEnabled(effectVm.Model, oldEnabled));
    }

    public void RequestRemoveEffect(EffectViewModel effectVm)
    {
        if (SelectedLayer == null) return;
        EffectChangeRequested?.Invoke(this, EffectChangeEventArgs.Remove(effectVm.Model));
    }

    // ---- ビューアでのレイヤー選択/移動 ----

    /// <summary>コンポジション座標で最も手前のレイヤーを探す (ビューアのクリック選択用)。</summary>
    public LayerViewModel? FindLayerAt(double compX, double compY)
    {
        if (_model == null) return null;
        var point = new Vector2((float)compX, (float)compY);

        // 手前 (インデックスが大きい) 側から当たり判定する。
        for (var i = _model.Layers.Count - 1; i >= 0; i--)
        {
            var layer = _model.Layers[i];
            if (!layer.Enabled) continue;
            var bounds = GetLocalBounds(layer);
            if (bounds.Width <= 0 || bounds.Height <= 0) continue;
            if (!layer.Transform.GetMatrix().TryInvert(out var inverse)) continue;

            var local = inverse.Transform(point);
            if (local.X >= bounds.X && local.X <= bounds.X + bounds.Width &&
                local.Y >= bounds.Y && local.Y <= bounds.Y + bounds.Height)
            {
                return Layers.FirstOrDefault(vm => vm.Model == layer);
            }
        }
        return null;
    }

    /// <summary>レイヤーコンテンツのローカル座標系での描画範囲。可視コンテンツを持たないレイヤーは負サイズ。</summary>
    public static Avalonia.Rect GetLocalBounds(Layer layer) => layer switch
    {
        ShapeLayer s => new Avalonia.Rect(0, 0, s.SizeX, s.SizeY),
        SolidLayer s => new Avalonia.Rect(0, 0, s.Width, s.Height),
        TextLayer t => new Avalonia.Rect(0, 0, Math.Max(t.Content.Length, 1) * t.FontSize * 0.62f, t.FontSize * 1.25f),
        ImageLayer { Media: ImageMediaSource img } => new Avalonia.Rect(0, 0, img.PixelWidth, img.PixelHeight),
        ImageLayer => new Avalonia.Rect(0, 0, 100, 100), // メディア未解決時のプレースホルダー
        VideoLayer { Media: VideoMediaSource video } => new Avalonia.Rect(0, 0, video.PixelWidth, video.PixelHeight),
        VideoLayer => new Avalonia.Rect(0, 0, 100, 100),
        _ => new Avalonia.Rect(0, 0, -1, -1), // Null / Audio / Adjustment / Composition など
    };

    /// <summary>
    /// 指定時刻のコンポジションを Skia で描画し、プレビュー用ビットマップを更新する。
    /// UI スレッドから呼び出すこと。
    /// </summary>
    public void RenderPreview(Time time)
    {
        if (_model is null || PreviewRenderer is null) return;
        if (_model.Width <= 0 || _model.Height <= 0) return;

        // プレビューは画面表示用なので、長辺 960px に抑えて再生中の負荷を下げる。
        const int maxDimension = 960;
        var longest = Math.Max(_model.Width, _model.Height);
        var scale = longest > maxDimension ? maxDimension / (double)longest : 1.0;
        var width = Math.Max(1, (int)Math.Round(_model.Width * scale));
        var height = Math.Max(1, (int)Math.Round(_model.Height * scale));

        using var image = PreviewRenderer.RenderComposition(_model, time, width, height);
        using var bitmap = SKBitmap.FromImage(image);
        if (bitmap is null) return;

        var frame = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);

        using (var buffer = frame.Lock())
        {
            var rowBytes = width * 4;
            var row = new byte[rowBytes];
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(bitmap.GetPixels() + (y * bitmap.RowBytes), row, 0, rowBytes);
                Marshal.Copy(row, 0, buffer.Address + (y * buffer.RowBytes), rowBytes);
            }
        }

        PreviewFrame = frame;
    }

    public Composition ActiveComposition => _model!;

    public IRelayCommand AddLayerCommand { get; } = null!;
}

/// <summary>レイヤーを編集するViewModel。共通属性とトランスフォームを公開。</summary>
public partial class LayerViewModel : ObservableObject
{
    public Layer Model { get; }

    public LayerViewModel(Layer model)
    {
        Model = model;
        Name = model.Name;

        PositionX = model.Transform.Position.X;
        PositionY = model.Transform.Position.Y;
        ScaleX = model.Transform.Scale.X;
        ScaleY = model.Transform.Scale.Y;
        Rotation = model.Transform.RotationDegrees;
        AnchorX = model.Transform.AnchorPoint.X;
        AnchorY = model.Transform.AnchorPoint.Y;
        Opacity = model.Transform.Opacity;

        // アニメーションカーブをViewModel用にミラー
        PositionXCurve = model.Animation.Curves.GetValueOrDefault("Transform.Position.X", new AnimationCurve());
        PositionYCurve = model.Animation.Curves.GetValueOrDefault("Transform.Position.Y", new AnimationCurve());
        ScaleXCurve = model.Animation.Curves.GetValueOrDefault("Transform.Scale.X", new AnimationCurve());
        ScaleYCurve = model.Animation.Curves.GetValueOrDefault("Transform.Scale.Y", new AnimationCurve());
        RotationCurve = model.Animation.Curves.GetValueOrDefault("Transform.RotationDegrees", new AnimationCurve());
        OpacityCurve = model.Animation.Curves.GetValueOrDefault("Transform.Opacity", new AnimationCurve());

        foreach (var effect in model.Effects)
            CreateEffectViewModel(effect);
    }

    public string Id => Model.Id;

    public string Name
    {
        get => Model.Name;
        set { Model.Name = value; OnPropertyChanged(); }
    }

    public bool Enabled
    {
        get => Model.Enabled;
        set { Model.Enabled = value; OnPropertyChanged(); }
    }

    public bool IsLocked
    {
        get => Model.IsLocked;
        set
        {
            Model.Flags = value ? Model.Flags | LayerFlags.Locked : Model.Flags & ~LayerFlags.Locked;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLocked));
        }
    }

    public float Opacity
    {
        get => Model.Opacity;
        set { Model.Opacity = value; OnPropertyChanged(); }
    }

    public Time StartTime => Model.StartTime;
    public Time EndTime => Model.EndTime;
    public LayerType Type => Model.Type;

    // トランスフォーム (アニメーション適用済みの現在値を取得する場合は Timeline.CurrentTime を使う)
    public float PositionX
    {
        get => Model.Transform.Position.X;
        set { Model.Transform.Position = new Vector2(value, Model.Transform.Position.Y); OnPropertyChanged(); }
    }
    public float PositionY
    {
        get => Model.Transform.Position.Y;
        set { Model.Transform.Position = new Vector2(Model.Transform.Position.X, value); OnPropertyChanged(); }
    }
    public float ScaleX
    {
        get => Model.Transform.Scale.X;
        set { Model.Transform.Scale = new Vector2(value, Model.Transform.Scale.Y); OnPropertyChanged(); }
    }
    public float ScaleY
    {
        get => Model.Transform.Scale.Y;
        set { Model.Transform.Scale = new Vector2(Model.Transform.Scale.X, value); OnPropertyChanged(); }
    }
    public float Rotation
    {
        get => Model.Transform.RotationDegrees;
        set { Model.Transform.RotationDegrees = value; OnPropertyChanged(); }
    }
    public float AnchorX
    {
        get => Model.Transform.AnchorPoint.X;
        set { Model.Transform.AnchorPoint = new Vector2(value, Model.Transform.AnchorPoint.Y); OnPropertyChanged(); }
    }
    public float AnchorY
    {
        get => Model.Transform.AnchorPoint.Y;
        set { Model.Transform.AnchorPoint = new Vector2(Model.Transform.AnchorPoint.X, value); OnPropertyChanged(); }
    }

    // アニメーションカーブ (Graph Editor 用)
    public AnimationCurve PositionXCurve { get; }
    public AnimationCurve PositionYCurve { get; }
    public AnimationCurve ScaleXCurve { get; }
    public AnimationCurve ScaleYCurve { get; }
    public AnimationCurve RotationCurve { get; }
    public AnimationCurve OpacityCurve { get; }

    // ---- レイヤー種別ごとの設定 ----

    public bool IsText => Model is TextLayer;
    public bool IsShape => Model is ShapeLayer;
    public bool IsPathShape => Model is ShapeLayer { ShapeType: ShapeType.Path };
    public bool IsSolid => Model is SolidLayer;
    public bool IsImage => Model is ImageLayer;
    public bool IsVideo => Model is VideoLayer;
    public bool IsAudio => Model is AudioLayer;

    /// <summary>メディアを持つレイヤーの素材名 (未割り当てなら案内文)。</summary>
    public string MediaInfo => Model switch
    {
        ImageLayer { Media: ImageMediaSource img } => img.Name,
        ImageLayer => "未読み込み (下のボタンで画像を選択)",
        VideoLayer { Media: VideoMediaSource video } => video.Name,
        VideoLayer => "未割り当て",
        AudioLayer { Media: AudioMediaSource audio } => audio.Name,
        AudioLayer => "未割り当て",
        _ => string.Empty,
    };

    // テキストレイヤー
    public string TextContent
    {
        get => Model is TextLayer t ? t.Content : string.Empty;
        set { if (Model is TextLayer t) { t.Content = value; OnPropertyChanged(); } }
    }
    public float TextFontSize
    {
        get => Model is TextLayer t ? t.FontSize : 0f;
        set { if (Model is TextLayer t) { t.FontSize = MathF.Max(1f, value); OnPropertyChanged(); } }
    }
    public string TextFillColor
    {
        get => Model is TextLayer t ? t.FillColor : "#FFFFFF";
        set { if (Model is TextLayer t) { t.FillColor = value; OnPropertyChanged(); } }
    }
    public string TextStrokeColor
    {
        get => Model is TextLayer t ? t.StrokeColor ?? "#00000000" : "#00000000";
        set { if (Model is TextLayer t) { t.StrokeColor = value; OnPropertyChanged(); } }
    }
    public float TextStrokeWidth
    {
        get => Model is TextLayer t ? t.StrokeWidth : 0f;
        set { if (Model is TextLayer t) { t.StrokeWidth = MathF.Max(0f, value); OnPropertyChanged(); } }
    }

    // 図形レイヤー
    public string ShapeTypeName
    {
        get => Model is ShapeLayer s ? s.ShapeType.ToString() : ShapeType.Rectangle.ToString();
        set
        {
            if (Model is ShapeLayer s && Enum.TryParse<ShapeType>(value, out var type))
            {
                s.ShapeType = type;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsPathShape));
            }
        }
    }
    public string ShapeFillColor
    {
        get => Model is ShapeLayer s ? s.FillColor : "#007ACC";
        set { if (Model is ShapeLayer s) { s.FillColor = value; OnPropertyChanged(); } }
    }
    public string ShapeStrokeColor
    {
        get => Model is ShapeLayer s ? s.StrokeColor ?? "#00000000" : "#00000000";
        set { if (Model is ShapeLayer s) { s.StrokeColor = value; OnPropertyChanged(); } }
    }
    public float ShapeStrokeWidth
    {
        get => Model is ShapeLayer s ? s.StrokeWidth : 0f;
        set { if (Model is ShapeLayer s) { s.StrokeWidth = MathF.Max(0f, value); OnPropertyChanged(); } }
    }
    public float ShapeSizeX
    {
        get => Model is ShapeLayer s ? s.SizeX : 0f;
        set { if (Model is ShapeLayer s) { s.SizeX = MathF.Max(1f, value); OnPropertyChanged(); } }
    }
    public float ShapeSizeY
    {
        get => Model is ShapeLayer s ? s.SizeY : 0f;
        set { if (Model is ShapeLayer s) { s.SizeY = MathF.Max(1f, value); OnPropertyChanged(); } }
    }
    public float ShapeCornerRadius
    {
        get => Model is ShapeLayer s ? s.CornerRadius : 0f;
        set { if (Model is ShapeLayer s) { s.CornerRadius = MathF.Max(0f, value); OnPropertyChanged(); } }
    }

    /// <summary>Path 形状の SVG パスデータ (d 属性)。</summary>
    public string ShapePathData
    {
        get => Model is ShapeLayer s ? s.PathData : string.Empty;
        set { if (Model is ShapeLayer s) { s.PathData = value; OnPropertyChanged(); } }
    }

    // 単色レイヤー
    public string SolidColorHex
    {
        get => Model is SolidLayer s ? s.Color : "#FFFFFF";
        set { if (Model is SolidLayer s) { s.Color = value; OnPropertyChanged(); } }
    }
    public int SolidWidth
    {
        get => Model is SolidLayer s ? s.Width : 0;
        set { if (Model is SolidLayer s) { s.Width = Math.Max(1, value); OnPropertyChanged(); } }
    }
    public int SolidHeight
    {
        get => Model is SolidLayer s ? s.Height : 0;
        set { if (Model is SolidLayer s) { s.Height = Math.Max(1, value); OnPropertyChanged(); } }
    }

    /// <summary>
    /// 名前経由でレイヤー固有プロパティを設定する (Undo コマンドから再適用するための入口)。
    /// 対応していない名前や値は無視する。
    /// </summary>
    public void ApplyNamedProperty(string propertyKey, string value)
    {
        switch (propertyKey)
        {
            case "Layer.Name": Name = value; break;
            case "Text.Content": TextContent = value; break;
            case "Text.FontSize": if (TryParseFloat(value, out var fontSize)) TextFontSize = fontSize; break;
            case "Text.FillColor": TextFillColor = value; break;
            case "Text.StrokeColor": TextStrokeColor = value; break;
            case "Text.StrokeWidth": if (TryParseFloat(value, out var textStroke)) TextStrokeWidth = textStroke; break;

            case "Shape.ShapeType": ShapeTypeName = value; break;
            case "Shape.FillColor": ShapeFillColor = value; break;
            case "Shape.StrokeColor": ShapeStrokeColor = value; break;
            case "Shape.StrokeWidth": if (TryParseFloat(value, out var shapeStroke)) ShapeStrokeWidth = shapeStroke; break;
            case "Shape.SizeX": if (TryParseFloat(value, out var sizeX)) ShapeSizeX = sizeX; break;
            case "Shape.SizeY": if (TryParseFloat(value, out var sizeY)) ShapeSizeY = sizeY; break;
            case "Shape.CornerRadius": if (TryParseFloat(value, out var corner)) ShapeCornerRadius = corner; break;
            case "Shape.PathData": ShapePathData = value; break;

            case "Solid.Color": SolidColorHex = value; break;
            case "Solid.Width": if (int.TryParse(value, out var solidWidth)) SolidWidth = solidWidth; break;
            case "Solid.Height": if (int.TryParse(value, out var solidHeight)) SolidHeight = solidHeight; break;
        }
    }

    /// <summary>名前経由でレイヤー固有プロパティの現在値を取得する (Undo スナップショット用)。</summary>
    public string GetNamedProperty(string propertyKey) => propertyKey switch
    {
        "Layer.Name" => Name,
        "Text.Content" => TextContent,
        "Text.FontSize" => TextFontSize.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        "Text.FillColor" => TextFillColor,
        "Text.StrokeColor" => TextStrokeColor,
        "Text.StrokeWidth" => TextStrokeWidth.ToString("R", System.Globalization.CultureInfo.InvariantCulture),

        "Shape.ShapeType" => ShapeTypeName,
        "Shape.FillColor" => ShapeFillColor,
        "Shape.StrokeColor" => ShapeStrokeColor,
        "Shape.StrokeWidth" => ShapeStrokeWidth.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        "Shape.SizeX" => ShapeSizeX.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        "Shape.SizeY" => ShapeSizeY.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        "Shape.CornerRadius" => ShapeCornerRadius.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        "Shape.PathData" => ShapePathData,

        "Solid.Color" => SolidColorHex,
        "Solid.Width" => SolidWidth.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "Solid.Height" => SolidHeight.ToString(System.Globalization.CultureInfo.InvariantCulture),

        _ => string.Empty,
    };

    private static bool TryParseFloat(string value, out float result)
        => float.TryParse(value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out result)
           || float.TryParse(value, System.Globalization.NumberStyles.Float,
               System.Globalization.CultureInfo.CurrentCulture, out result);

    // エフェクト一覧
    public ObservableCollection<EffectViewModel> Effects { get; } = new();

    private void CreateEffectViewModel(Effect effect)
    {
        var vm = new EffectViewModel(effect);
        // パラメータ変更をプレビュー再描画へ伝える (全プロパティ変更として通知)。
        vm.Changed += () => OnPropertyChanged(string.Empty);
        Effects.Add(vm);
    }

    public void AddEffect(Effect effect)
    {
        Model.Effects.Add(effect);
        CreateEffectViewModel(effect);
    }

    public void RemoveEffect(Effect effect)
    {
        Model.Effects.Remove(effect);
        var vm = Effects.FirstOrDefault(e => e.Model == effect);
        if (vm != null) Effects.Remove(vm);
    }

    /// <summary>ドラッグ等でモデルを直接書き換えた後にインスペクター表示を同期する。</summary>
    public void RefreshTransformValues()
    {
        OnPropertyChanged(nameof(PositionX));
        OnPropertyChanged(nameof(PositionY));
        OnPropertyChanged(nameof(ScaleX));
        OnPropertyChanged(nameof(ScaleY));
        OnPropertyChanged(nameof(Rotation));
        OnPropertyChanged(nameof(AnchorX));
        OnPropertyChanged(nameof(AnchorY));
        OnPropertyChanged(nameof(Opacity));
    }
}

public sealed class EffectViewModel : ObservableObject
{
    public EffectViewModel(Effect effect)
    {
        Model = effect;
        foreach (var parameter in effect.Parameters)
        {
            Parameters.Add(new EffectParameterViewModel(parameter, () => Changed?.Invoke()));
        }
    }

    public Effect Model { get; }
    public string Name => Model.Name;
    public bool HasParameters => Parameters.Count > 0;

    public ObservableCollection<EffectParameterViewModel> Parameters { get; } = new();

    /// <summary>パラメータが変更された (プレビュー再描画とモデル変更通知のトリガー)。</summary>
    public event Action? Changed;

    public bool Enabled
    {
        get => Model.Enabled;
        set { Model.Enabled = value; OnPropertyChanged(); Changed?.Invoke(); }
    }
}

/// <summary>エフェクトパラメータ 1 つ分の表示モデル (SliderInput にバインドする)。</summary>
public sealed class EffectParameterViewModel : ObservableObject
{
    private readonly EffectParameter _model;
    private readonly Action _notifyChanged;

    public EffectParameterViewModel(EffectParameter model, Action notifyChanged)
    {
        _model = model;
        _notifyChanged = notifyChanged;
    }

    public string DisplayName => _model.DisplayName;
    public double Min => _model.Min;
    public double Max => _model.Max;

    public double Increment
        => _model.ParameterType == ParameterType.Int ? 1 : System.Math.Max((Max - Min) / 200.0, 0.001);

    public string FormatString => _model.ParameterType == ParameterType.Int ? "0" : "0.###";

    public double Value
    {
        get => _model.Value;
        set
        {
            if (System.Math.Abs(_model.Value - value) < 1e-6) return;
            _model.Value = (float)value;
            OnPropertyChanged();
            _notifyChanged();
        }
    }
}

/// <summary>エフェクト操作の種類。</summary>
public enum EffectChangeKind { Add, Remove, SetEnabled }

/// <summary>エフェクトパネルからの変更要求。</summary>
public sealed class EffectChangeEventArgs : EventArgs
{
    private EffectChangeEventArgs(EffectChangeKind kind, EffectType effectType, Effect effect, bool oldEnabled)
    {
        Kind = kind;
        EffectType = effectType;
        Effect = effect;
        OldEnabled = oldEnabled;
    }

    public static EffectChangeEventArgs Add(EffectType type) => new(EffectChangeKind.Add, type, null!, false);
    public static EffectChangeEventArgs Remove(Effect effect) => new(EffectChangeKind.Remove, effect.Type, effect, false);
    public static EffectChangeEventArgs SetEnabled(Effect effect, bool oldEnabled) => new(EffectChangeKind.SetEnabled, effect.Type, effect, oldEnabled);

    public EffectChangeKind Kind { get; }
    public EffectType EffectType { get; }

    /// <summary>Remove/SetEnabled の対象エフェクト。</summary>
    public Effect Effect { get; }

    /// <summary>SetEnabled の変更前状態。</summary>
    public bool OldEnabled { get; }
}

/// <summary>ビューアでのドラッグ移動確定。変更前スナップショットを含む (Undo 用)。</summary>
public sealed class LayerVisualChangeEventArgs : EventArgs
{
    public LayerVisualChangeEventArgs(Layer layer,
        AnimatedPropertySnapshot beforeX, AnimatedPropertySnapshot beforeY,
        Vector2 newPosition, Time time)
    {
        Layer = layer;
        BeforeX = beforeX;
        BeforeY = beforeY;
        NewPosition = newPosition;
        Time = time;
    }

    public Layer Layer { get; }
    public AnimatedPropertySnapshot BeforeX { get; }
    public AnimatedPropertySnapshot BeforeY { get; }
    public Vector2 NewPosition { get; }
    public Time Time { get; }
}
