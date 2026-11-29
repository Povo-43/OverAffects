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
        AddKeyframeAtPlayheadCommand = new RelayCommand(OnAddKeyframeAtPlayhead);
        RemoveKeyframeCommand = new RelayCommand<KeyframeViewModel>(OnRemoveKeyframe);
        RemoveSelectedKeyframeCommand = new RelayCommand(OnRemoveSelectedKeyframe);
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
    public IRelayCommand AddKeyframeAtPlayheadCommand { get; }
    public IRelayCommand<KeyframeViewModel> RemoveKeyframeCommand { get; }
    public IRelayCommand RemoveSelectedKeyframeCommand { get; }
    public IRelayCommand<KeyframeMoveArgs> MoveKeyframeCommand { get; }
    public IRelayCommand<string> SetInterpolationCommand { get; }

    /// <summary>キーフレーム操作を Undo 履歴へ積んでほしい (MainViewModel が処理する)。</summary>
    public event EventHandler<KeyframeChangeEventArgs>? KeyframeChangeRequested;

    /// <summary>モデル側の変更を表示へ反映し直す。</summary>
    public void RefreshDisplay()
    {
        foreach (var curve in Curves)
            curve.RefreshKeyframes();
    }

    /// <summary>ビュー (GraphEditorView) からキーフレーム変更要求を上げる。</summary>
    public void RequestKeyframeChange(KeyframeChangeEventArgs args)
        => KeyframeChangeRequested?.Invoke(this, args);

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
        // 再生タイマーはスレッドプールで発火するため、UI への反映は UI スレッドへ合流させる。
        Avalonia.Threading.Dispatcher.UIThread.Post(() => PlayheadSeconds = time.ToSeconds());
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
        KeyframeChangeRequested?.Invoke(this, KeyframeChangeEventArgs.Add(SelectedCurve.PropertyPath, time, currentValue));
    }

    private void OnAddKeyframeAtPlayhead() => OnAddKeyframe(PlayheadSeconds);

    private void OnRemoveKeyframe(KeyframeViewModel? keyframe)
    {
        if (keyframe == null || SelectedCurve == null) return;
        // Keyframe は値型のため default との比較ではなく時刻一致で探す。
        if (!SelectedCurve.Curve.Keys.Any(k => k.Time == keyframe.Time)) return;
        var key = SelectedCurve.Curve.Keys.First(k => k.Time == keyframe.Time);
        KeyframeChangeRequested?.Invoke(this, KeyframeChangeEventArgs.Remove(SelectedCurve.PropertyPath, key));
    }

    private void OnRemoveSelectedKeyframe()
        => OnRemoveKeyframe(SelectedCurve?.SelectedKeyframe);

    private void OnMoveKeyframe(KeyframeMoveArgs? args)
    {
        if (args == null || SelectedCurve == null) return;

        if (!SelectedCurve.Curve.Keys.Any(k => k.Time == args.OldTime)) return;
        var oldKey = SelectedCurve.Curve.Keys.First(k => k.Time == args.OldTime);
        KeyframeChangeRequested?.Invoke(this, KeyframeChangeEventArgs.Move(
            SelectedCurve.PropertyPath, oldKey, new Keyframe(args.NewTime, args.Value, oldKey.Interpolation)));
    }

    private void OnSetInterpolation(string? interpolationName)
    {
        if (SelectedCurve == null || SelectedCurve.SelectedKeyframe == null) return;
        if (!Enum.TryParse<Interpolation>(interpolationName, true, out var interp)) return;

        var targetTime = SelectedCurve.SelectedKeyframe.Time;
        if (!SelectedCurve.Curve.Keys.Any(k => k.Time == targetTime)) return;
        var oldKey = SelectedCurve.Curve.Keys.First(k => k.Time == targetTime);
        if (oldKey.Interpolation == interp) return;

        KeyframeChangeRequested?.Invoke(this, KeyframeChangeEventArgs.ChangeInterpolation(
            SelectedCurve.PropertyPath, oldKey, oldKey with { Interpolation = interp }));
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

/// <summary>キーフレーム操作の種類。</summary>
public enum GraphKeyframeChangeKind { Add, Remove, Move, Interpolation }

/// <summary>グラフエディターからのキーフレーム変更要求。</summary>
public sealed class KeyframeChangeEventArgs : EventArgs
{
    private KeyframeChangeEventArgs(GraphKeyframeChangeKind kind, string propertyPath,
        Keyframe key, Time newTime, Keyframe? oldKey)
    {
        Kind = kind;
        PropertyPath = propertyPath;
        Key = key;
        NewTime = newTime;
        OldKey = oldKey;
    }

    public static KeyframeChangeEventArgs Add(string propertyPath, Time time, float value)
        => new(GraphKeyframeChangeKind.Add, propertyPath, new Keyframe(time, value, Interpolation.Linear), default, null);

    public static KeyframeChangeEventArgs Remove(string propertyPath, Keyframe key)
        => new(GraphKeyframeChangeKind.Remove, propertyPath, key, default, null);

    public static KeyframeChangeEventArgs Move(string propertyPath, Keyframe oldKey, Keyframe newKey)
        => new(GraphKeyframeChangeKind.Move, propertyPath, newKey, newKey.Time, oldKey);

    public static KeyframeChangeEventArgs ChangeInterpolation(string propertyPath, Keyframe oldKey, Keyframe newKey)
        => new(GraphKeyframeChangeKind.Interpolation, propertyPath, newKey, newKey.Time, oldKey);

    public GraphKeyframeChangeKind Kind { get; }
    public string PropertyPath { get; }

    /// <summary>適用するキーフレーム (Add: 新規 / Remove: 削除対象 / Move・補間: 変更後)。</summary>
    public Keyframe Key { get; }

    /// <summary>Move の移動先時間。</summary>
    public Time NewTime { get; }

    /// <summary>Move・補間変更前のキーフレーム。</summary>
    public Keyframe? OldKey { get; }
}
