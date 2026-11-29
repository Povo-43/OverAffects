namespace MotionStudio.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotionStudio.Core;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Timeline;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia;
using Avalonia.Media;

/// <summary>グラフエディターのViewModel。アニメーションカーブの編集を行う。</summary>
public partial class GraphEditorViewModel : ObservableObject
{
    private TimelineEngine _engine;
    private LayerViewModel? _selectedLayer;

    public GraphEditorViewModel(TimelineEngine engine)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));

        Curves = new ObservableCollection<CurveViewModel>();
        SelectedCurveCommand = new RelayCommand<CurveViewModel>(OnSelectedCurve);
        AddKeyframeCommand = new RelayCommand<double>(OnAddKeyframe);
        RemoveKeyframeCommand = new RelayCommand<KeyframeViewModel>(OnRemoveKeyframe);
        MoveKeyframeCommand = new RelayCommand<KeyframeMoveArgs>(OnMoveKeyframe);
        SetInterpolationCommand = new RelayCommand<string>(OnSetInterpolation);

        _engine.CurrentTimeChanged += OnCurrentTimeChanged;
    }

    public ObservableCollection<CurveViewModel> Curves { get; }

    [ObservableProperty]
    private CurveViewModel? _selectedCurve;

    [ObservableProperty]
    private double _playheadSeconds;

    public IRelayCommand<CurveViewModel> SelectedCurveCommand { get; }
    public IRelayCommand<double> AddKeyframeCommand { get; }
    public IRelayCommand<KeyframeViewModel> RemoveKeyframeCommand { get; }
    public IRelayCommand<KeyframeMoveArgs> MoveKeyframeCommand { get; }
    public IRelayCommand<string> SetInterpolationCommand { get; }

    public void BindLayer(LayerViewModel? layerVm)
    {
        _selectedLayer = layerVm;
        Curves.Clear();

        if (layerVm == null) return;

        // アニメーションカーブをミラー表示
        var curvesToBind = new Dictionary<string, AnimationCurve>();
        foreach (var kvp in layerVm.Model.Animation.Curves)
            curvesToBind[kvp.Key] = kvp.Value;

        foreach (var kvp in curvesToBind)
        {
            var cvm = new CurveViewModel(kvp.Key, kvp.Value);
            Curves.Add(cvm);
        }

        SelectedCurve = Curves.FirstOrDefault();
    }

    public void BindEngine(TimelineEngine engine)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _engine.CurrentTimeChanged += OnCurrentTimeChanged;
        PlayheadSeconds = _engine.CurrentTime.ToSeconds();
    }

    private void OnCurrentTimeChanged(object? sender, Time time)
    {
        PlayheadSeconds = time.ToSeconds();
    }

    private void OnSelectedCurve(CurveViewModel? curve)
    {
        SelectedCurve = curve;
    }

    private void OnAddKeyframe(double timeSeconds)
    {
        if (SelectedCurve == null) return;

        var time = Time.FromSeconds(timeSeconds);
        var currentValue = SelectedCurve.Curve.Evaluate(time);

        var keyframe = new Keyframe(time, currentValue, Interpolation.Linear);
        SelectedCurve.Curve.Add(keyframe);
        SelectedCurve.RefreshKeyframes();
    }

    private void OnRemoveKeyframe(KeyframeViewModel? keyframe)
    {
        if (keyframe == null || SelectedCurve == null) return;

        SelectedCurve.Curve.RemoveAt(keyframe.Time);
        SelectedCurve.RefreshKeyframes();
    }

    private void OnMoveKeyframe(KeyframeMoveArgs? args)
    {
        if (args == null || SelectedCurve == null) return;

        // 古いキーフレームを削除して新しい位置に追加
        SelectedCurve.Curve.RemoveAt(args.OldTime);
        var existing = SelectedCurve.Curve.Keys.FirstOrDefault(k => k.Time == args.NewTime);
        var keyframe = new Keyframe(args.NewTime, args.Value, existing.Interpolation);
        SelectedCurve.Curve.Add(keyframe);
        SelectedCurve.RefreshKeyframes();
    }

    private void OnSetInterpolation(string? interpolationName)
    {
        if (SelectedCurve == null || SelectedCurve.SelectedKeyframe == null) return;

        if (!Enum.TryParse<Interpolation>(interpolationName, true, out var interp)) return;

        var keyframe = SelectedCurve.Curve.Keys.FirstOrDefault(k => k.Time == SelectedCurve.SelectedKeyframe.Time);
        if (keyframe.Time != default(Time) || keyframe.Value != default(float))
        {
            // Keyframeはrecord structなので置き換え
            var updated = keyframe with { Interpolation = interp };
            // List<Keyframe> に直接置き換えはできないため、削除して再追加
            SelectedCurve.Curve.RemoveAt(keyframe.Time);
            SelectedCurve.Curve.Add(updated);
            SelectedCurve.RefreshKeyframes();
        }
    }
}

/// <summary>アニメーションカーブの表示モデル。</summary>
public sealed partial class CurveViewModel : ObservableObject
{
    public string PropertyPath { get; }
    public AnimationCurve Curve { get; }

    private readonly ObservableCollection<KeyframeViewModel> _keyframes = new();
    public IReadOnlyList<KeyframeViewModel> Keyframes => _keyframes;

    [ObservableProperty]
    private KeyframeViewModel? _selectedKeyframe;

    public CurveViewModel(string propertyPath, AnimationCurve curve)
    {
        PropertyPath = propertyPath;
        Curve = curve;
        RefreshKeyframes();
    }

    public void RefreshKeyframes()
    {
        _keyframes.Clear();
        foreach (var k in Curve.Keys.OrderBy(k => k.Time))
            _keyframes.Add(new KeyframeViewModel(k));
        SelectedKeyframe = _keyframes.FirstOrDefault();
    }

    public string DisplayName => PropertyPath.Replace("Transform.", string.Empty);
}

/// <summary>キーフレームの表示モデル。</summary>
public sealed class KeyframeViewModel : ObservableObject
{
    public KeyframeViewModel(Keyframe keyframe)
    {
        _keyframe = keyframe;
    }

    private readonly Keyframe _keyframe;

    public Time Time => _keyframe.Time;
    public double TimeSeconds => _keyframe.Time.ToSeconds();
    public float Value => _keyframe.Value;
    public Interpolation Interpolation => _keyframe.Interpolation;
}

/// <summary>キーフレーム移動時の引数。</summary>
public sealed class KeyframeMoveArgs
{
    public Time OldTime { get; init; }
    public Time NewTime { get; init; }
    public float Value { get; init; }
}
