namespace MotionStudio.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotionStudio.Core;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Media;
using MotionStudio.Core.Timeline;
using MotionStudio.Core.Undo;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using MotionStudio.Core.Animation;

/// <summary>タイムライン・再生ヘッドのViewModel。</summary>
public partial class TimelineViewModel : ObservableObject
{
    private TimelineEngine? _engine;
    private Layer? _selectedLayerModel;

    /// <summary>1レイヤー行の高さ (px)。</summary>
    public const double RowHeight = 34;
    /// <summary>ルーラーの高さ (px)。</summary>
    public const double RulerHeight = 22;

    [ObservableProperty]
    private double _currentTimeSeconds;

    [ObservableProperty]
    private double _durationSeconds;

    [ObservableProperty]
    private bool _isPlaying;

    [ObservableProperty]
    private double _playheadX;

    [ObservableProperty]
    private float[]? _waveformData;

    [ObservableProperty]
    private double _pixelsPerSecond = 100.0;

    public ObservableCollection<TimelineLayerViewModel> TimelineLayers { get; } = new();
    public List<TimeRulerMark> TimeRulerMarks { get; } = new();

    public double RulerWidth => _engine?.Composition.Duration.ToSeconds() * PixelsPerSecond ?? 400;

    public TimelineLayerViewModel? SelectedTimelineLayer => TimelineLayers.FirstOrDefault(l => l.IsSelected);

    public IRelayCommand PlayCommand { get; }
    public IRelayCommand PauseCommand { get; }
    public IRelayCommand StopCommand { get; }
    public IRelayCommand TogglePlayCommand { get; }
    public IRelayCommand NextFrameCommand { get; }
    public IRelayCommand PreviousFrameCommand { get; }
    public IRelayCommand<double> SeekCommand { get; }
    public IRelayCommand ZoomInCommand { get; }
    public IRelayCommand ZoomOutCommand { get; }
    public IRelayCommand SplitSelectedCommand { get; }
    public IRelayCommand DuplicateSelectedCommand { get; }
    public IRelayCommand DeleteSelectedCommand { get; }

    /// <summary>タイムライン上でレイヤーが選択された (UI から)。</summary>
    public event EventHandler<Layer?>? SelectedLayerChanged;

    /// <summary>ドラッグでレイヤーの開始/終了時間が確定した (Undo 対象)。</summary>
    public event EventHandler<LayerTimelineChangeEventArgs>? LayerTimeCommitted;

    /// <summary>タイムライン上でキーフレームが移動された (Undo 対象)。</summary>
    public event EventHandler<KeyframesMoveEventArgs>? KeyframesMoveCommitted;

    /// <summary>タイムライン上でキーフレームの削除が要求された (Undo 対象)。</summary>
    public event EventHandler<KeyframesDeleteEventArgs>? KeyframesDeleteRequested;

    /// <summary>行頭チップからのレイヤー状態 (表示/ロック) トグル要求。</summary>
    public event EventHandler<LayerToggleEventArgs>? LayerToggleRequested;

    /// <summary>プレビュー音声の開始/停止要求 (MainViewModel が AudioPreviewPlayer を操作する)。</summary>
    public event EventHandler<AudioPlaybackRequestEventArgs>? AudioPlaybackRequested;

    /// <summary>選択レイヤーを再生ヘッドで分割してほしい。</summary>
    public event EventHandler? SplitRequested;

    /// <summary>選択レイヤーを複製してほしい。</summary>
    public event EventHandler? DuplicateRequested;

    /// <summary>選択レイヤーを削除してほしい。</summary>
    public event EventHandler? DeleteRequested;

    public TimelineViewModel()
    {
        PlayCommand = new RelayCommand(OnPlay);
        PauseCommand = new RelayCommand(OnPause);
        StopCommand = new RelayCommand(OnStop);
        TogglePlayCommand = new RelayCommand(OnTogglePlay);
        NextFrameCommand = new RelayCommand(OnNextFrame);
        PreviousFrameCommand = new RelayCommand(OnPreviousFrame);
        SeekCommand = new RelayCommand<double>(OnSeek);
        ZoomInCommand = new RelayCommand(OnZoomIn);
        ZoomOutCommand = new RelayCommand(OnZoomOut);
        SplitSelectedCommand = new RelayCommand(OnSplitSelected);
        DuplicateSelectedCommand = new RelayCommand(OnDuplicateSelected);
        DeleteSelectedCommand = new RelayCommand(OnDeleteSelected);
    }

    public void SetComposition(MotionStudio.Core.Composition comp)
    {
        DurationSeconds = comp.Duration.ToSeconds();
        OnPropertyChanged(nameof(DurationSeconds));
        BuildRulerMarks(comp);
    }

    public void BindEngine(TimelineEngine engine)
    {
        _engine = engine;
        // 再生タイマーはスレッドプールで発火するため、UI への反映は UI スレッドへ合流させる。
        engine.CurrentTimeChanged += (_, t) =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                CurrentTimeSeconds = t.ToSeconds();
                UpdatePlayheadX();
            });
        };
        engine.StateChanged += (_, state) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                IsPlaying = state == PlaybackState.Playing;
                RaiseAudioPlayback();
            });
        DurationSeconds = engine.Composition.Duration.ToSeconds();
        OnPropertyChanged(nameof(DurationSeconds));
        IsPlaying = engine.State == PlaybackState.Playing;
        BuildRulerMarks(engine.Composition);
        RefreshLayers();
    }

    /// <summary>コンポジションのレイヤー一覧からタイムライン表示を作り直す。</summary>
    public void RefreshLayers()
    {
        if (_engine == null) return;

        TimelineLayers.Clear();
        var index = 0;
        foreach (var layer in _engine.Composition.Layers)
        {
            TimelineLayers.Add(new TimelineLayerViewModel(layer)
            {
                LeftPx = layer.StartTime.ToSeconds() * PixelsPerSecond,
                WidthPx = Math.Max(3, (layer.EndTime.ToSeconds() - layer.StartTime.ToSeconds()) * PixelsPerSecond),
                TopPx = index * RowHeight,
                IsSelected = ReferenceEquals(layer, _selectedLayerModel),
            });
            index++;
        }
    }

    /// <summary>ズーム倍率が変わったので表示位置を作り直す。</summary>
    public void RefreshLayerPositions()
    {
        foreach (var item in TimelineLayers)
        {
            item.LeftPx = item.StartSeconds * PixelsPerSecond;
            item.WidthPx = Math.Max(3, item.DurationSeconds * PixelsPerSecond);
        }
    }

    /// <summary>UI 側からの選択状態を反映する (選択イベントは発火させない)。</summary>
    public void SetSelectedLayer(Layer? layer)
    {
        _selectedLayerModel = layer;
        foreach (var item in TimelineLayers)
            item.IsSelected = ReferenceEquals(item.Layer, layer);
    }

    /// <summary>トラックの空き領域クリックで選択を解除する。</summary>
    public void ClearSelection()
    {
        SetSelectedLayer(null);
        SelectedLayerChanged?.Invoke(this, null);
    }

    /// <summary>コンポジションのフレームレート (スナップ用)。</summary>
    public double FramesPerSecond => _engine?.Composition.FrameRate.Value ?? 30.0;

    /// <summary>ルーラー/トラック上のピクセル位置へ再生ヘッドを移動する。</summary>
    public void SeekToPixel(double pixelX)
        => OnSeek(Math.Max(0, pixelX / PixelsPerSecond));

    partial void OnPixelsPerSecondChanged(double value)
    {
        OnPropertyChanged(nameof(RulerWidth));
        if (_engine != null) BuildRulerMarks(_engine.Composition);
        RefreshLayerPositions();
    }

    private void BuildRulerMarks(MotionStudio.Core.Composition comp)
    {
        TimeRulerMarks.Clear();

        // 目盛りはズームに応じて 0.1/0.25/0.5/1/2/5/10/30/60 秒のきりの良い間隔にする。
        var totalSec = comp.Duration.ToSeconds();
        var targetPx = 70.0;
        var rawStep = targetPx / PixelsPerSecond;
        var step = new[] { 0.1, 0.25, 0.5, 1.0, 2.0, 5.0, 10.0, 30.0, 60.0 }.First(s => s >= rawStep);

        for (double t = 0; t <= totalSec + 1e-9; t += step)
        {
            var isMajor = Math.Abs(t % (step * 2)) < 1e-9 || step >= 1.0;
            TimeRulerMarks.Add(new TimeRulerMark(Math.Round(t, 4), t * PixelsPerSecond, isMajor));
        }
    }

    private void UpdatePlayheadX()
    {
        if (_engine == null) return;
        PlayheadX = _engine.CurrentTime.ToSeconds() * PixelsPerSecond;
    }

    public void Play()
    {
        if (_engine == null) return;
        if (_engine.State == PlaybackState.Playing) return;
        _engine.Play();
    }

    public void Pause()
    {
        if (_engine == null) return;
        _engine.Pause();
    }

    public void Stop()
    {
        if (_engine == null) return;
        _engine.Stop();
        CurrentTimeSeconds = 0;
        UpdatePlayheadX();
    }

    public void TogglePlay()
    {
        if (_engine == null) return;
        if (_engine.State == PlaybackState.Playing) _engine.Pause();
        else _engine.Play();
    }

    private void OnPlay() => Play();
    private void OnPause() => Pause();
    private void OnStop() => Stop();
    private void OnTogglePlay() => TogglePlay();

    private void OnNextFrame()
    {
        if (_engine == null) return;
        _engine.NextFrame();
        CurrentTimeSeconds = _engine.CurrentTime.ToSeconds();
        UpdatePlayheadX();
    }

    private void OnPreviousFrame()
    {
        if (_engine == null) return;
        _engine.PreviousFrame();
        CurrentTimeSeconds = _engine.CurrentTime.ToSeconds();
        UpdatePlayheadX();
    }

    private void OnSeek(double seconds)
    {
        if (_engine == null) return;
        var clamped = Math.Clamp(seconds, 0, DurationSeconds > 0 ? DurationSeconds : seconds);
        _engine.Seek(Time.FromSeconds(clamped));
        CurrentTimeSeconds = clamped;
        UpdatePlayheadX();
        RaiseAudioPlayback();
    }

    private void OnZoomIn() => PixelsPerSecond = Math.Clamp(PixelsPerSecond * 1.25, 10, 2000);
    private void OnZoomOut() => PixelsPerSecond = Math.Clamp(PixelsPerSecond / 1.25, 10, 2000);

    private void OnSplitSelected() => SplitRequested?.Invoke(this, EventArgs.Empty);
    private void OnDuplicateSelected() => DuplicateRequested?.Invoke(this, EventArgs.Empty);
    private void OnDeleteSelected() => DeleteRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>タイムラインのドラッグ操作でレイヤー選択を更新する。</summary>
    public void SelectLayer(TimelineLayerViewModel item)
    {
        foreach (var other in TimelineLayers)
            other.IsSelected = ReferenceEquals(other, item);

        _selectedLayerModel = item.Layer;
        SelectedLayerChanged?.Invoke(this, item.Layer);
    }

    /// <summary>ドラッグ中の時間変更を即時モデルへ反映する (確定時に LayerTimeCommitted を発火)。</summary>
    public void CommitLayerTime(TimelineLayerViewModel item, Time oldStart, Time oldEnd, Time newStart, Time newEnd)
    {
        item.Layer.StartTime = newStart;
        item.Layer.EndTime = newEnd;
        item.StartSeconds = newStart.ToSeconds();
        item.EndSeconds = newEnd.ToSeconds();
        item.LeftPx = newStart.ToSeconds() * PixelsPerSecond;
        item.WidthPx = Math.Max(3, (newEnd.ToSeconds() - newStart.ToSeconds()) * PixelsPerSecond);
        LayerTimeCommitted?.Invoke(this, new LayerTimelineChangeEventArgs(item.Layer, oldStart, oldEnd, newStart, newEnd));
    }

    /// <summary>タイムライン上のキーフレーム移動を確定する (MainViewModel が Undo 履歴へ積む)。</summary>
    public void CommitKeyframeMove(Layer layer, Time oldTime, Time newTime)
        => KeyframesMoveCommitted?.Invoke(this, new KeyframesMoveEventArgs(layer, oldTime, newTime));

    /// <summary>タイムライン上のキーフレーム削除を要求する (MainViewModel が Undo 履歴へ積む)。</summary>
    public void RequestKeyframeDelete(Layer layer, Time time)
        => KeyframesDeleteRequested?.Invoke(this, new KeyframesDeleteEventArgs(layer, time));

    /// <summary>行頭チップからのレイヤー状態トグルを要求する (MainViewModel が適用する)。</summary>
    public void RequestLayerToggle(Layer layer, bool toggleVisibility)
        => LayerToggleRequested?.Invoke(this, new LayerToggleEventArgs(layer, toggleVisibility));

    /// <summary>再生状態とアクティブな音声レイヤーから音声再生の開始/停止を要求する。</summary>
    private void RaiseAudioPlayback()
    {
        if (_engine == null) return;

        if (!_engine.IsPlaying)
        {
            AudioPlaybackRequested?.Invoke(this, new AudioPlaybackRequestEventArgs(null, Time.Zero, 1f));
            return;
        }

        var time = _engine.CurrentTime;
        AudioLayer? audioLayer = null;
        foreach (var item in TimelineLayers)
        {
            if (item.Layer is AudioLayer audio
                && audio.Enabled
                && audio.Media is AudioMediaSource
                && audio.StartTime <= time
                && time < audio.EndTime)
            {
                audioLayer = audio;
                break;
            }
        }

        if (audioLayer?.Media is not AudioMediaSource source)
        {
            AudioPlaybackRequested?.Invoke(this, new AudioPlaybackRequestEventArgs(null, Time.Zero, 1f));
            return;
        }

        // コンポジション時刻 → メディア上の時刻へ変換して再生開始。
        var mediaStart = time - audioLayer.StartTime;
        AudioPlaybackRequested?.Invoke(this, new AudioPlaybackRequestEventArgs(
            source.FilePath, mediaStart, Math.Clamp(audioLayer.Volume, 0f, 1f)));
    }
}

/// <summary>タイムライン上の1レイヤー表示。</summary>
public partial class TimelineLayerViewModel : ObservableObject
{
    public TimelineLayerViewModel(MotionStudio.Core.Layers.Layer layer)
    {
        Layer = layer;
        Name = layer.Name;
        StartSeconds = layer.StartTime.ToSeconds();
        EndSeconds = layer.EndTime.ToSeconds();
        ColorHex = LayerColor.For(layer.Type);
        KindName = layer.Type.ToString();
    }

    public MotionStudio.Core.Layers.Layer Layer { get; }
    public string Name { get; }
    public string ColorHex { get; }
    public string KindName { get; }

    public double StartSeconds { get; set; }
    public double EndSeconds { get; set; }
    public double DurationSeconds => EndSeconds - StartSeconds;

    [ObservableProperty] private double _leftPx;
    [ObservableProperty] private double _widthPx;
    [ObservableProperty] private double _topPx;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>レイヤー種別ごとのトラック色。</summary>
public static class LayerColor
{
    public static string For(LayerType type) => type switch
    {
        LayerType.Video => "#8A5CF6",
        LayerType.Audio => "#3FB950",
        LayerType.Image => "#2F81F7",
        LayerType.Text => "#E3B341",
        LayerType.Shape => "#39C5CF",
        LayerType.Solid => "#6E7681",
        LayerType.Null => "#A9A9A9",
        LayerType.Composition => "#DB61A2",
        LayerType.Adjustment => "#F0883E",
        _ => "#6E7681",
    };
}

/// <summary>時間ルーラーの目盛り。</summary>
public sealed class TimeRulerMark
{
    public TimeRulerMark(double seconds, double position, bool isMajor)
    {
        Seconds = seconds;
        Position = position;
        IsMajor = isMajor;
        Label = isMajor ? seconds.ToString("F1") : string.Empty;
    }

    public double Seconds { get; }
    public double Position { get; }
    public bool IsMajor { get; }
    public string Label { get; }
}

/// <summary>レイヤーの時間変更確定イベント。</summary>
public sealed class LayerTimelineChangeEventArgs : EventArgs
{
    public LayerTimelineChangeEventArgs(Layer layer, Time oldStart, Time oldEnd, Time newStart, Time newEnd)
    {
        Layer = layer;
        OldStart = oldStart;
        OldEnd = oldEnd;
        NewStart = newStart;
        NewEnd = newEnd;
    }

    public Layer Layer { get; }
    public Time OldStart { get; }
    public Time OldEnd { get; }
    public Time NewStart { get; }
    public Time NewEnd { get; }
}

/// <summary>タイムライン上のキーフレーム移動確定イベント (同一時刻の全キーが対象)。</summary>
public sealed class KeyframesMoveEventArgs : EventArgs
{
    public KeyframesMoveEventArgs(Layer layer, Time oldTime, Time newTime)
    {
        Layer = layer;
        OldTime = oldTime;
        NewTime = newTime;
    }

    public Layer Layer { get; }
    public Time OldTime { get; }
    public Time NewTime { get; }
}

/// <summary>タイムライン上のキーフレーム削除要求イベント (同一時刻の全キーが対象)。</summary>
public sealed class KeyframesDeleteEventArgs : EventArgs
{
    public KeyframesDeleteEventArgs(Layer layer, Time time)
    {
        Layer = layer;
        Time = time;
    }

    public Layer Layer { get; }
    public Time Time { get; }
}

/// <summary>行頭チップからのレイヤー状態トグル要求イベント。</summary>
public sealed class LayerToggleEventArgs : EventArgs
{
    public LayerToggleEventArgs(Layer layer, bool toggleVisibility)
    {
        Layer = layer;
        ToggleVisibility = toggleVisibility;
    }

    public Layer Layer { get; }

    /// <summary>true なら表示/非表示、false ならロック/解除を切り替える。</summary>
    public bool ToggleVisibility { get; }
}

/// <summary>プレビュー音声の再生要求。FilePath が null の場合は停止。</summary>
public sealed class AudioPlaybackRequestEventArgs : EventArgs
{
    public AudioPlaybackRequestEventArgs(string? filePath, Time mediaStart, float volume)
    {
        FilePath = filePath;
        MediaStart = mediaStart;
        Volume = volume;
    }

    /// <summary>再生する音声ファイル。null は停止を表す。</summary>
    public string? FilePath { get; }

    /// <summary>メディア上の開始時刻。</summary>
    public Time MediaStart { get; }

    /// <summary>音量 (0..1)。</summary>
    public float Volume { get; }
}

/// <summary>インスペクターでのプロパティ編集確定。変更前スナップショットを含む (Undo 用)。</summary>
public sealed class PropertyEditEventArgs : EventArgs
{
    public PropertyEditEventArgs(string propertyPath, AnimatedPropertySnapshot before, float newValue)
    {
        PropertyPath = propertyPath;
        Before = before;
        NewValue = newValue;
    }

    public string PropertyPath { get; }
    public AnimatedPropertySnapshot Before { get; }
    public float NewValue { get; }
}

/// <summary>レイヤー種別ごとの名前付きプロパティ編集確定 (Undo 用に変更前値を含む)。</summary>
public sealed class NamedPropertyEditEventArgs : EventArgs
{
    public NamedPropertyEditEventArgs(string propertyKey, string oldValue, string newValue)
    {
        PropertyKey = propertyKey;
        OldValue = oldValue;
        NewValue = newValue;
    }

    public string PropertyKey { get; }
    public string OldValue { get; }
    public string NewValue { get; }
}

/// <summary>インスペクターのViewModel。</summary>
public partial class InspectorViewModel : ObservableObject
{
    private LayerViewModel? _selectedLayer;

    public InspectorViewModel()
    {
        ToggleKeyframeCommand = new RelayCommand<string>(OnToggleKeyframe);
    }

    public LayerViewModel? SelectedLayer
    {
        get => _selectedLayer;
        set
        {
            SetProperty(ref _selectedLayer, value);
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(SelectedLayerName));
            NotifyKeyStates();
        }
    }

    /// <summary>再生ヘッドの現在時刻 (キーフレーム追加/表示状態の判定に使う)。</summary>
    [ObservableProperty]
    private double _playheadSeconds;

    public bool HasSelection => SelectedLayer != null;

    public string? SelectedLayerName => SelectedLayer?.Name;

    public IRelayCommand<string> ToggleKeyframeCommand { get; }

    /// <summary>トグル操作を MainViewModel へ依頼する (Undo 履歴はそちらで管理)。</summary>
    public event EventHandler<string>? ToggleKeyframeRequested;

    public bool PositionXHasKey => HasKey("Transform.Position.X");
    public bool PositionYHasKey => HasKey("Transform.Position.Y");
    public bool ScaleXHasKey => HasKey("Transform.Scale.X");
    public bool ScaleYHasKey => HasKey("Transform.Scale.Y");
    public bool RotationHasKey => HasKey("Transform.RotationDegrees");
    public bool AnchorXHasKey => HasKey("Transform.AnchorPoint.X");
    public bool AnchorYHasKey => HasKey("Transform.AnchorPoint.Y");
    public bool OpacityHasKey => HasKey("Transform.Opacity");
    public bool PathHasKey => HasPathKey();

    partial void OnPlayheadSecondsChanged(double value)
    {
        // 再生ヘッドが動いたら編集中スナップショットは時刻不整合になるため破棄する。
        RefreshKeyStates();
    }

    /// <summary>モデル側でキーフレームが変更された後に呼び出し、キー状態表示を更新する。</summary>
    public void RefreshKeyStates()
    {
        NotifyKeyStates();
        // 編集確定の待ち状態はモデル変更後に無効になるため破棄する。
        _pendingPropertyEdits.Clear();
        _pendingNamedSliderEdits.Clear();
    }

    private void OnToggleKeyframe(string? propertyPath)
    {
        if (string.IsNullOrEmpty(propertyPath)) return;
        ToggleKeyframeRequested?.Invoke(this, propertyPath);
    }

    // ---- プロパティ編集の確定 (Undo 履歴は MainViewModel 側で管理) ----

    private readonly Dictionary<string, AnimatedPropertySnapshot> _pendingPropertyEdits = new();

    /// <summary>プロパティ編集の確定を MainViewModel へ依頼する。</summary>
    public event EventHandler<PropertyEditEventArgs>? PropertyEditCommitted;

    /// <summary>編集開始 (フォーカス取得) 時のスナップショットを保存する。</summary>
    public void BeginPropertyEdit(string propertyPath, Time playhead)
    {
        if (SelectedLayer == null) return;
        _pendingPropertyEdits[propertyPath] = AnimatedPropertySnapshot.Capture(SelectedLayer.Model, propertyPath, playhead);
    }

    /// <summary>編集を確定する。値が変わっていれば MainViewModel へ要求を上げる。</summary>
    public void CommitPropertyEdit(string propertyPath, float newValue, Time playhead)
    {
        if (SelectedLayer == null) return;

        if (!_pendingPropertyEdits.Remove(propertyPath, out var before))
            before = AnimatedPropertySnapshot.Capture(SelectedLayer.Model, propertyPath, playhead);

        if (MathF.Abs(before.StaticValue - newValue) < 1e-5f) return;
        PropertyEditCommitted?.Invoke(this, new PropertyEditEventArgs(propertyPath, before, newValue));
    }

    /// <summary>編集を取り消した (値未変更のままフォーカスが外れた等) 場合の後始末。</summary>
    public void CancelPropertyEdit(string propertyPath)
        => _pendingPropertyEdits.Remove(propertyPath);

    /// <summary>スライダー入力 (レイヤー種別プロパティ) の編集前スナップショット。</summary>
    private readonly Dictionary<string, string> _pendingNamedSliderEdits = new();

    /// <summary>スライダー入力の編集開始。Undo 用に変更前値を保存する。</summary>
    public void BeginSliderEdit(string editKey)
    {
        if (SelectedLayer == null || string.IsNullOrEmpty(editKey)) return;

        if (editKey.StartsWith("Transform.", StringComparison.Ordinal))
        {
            BeginPropertyEdit(editKey, Time.FromSeconds(PlayheadSeconds));
        }
        else
        {
            _pendingNamedSliderEdits[editKey] = SelectedLayer.GetNamedProperty(editKey);
        }
    }

    /// <summary>スライダー入力の確定。トランスフォームはキー upsert、種別プロパティは名前経由で適用する。</summary>
    public void CommitSliderEdit(string editKey, double value)
    {
        if (SelectedLayer == null || string.IsNullOrEmpty(editKey)) return;

        if (editKey.StartsWith("Transform.", StringComparison.Ordinal))
        {
            CommitPropertyEdit(editKey, (float)value, Time.FromSeconds(PlayheadSeconds));
            // スピナーの連続クリックに備えて現値を次のスナップショットにする。
            BeginPropertyEdit(editKey, Time.FromSeconds(PlayheadSeconds));
            return;
        }

        var oldValue = _pendingNamedSliderEdits.TryGetValue(editKey, out var snapshot) ? snapshot : null;
        _pendingNamedSliderEdits.Remove(editKey);
        if (oldValue == null) return;

        CommitNamedProperty(editKey, oldValue, FormatSliderValue(editKey, value));
        // 連続変更 (スピナー連打等) に備えて現値を次のスナップショットにする。
        _pendingNamedSliderEdits[editKey] = SelectedLayer.GetNamedProperty(editKey);
    }

    private static string FormatSliderValue(string editKey, double value)
    {
        if (editKey is "Solid.Width" or "Solid.Height")
            return Math.Round(value).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }

    // ---- レイヤー種別ごとのプロパティ編集 (Undo 履歴は MainViewModel 側で管理) ----

    /// <summary>レイヤー種別プロパティの変更確定を MainViewModel へ依頼する。</summary>
    public event EventHandler<NamedPropertyEditEventArgs>? NamedPropertyEditCommitted;

    /// <summary>名前付きプロパティの変更を確定する (変更前値は呼び出し側がスナップショットする)。</summary>
    public void CommitNamedProperty(string propertyKey, string oldValue, string newValue)
    {
        if (SelectedLayer == null) return;
        if (string.Equals(oldValue, newValue, System.StringComparison.Ordinal)) return;
        NamedPropertyEditCommitted?.Invoke(this, new NamedPropertyEditEventArgs(propertyKey, oldValue, newValue));
    }

    /// <summary>画像レイヤーの差し替えを MainViewModel へ依頼する。</summary>
    public event EventHandler<string>? ImageMediaReplaceRequested;

    public void RequestReplaceImageMedia(string filePath)
    {
        if (SelectedLayer is not { } layer) return;
        if (layer.Model is not MotionStudio.Core.Layers.ImageLayer) return;
        ImageMediaReplaceRequested?.Invoke(this, filePath);
    }

    private bool HasKey(string propertyPath)
    {
        if (SelectedLayer == null) return false;
        if (!SelectedLayer.Model.Animation.Curves.TryGetValue(propertyPath, out var curve)) return false;
        var time = Time.FromSeconds(PlayheadSeconds);
        return curve.Keys.Any(k => k.Time == time);
    }

    private bool HasPathKey()
    {
        if (SelectedLayer?.Model is not MotionStudio.Core.Layers.ShapeLayer shape) return false;
        var time = Time.FromSeconds(PlayheadSeconds);
        return shape.PathKeyframes.Any(k => k.Time == time);
    }

    private void NotifyKeyStates()
    {
        OnPropertyChanged(nameof(PositionXHasKey));
        OnPropertyChanged(nameof(PositionYHasKey));
        OnPropertyChanged(nameof(ScaleXHasKey));
        OnPropertyChanged(nameof(ScaleYHasKey));
        OnPropertyChanged(nameof(RotationHasKey));
        OnPropertyChanged(nameof(AnchorXHasKey));
        OnPropertyChanged(nameof(AnchorYHasKey));
        OnPropertyChanged(nameof(OpacityHasKey));
        OnPropertyChanged(nameof(PathHasKey));
    }
}
