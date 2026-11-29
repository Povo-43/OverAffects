namespace MotionStudio.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotionStudio.Core;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Media;
using MotionStudio.Core.Project;
using MotionStudio.Core.Timeline;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Undo;
using MotionStudio.Media.Media;
using MotionStudio.Media.Abstractions;
using MotionStudio.Rendering.Rendering;
using MotionStudio.Rendering.Abstractions;
using MotionStudio.Storage;
using SkiaSharp;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

/// <summary>アプリケーションのシェルViewModel。</summary>
public partial class MainViewModel : ObservableObject
{
    private Project _project = new() { Name = "Untitled Project" };
    private TimelineEngine? _timeline;
    private FFmpegDecoder? _videoDecoder;
    private string? _videoDecoderFilePath;
    private VideoFrameCache? _videoFrameCache;
    private readonly Dictionary<string, float[]> _waveformData = new();
    private AutoSaveService? _autoSaveService;
    private CompositionRenderer? _previewRenderer;
    private double _pendingPreviewSeconds;
    private bool _previewRenderQueued;

    public MainViewModel()
    {
        Project = new ProjectViewModel(_project);
        Composition = new CompositionViewModel();
        Timeline = new TimelineViewModel();
        Inspector = new InspectorViewModel();

        // デフォルトコンポジションを作成
        var comp = _project.Compositions.Count > 0
            ? _project.Compositions[0]
            : CreateDefaultComposition();
        _project.ActiveComposition = comp;
        Composition.SetComposition(comp);
        Timeline.SetComposition(comp);
        _timeline = new TimelineEngine(comp);
        Timeline.BindEngine(_timeline);
        InitializeMediaCache(comp);

        GraphEditor = new GraphEditorViewModel(_timeline);
        GraphEditor.BindLayer(Composition.SelectedLayer);

        // プレビュー: タイムライン時刻とレイヤー編集のたびに Skia で再描画する。
        _previewRenderer = new CompositionRenderer(
            videoFrameResolver: (media, time) => ResolvePreviewVideoFrame(media, time));
        Composition.PreviewRenderer = _previewRenderer;
        Composition.PreviewInvalidated += (_, _) => RequestPreview(Timeline.CurrentTimeSeconds);
        Timeline.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TimelineViewModel.CurrentTimeSeconds))
            {
                Inspector.PlayheadSeconds = Timeline.CurrentTimeSeconds;
                RequestPreview(Timeline.CurrentTimeSeconds);
            }
        };

        // タイムライン <-> 選択状態 / 編集操作の接続
        Timeline.SelectedLayerChanged += (_, layer) =>
        {
            var layerVm = Composition.Layers.FirstOrDefault(l => l.Model == layer);
            Composition.SelectedLayer = layerVm;
            Inspector.SelectedLayer = layerVm;
        };
        Composition.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CompositionViewModel.SelectedLayer))
            {
                Timeline.SetSelectedLayer(Composition.SelectedLayer?.Model);
                GraphEditor.BindLayer(Composition.SelectedLayer);
            }
        };
        Composition.Layers.CollectionChanged += (_, _) => Timeline.RefreshLayers();
        Timeline.LayerTimeCommitted += (_, e) =>
            _commandHistory.Execute(new LayerTimeCommand(e.Layer, e.OldStart, e.OldEnd, e.NewStart, e.NewEnd));
        Timeline.SplitRequested += (_, _) => OnSplitSelectedLayer();
        Timeline.DuplicateRequested += (_, _) => OnDuplicateSelectedLayer();
        Timeline.DeleteRequested += (_, _) => OnRemoveSelectedLayer();

        // キーフレーム操作 (インスペクターのトグル / グラフエディター)
        Inspector.ToggleKeyframeRequested += (_, propertyPath) => OnToggleKeyframe(propertyPath);
        GraphEditor.KeyframeChangeRequested += (_, e) => ApplyKeyframeChange(e);
        RequestPreview(0);

        NewCompositionCommand = new RelayCommand(OnNewComposition);
        AddImageLayerCommand = new RelayCommand(OnAddImageLayer);
        AddTextLayerCommand = new RelayCommand(OnAddTextLayer);
        AddShapeLayerCommand = new RelayCommand(OnAddShapeLayer);
        AddSolidLayerCommand = new RelayCommand(OnAddSolidLayer);
        AddNullLayerCommand = new RelayCommand(OnAddNullLayer);
        AddAdjustmentLayerCommand = new RelayCommand(OnAddAdjustmentLayer);
        RemoveSelectedLayerCommand = new RelayCommand(OnRemoveSelectedLayer, () => Composition.SelectedLayer != null);
        PlayCommand = new RelayCommand(OnPlay);
        PauseCommand = new RelayCommand(OnPause);
        StopCommand = new RelayCommand(OnStop);
        TogglePlayCommand = new RelayCommand(OnTogglePlay);
        ExportMp4Command = new AsyncRelayCommand(OnExportMp4);
        UndoCommand = new RelayCommand(OnUndo, () => _commandHistory.CanUndo);
        RedoCommand = new RelayCommand(OnRedo, () => _commandHistory.CanRedo);
        NewProjectCommand = new RelayCommand(OnNewProject);
        OpenProjectCommand = new RelayCommand(OnOpenProject);
        SaveProjectCommand = new RelayCommand(OnSaveProject);
        SaveProjectAsCommand = new RelayCommand(OnSaveProjectAs);

        // 自動保存サービスを初期化。
        _autoSaveService = new AutoSaveService();
        _autoSaveService.Project = _project;
        _autoSaveService.IntervalSeconds = 300;
        _autoSaveService.Saved += (s, e) => System.Diagnostics.Debug.WriteLine($"自動保存完了: {e.FilePath}");
        _autoSaveService.Failed += (s, e) => System.Diagnostics.Debug.WriteLine($"自動保存失敗: {e.Exception.Message}");
        _autoSaveService.Start();
    }

    public ProjectViewModel Project { get; }
    public CompositionViewModel Composition { get; }
    public TimelineViewModel Timeline { get; }
    public InspectorViewModel Inspector { get; }
    public GraphEditorViewModel GraphEditor { get; }

    public IRelayCommand NewCompositionCommand { get; }
    public IRelayCommand AddImageLayerCommand { get; }
    public IRelayCommand AddTextLayerCommand { get; }
    public IRelayCommand AddShapeLayerCommand { get; }
    public IRelayCommand AddSolidLayerCommand { get; }
    public IRelayCommand AddNullLayerCommand { get; }
    public IRelayCommand AddAdjustmentLayerCommand { get; }
    public IRelayCommand RemoveSelectedLayerCommand { get; }
    public IRelayCommand PlayCommand { get; }
    public IRelayCommand PauseCommand { get; }
    public IRelayCommand StopCommand { get; }
    public IRelayCommand TogglePlayCommand { get; }
    public IAsyncRelayCommand ExportMp4Command { get; }
    public IRelayCommand UndoCommand { get; }
    public IRelayCommand RedoCommand { get; }
    public IRelayCommand NewProjectCommand { get; }
    public IRelayCommand OpenProjectCommand { get; }
    public IRelayCommand SaveProjectCommand { get; }
    public IRelayCommand SaveProjectAsCommand { get; }

    /// <summary>名前を付けて保存のダイアログ表示をビューへ依頼する。</summary>
    public event EventHandler? SaveProjectRequested;

    /// <summary>プロジェクトを開くダイアログ表示をビューへ依頼する。</summary>
    public event EventHandler? OpenProjectRequested;

    /// <summary>現在開いているプロジェクトファイルのパス。未保存なら null。</summary>
    public string? ProjectFilePath => _projectFilePath;

    /// <summary>ウィンドウタイトルなどに表示するプロジェクト名。</summary>
    public string ProjectDisplayName => _projectFilePath is null
        ? _project.Name
        : System.IO.Path.GetFileNameWithoutExtension(_projectFilePath);

    private readonly CommandHistory _commandHistory = new();
    private string? _projectFilePath;

    private Composition CreateDefaultComposition()
    {
        var comp = new Composition("comp_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Composition 1");
        _project.AddComposition(comp);
        return comp;
    }

    // ---- プロジェクト入出力 (.oaffects パッケージ) ----

    private void OnNewProject()
    {
        ApplyProject(new Project { Name = "Untitled Project" });
        _projectFilePath = null;
        OnPropertyChanged(nameof(ProjectFilePath));
        OnPropertyChanged(nameof(ProjectDisplayName));
    }

    private void OnOpenProject()
        => OpenProjectRequested?.Invoke(this, EventArgs.Empty);

    private void OnSaveProject()
    {
        if (_projectFilePath is null)
        {
            SaveProjectRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        SaveProjectTo(_projectFilePath);
    }

    private void OnSaveProjectAs()
        => SaveProjectRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>プロジェクトを .oaffects パッケージとして保存する。</summary>
    public void SaveProjectTo(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("保存先パスが空です。", nameof(filePath));

        using var archive = new ProjectArchive();
        archive.SavePackage(_project, filePath);

        _project.FilePath = filePath;
        _project.Name = System.IO.Path.GetFileNameWithoutExtension(filePath);
        Project.Name = _project.Name;
        _projectFilePath = filePath;
        OnPropertyChanged(nameof(ProjectFilePath));
        OnPropertyChanged(nameof(ProjectDisplayName));
    }

    /// <summary>.oaffects パッケージからプロジェクトを読み込み、編集状態を作り直す。</summary>
    public void OpenProjectFrom(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("読み込みパスが空です。", nameof(filePath));
        if (!File.Exists(filePath)) throw new FileNotFoundException("プロジェクトファイルが見つかりません。", filePath);

        using var archive = new ProjectArchive();
        var project = archive.LoadPackage(filePath);

        ApplyProject(project);
        _project.FilePath = filePath;
        _projectFilePath = filePath;
        OnPropertyChanged(nameof(ProjectFilePath));
        OnPropertyChanged(nameof(ProjectDisplayName));
    }

    /// <summary>読み込んだ/新規のプロジェクトへビューモデル一式を付け替える。</summary>
    private void ApplyProject(Project project)
    {
        _project = project;

        var comp = project.ActiveComposition ?? project.Compositions.FirstOrDefault();
        if (comp is null)
        {
            comp = new Composition("comp_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Composition 1");
            project.AddComposition(comp);
        }
        project.ActiveComposition = comp;

        Composition.SetComposition(comp);
        Timeline.SetComposition(comp);
        _timeline?.Dispose();
        _timeline = new TimelineEngine(comp);
        Timeline.BindEngine(_timeline);
        GraphEditor.BindEngine(_timeline);
        GraphEditor.BindLayer(Composition.SelectedLayer);
        Inspector.SelectedLayer = null;
        Project.ReplaceProject(project);
        _autoSaveService!.Project = project;
        InitializeMediaCache(comp);
        RequestPreview(Timeline.CurrentTimeSeconds);
    }


    private void OnNewComposition()
    {
        var comp = CreateDefaultComposition();
        _project.ActiveComposition = comp;
        Composition.SetComposition(comp);
        Timeline.SetComposition(comp);
        _timeline?.Dispose();
        _timeline = new TimelineEngine(comp);
        Timeline.BindEngine(_timeline);
        GraphEditor.BindEngine(_timeline);
        GraphEditor.BindLayer(Composition.SelectedLayer);
        Inspector.SelectedLayer = null;
        InitializeMediaCache(comp);
    }

    private void OnAddImageLayer()
    {
        var comp = Composition.ActiveComposition;
        var layer = new ImageLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Image Layer");
        _commandHistory.Execute(new AddLayerCommand(comp, layer));
        comp.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddTextLayer()
    {
        var comp = Composition.ActiveComposition;
        var layer = new TextLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Text Layer");
        _commandHistory.Execute(new AddLayerCommand(comp, layer));
        comp.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddShapeLayer()
    {
        var comp = Composition.ActiveComposition;
        var layer = new ShapeLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Shape Layer");
        _commandHistory.Execute(new AddLayerCommand(comp, layer));
        comp.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddSolidLayer()
    {
        var comp = Composition.ActiveComposition;
        var layer = new SolidLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Solid Layer");
        _commandHistory.Execute(new AddLayerCommand(comp, layer));
        comp.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddNullLayer()
    {
        var comp = Composition.ActiveComposition;
        var layer = new NullLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Null Layer");
        _commandHistory.Execute(new AddLayerCommand(comp, layer));
        comp.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddAdjustmentLayer()
    {
        var comp = Composition.ActiveComposition;
        var layer = new AdjustmentLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Adjustment Layer");
        _commandHistory.Execute(new AddLayerCommand(comp, layer));
        comp.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnRemoveSelectedLayer()
    {
        var comp = Composition.ActiveComposition;
        var selected = Composition.SelectedLayer;
        if (selected == null) return;
        var index = comp.Layers.IndexOf(selected.Model);
        _commandHistory.Execute(new RemoveLayerCommand(comp, selected.Model, index));
        comp.RemoveLayer(selected.Model.Id);
        Composition.RefreshLayers();
        if (Composition.SelectedLayer?.Model.Id == selected.Model.Id) Inspector.SelectedLayer = null;
    }

    // ---- キーフレーム操作 ----

    private void OnToggleKeyframe(string propertyPath)
    {
        var layerVm = Composition.SelectedLayer;
        if (layerVm == null) return;

        var layer = layerVm.Model;
        var time = Time.FromSeconds(Timeline.CurrentTimeSeconds);
        var animation = layer.Animation;
        animation.Curves.TryGetValue(propertyPath, out var curve);

        var existingKey = curve?.Keys.FirstOrDefault(k => k.Time == time) ?? default;
        var hasKeyAtTime = curve != null && curve.Keys.Any(k => k.Time == time);

        if (hasKeyAtTime)
        {
            _commandHistory.Execute(KeyframeCommand.Remove(curve!, existingKey));
        }
        else
        {
            curve ??= CreateCurve(animation, propertyPath);
            // 既にカーブがある場合は現在のアニメーション値、無い場合は静的な値をキーにする。
            var value = curve.Keys.Count > 0
                ? curve.Evaluate(time)
                : GetAnimatedPropertyValue(layer, propertyPath);
            _commandHistory.Execute(KeyframeCommand.Add(curve, new Keyframe(time, value, Interpolation.Linear)));
        }

        GraphEditor.BindLayer(layerVm);
        GraphEditor.RefreshDisplay();
        RequestPreview(Timeline.CurrentTimeSeconds);
        Timeline.RefreshLayers();
        Inspector.RefreshKeyStates();
    }

    private static AnimationCurve CreateCurve(PropertyAnimation animation, string propertyPath)
    {
        var curve = new AnimationCurve();
        animation.SetCurve(propertyPath, curve);
        return curve;
    }

    private static float GetAnimatedPropertyValue(Layer layer, string propertyPath) => propertyPath switch
    {
        "Transform.Position.X" => layer.Transform.Position.X,
        "Transform.Position.Y" => layer.Transform.Position.Y,
        "Transform.Scale.X" => layer.Transform.Scale.X,
        "Transform.Scale.Y" => layer.Transform.Scale.Y,
        "Transform.RotationDegrees" => layer.Transform.RotationDegrees,
        "Transform.AnchorPoint.X" => layer.Transform.AnchorPoint.X,
        "Transform.AnchorPoint.Y" => layer.Transform.AnchorPoint.Y,
        "Transform.Opacity" => layer.Transform.Opacity,
        _ => 0f,
    };

    private void ApplyKeyframeChange(KeyframeChangeEventArgs e)
    {
        var layer = Composition.SelectedLayer?.Model;
        if (layer == null) return;
        if (!layer.Animation.Curves.TryGetValue(e.PropertyPath, out var curve) || curve == null) return;

        switch (e.Kind)
        {
            case GraphKeyframeChangeKind.Add:
                _commandHistory.Execute(KeyframeCommand.Add(curve, e.Key));
                break;
            case GraphKeyframeChangeKind.Remove:
                _commandHistory.Execute(KeyframeCommand.Remove(curve, e.Key));
                break;
            case GraphKeyframeChangeKind.Move:
                if (e.OldKey is { } oldKey)
                    _commandHistory.Execute(KeyframeCommand.Move(curve, oldKey, e.Key));
                break;
            case GraphKeyframeChangeKind.Interpolation:
                if (e.OldKey is { } oldKeyForInterpolation)
                    _commandHistory.Execute(KeyframeCommand.ChangeInterpolation(curve, oldKeyForInterpolation, e.Key));
                break;
        }

        GraphEditor.RefreshDisplay();
        RequestPreview(Timeline.CurrentTimeSeconds);
        Timeline.RefreshLayers();
        Inspector.RefreshKeyStates();
    }

    private void OnSplitSelectedLayer()
    {
        var comp = Composition.ActiveComposition;
        var selected = Composition.SelectedLayer;
        if (comp == null || selected == null) return;

        var splitTime = Time.FromSeconds(Timeline.CurrentTimeSeconds);
        if (splitTime <= selected.Model.StartTime || splitTime >= selected.Model.EndTime) return;

        _commandHistory.Execute(new SplitLayerCommand(comp, selected.Model, splitTime));
        Composition.RefreshLayers();
    }

    private void OnDuplicateSelectedLayer()
    {
        var comp = Composition.ActiveComposition;
        var selected = Composition.SelectedLayer;
        if (comp == null || selected == null) return;

        var command = new DuplicateLayerCommand(comp, selected.Model);
        _commandHistory.Execute(command);
        Composition.RefreshLayers();

        var cloneVm = Composition.Layers.FirstOrDefault(l => l.Model == command.Clone);
        if (cloneVm != null) Composition.SelectedLayer = cloneVm;
    }

    private void OnPlay() => Timeline.Play();
    private void OnPause() => Timeline.Pause();
    private void OnStop() => Timeline.Stop();
    private void OnTogglePlay() => Timeline.TogglePlay();

    private void OnUndo()
    {
        _commandHistory.Undo();
        // コマンドの実行可能状態を更新（簡易版）
        ((RelayCommand)UndoCommand).NotifyCanExecuteChanged();
        ((RelayCommand)RedoCommand).NotifyCanExecuteChanged();
    }

    private void OnRedo()
    {
        _commandHistory.Redo();
        ((RelayCommand)UndoCommand).NotifyCanExecuteChanged();
        ((RelayCommand)RedoCommand).NotifyCanExecuteChanged();
    }

    /// <summary>コンポジションのメディアキャッシュと音声波形を初期化する。</summary>
    private void InitializeMediaCache(Composition comp)
    {
        _videoDecoder?.Dispose();
        _videoDecoder = null;
        _videoDecoderFilePath = null;
        _videoFrameCache?.Dispose();
        _videoFrameCache = null;

        var videoLayer = comp.Layers.OfType<VideoLayer>().FirstOrDefault(l => l.Media is VideoMediaSource);
        if (videoLayer?.Media is VideoMediaSource vms)
        {
            _videoDecoder = new FFmpegDecoder(vms.FilePath);
            _videoDecoderFilePath = vms.FilePath;
            _videoFrameCache = new VideoFrameCache(t => ResolveVideoFrame(t), maxEntries: 120);
        }

        // 音声波形データを生成しタイムラインに反映。
        _waveformData.Clear();
        var audioLayer = comp.Layers.OfType<AudioLayer>().FirstOrDefault(l => l.Media is AudioMediaSource);
        if (audioLayer?.Media is AudioMediaSource ams)
        {
            try
            {
                using var audioDecoder = new FFmpegDecoder(ams.FilePath);
                var info = audioDecoder.GetInfo();
                var sampleRate = info.SampleRate > 0 ? info.SampleRate : 44100;
                var durationSec = info.Duration.ToSeconds();
                var totalSamples = (int)(durationSec * sampleRate * info.Channels);
                if (totalSamples > 0)
                {
                    var buffer = new float[totalSamples];
                    var read = audioDecoder.DecodeAudio(Time.Zero, buffer);
                    var generator = new AudioWaveformGenerator(audioDecoder);
                    var peaks = generator.GeneratePeaks(500, info.Duration);
                    _waveformData[audioLayer.Id] = peaks;
                    Timeline.WaveformData = peaks;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"音声波形生成に失敗しました: {ex.Message}");
            }
        }
        else
        {
            Timeline.WaveformData = null;
        }
    }

    /// <summary>プレビュー再描画を UI スレッドへ合流させる（再生中の連打を1回に畳む）。</summary>
    private void RequestPreview(double seconds)
    {
        _pendingPreviewSeconds = seconds;
        if (_previewRenderQueued) return;
        _previewRenderQueued = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _previewRenderQueued = false;
            Composition.RenderPreview(Time.FromSeconds(_pendingPreviewSeconds));
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>プレビュー用の動画フレーム解決。デコーダーはファイル単位で使い回す。</summary>
    private SKImage? ResolvePreviewVideoFrame(IMediaSource media, Time time)
    {
        if (media is not VideoMediaSource video) return null;

        if (_videoDecoder == null || _videoDecoderFilePath != video.FilePath)
        {
            _videoDecoder?.Dispose();
            _videoDecoder = new FFmpegDecoder(video.FilePath);
            _videoDecoderFilePath = video.FilePath;
        }

        var decoded = _videoDecoder.DecodeFrame(time);
        if (decoded is null) return null;
        var frame = decoded.Value;
        if (frame.Data.Length == 0 || frame.Width <= 0 || frame.Height <= 0) return null;
        return Rgb24ToSkImage(frame.Data, frame.Width, frame.Height);
    }

    /// <summary>指定時刻の動画フレームを SKImage として解決する。</summary>
    private SKImage? ResolveVideoFrame(Time time)
    {
        if (_videoDecoder == null) return null;
        dynamic frame = _videoDecoder.DecodeFrame(time);
        if (frame == null || frame.Data.Length == 0 || frame.Width <= 0 || frame.Height <= 0) return null;
        return Rgb24ToSkImage(frame.Data, frame.Width, frame.Height);
    }

    /// <summary>RGB24 バイト配列を SKImage に変換する。</summary>
    private static SKImage Rgb24ToSkImage(byte[] rgb24, int width, int height)
    {
        var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var pixmap = bitmap.PeekPixels();
        var dst = pixmap.GetPixelSpan<byte>();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var srcIdx = (y * width + x) * 3;
                var dstIdx = (y * pixmap.RowBytes) + (x * 4);
                dst[dstIdx] = rgb24[srcIdx];     // R
                dst[dstIdx + 1] = rgb24[srcIdx + 1]; // G
                dst[dstIdx + 2] = rgb24[srcIdx + 2]; // B
                dst[dstIdx + 3] = 255;           // A
            }
        }
        return SKImage.FromBitmap(bitmap);
    }

    /// <summary>アクティブコンポジションを MP4 として書き出す。</summary>
    private async Task OnExportMp4()
    {
        var comp = Composition.ActiveComposition;
        if (comp == null) return;

        var outputPath = Path.ChangeExtension(Path.GetTempFileName(), ".mp4");
        try
        {
            var frameRate = comp.FrameRate.Value;
            var durationSec = comp.Duration.ToSeconds();
            var totalFrames = (int)Math.Ceiling(durationSec * frameRate);
            if (totalFrames <= 0) totalFrames = 1;

            // 音声レイヤーを検出。
            var audioLayer = comp.Layers.OfType<AudioLayer>().FirstOrDefault(l => l.Media is AudioMediaSource);

            using var renderer = new CompositionRenderer(
                videoFrameResolver: (media, t) =>
                {
                    if (media is VideoMediaSource vms)
                    {
                        if (_videoDecoder == null || _videoDecoderFilePath != vms.FilePath)
                        {
                            _videoDecoder?.Dispose();
                            _videoDecoder = new FFmpegDecoder(vms.FilePath);
                            _videoDecoderFilePath = vms.FilePath;
                        }
                        dynamic frame = _videoDecoder.DecodeFrame(t);
                        if (frame == null || frame.Data.Length == 0) return null;
                        return Rgb24ToSkImage(frame.Data, frame.Width, frame.Height);
                    }
                    return null;
                });

            using var encoder = new FFmpegEncoder(
                outputPath,
                comp.Width,
                comp.Height,
                frameRate,
                audioSampleRate: 44100,
                audioChannels: 2);

            var frameInterval = Time.FromSeconds(1.0 / frameRate);
            var frameTime = Time.Zero;

            // 音声デコーダー（書き出し用）。
            FFmpegDecoder? audioDecoder = null;
            if (audioLayer?.Media is AudioMediaSource ams)
            {
                audioDecoder = new FFmpegDecoder(ams.FilePath);
            }

            var audioBuffer = new float[8192];
            var audioSamplesWritten = 0L;

            for (var i = 0; i < totalFrames; i++)
            {
                using var frameImage = renderer.RenderComposition(comp, frameTime, comp.Width, comp.Height, _waveformData);
                if (frameImage == null) continue;

                using var pixmap = frameImage.PeekPixels();
                if (pixmap == null) continue;

                var width = pixmap.Width;
                var height = pixmap.Height;
                var data = new byte[width * height * 3];

                var srcSpan = pixmap.GetPixelSpan<byte>();
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var srcIndex = (y * pixmap.RowBytes) + (x * 4);
                        var dstIndex = (y * width + x) * 3;
                        data[dstIndex] = srcSpan[srcIndex + 2]; // R
                        data[dstIndex + 1] = srcSpan[srcIndex + 1]; // G
                        data[dstIndex + 2] = srcSpan[srcIndex];     // B
                    }
                }

                encoder.EncodeVideoFrame(new VideoFrameInput
                {
                    Width = width,
                    Height = height,
                    Data = data,
                    Time = frameTime,
                });

                // 音声：このフレーム時間に対応する PCM をデコードしてエンコード。
                if (audioDecoder != null)
                {
                    var targetSeconds = frameTime.ToSeconds();
                    var samplesPerFrame = 44100.0 / frameRate;
                    var samplesToRead = (int)(samplesPerFrame * 2); // stereo
                    if (samplesToRead <= 0) samplesToRead = 1;

                    // オーディオデコーダーを適切な時刻にシークして読む（簡易：連続読み取り）。
                    var read = audioDecoder.DecodeAudio(Time.FromSeconds(audioSamplesWritten / 44100.0), audioBuffer);
                    if (read > 0)
                    {
                        var toEncode = new float[read];
                        audioBuffer.AsSpan(0, read).CopyTo(toEncode);
                        encoder.EncodeAudio(toEncode);
                        audioSamplesWritten += read;
                    }
                }

                frameTime += frameInterval;
            }

            audioDecoder?.Dispose();
            encoder.Flush();

            System.Diagnostics.Debug.WriteLine($"MP4 書き出し完了: {outputPath} ({totalFrames} フレーム)");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MP4 書き出しに失敗しました: {ex.Message}");
            throw;
        }
    }

    /// <summary>画像ファイルをインポートして新しいImageLayerを作成する。</summary>
    public void ImportImage(string filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return;

        var comp = Composition.ActiveComposition;
        if (comp == null) return;

        try
        {
            // 画像サイズを取得。
            using var bitmap = SkiaSharp.SKBitmap.Decode(filePath);
            if (bitmap == null) return;

            var media = new MotionStudio.Core.Media.ImageMediaSource(
                id: System.Guid.NewGuid().ToString("N"),
                name: System.IO.Path.GetFileName(filePath),
                filePath: filePath,
                pixelWidth: bitmap.Width,
                pixelHeight: bitmap.Height,
                duration: Time.FromSeconds(5));

            _project.AddMedia(media);

            var layer = new ImageLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), System.IO.Path.GetFileNameWithoutExtension(filePath))
            {
                MediaId = media.Id,
                Media = media,
                EndTime = Time.FromSeconds(5)
            };

            _commandHistory.Execute(new AddLayerCommand(comp, layer));
            comp.AddLayer(layer);
            Composition.RefreshLayers();

            System.Diagnostics.Debug.WriteLine($"画像インポート: {filePath} ({bitmap.Width}x{bitmap.Height})");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"画像インポートに失敗しました: {ex.Message}");
        }
    }
}

public partial class ProjectViewModel : ObservableObject
{
    private Project _project;

    public ProjectViewModel(Project project)
    {
        _project = project;
        Name = project.Name;
        Compositions = new ObservableCollection<CompositionViewModelWrapper>();
        foreach (var c in _project.Compositions) Compositions.Add(new CompositionViewModelWrapper(c));
    }

    public Project Model => _project;

    /// <summary>開いたプロジェクトへ差し替えて一覧を作り直す。</summary>
    public void ReplaceProject(Project project)
    {
        _project = project;
        Name = project.Name;
        Compositions.Clear();
        foreach (var c in _project.Compositions) Compositions.Add(new CompositionViewModelWrapper(c));
        OnPropertyChanged(nameof(MediaSources));
    }

    [ObservableProperty] private string _name = string.Empty;

    public ObservableCollection<CompositionViewModelWrapper> Compositions { get; }
    public IReadOnlyList<IMediaSource> MediaSources => _project.MediaSources;
}

public sealed class CompositionViewModelWrapper
{
    public CompositionViewModelWrapper(Core.Composition model) => Model = model;
    public Core.Composition Model { get; }
    public string Name => Model.Name;
}
