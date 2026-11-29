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

    [ObservableProperty]
    private WriteableBitmap? _previewFrame;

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

    private void InvalidatePreview() => PreviewInvalidated?.Invoke(this, EventArgs.Empty);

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

    partial void OnSelectedLayerChanged(LayerViewModel? value)
    {
        // 選択変更は親(MainViewModel)経由でInspectorへ伝播する想定
    }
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
    public bool IsLocked => Model.IsLocked;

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

    // エフェクト一覧
    public ObservableCollection<EffectViewModel> Effects { get; } = new();

    public void AddEffect(Effect effect) => Model.Effects.Add(effect);
}

public sealed class EffectViewModel
{
    public EffectViewModel(Effect effect) => Model = effect;
    public Effect Model { get; }
    public string Name => Model.Name;
    public bool Enabled
    {
        get => Model.Enabled;
        set => Model.Enabled = value;
    }
}
