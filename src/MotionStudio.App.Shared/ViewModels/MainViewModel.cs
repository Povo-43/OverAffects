namespace MotionStudio.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotionStudio.Core;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Media;
using MotionStudio.Core.Project;
using MotionStudio.Core.Timeline;
using MotionStudio.Core.Animation;
using MotionStudio.Core.Effects;
using MotionStudio.Core.Undo;
using MotionStudio.Media.Media;
using MotionStudio.Media.Abstractions;
using MotionStudio.Rendering.Rendering;
using MotionStudio.Rendering.Abstractions;
using MotionStudio.Storage;
using MotionStudio.App.Docking;
using Dock.Model.Controls;
using Dock.Model.Core;
using MotionStudio.Core.Paths;
using MotionStudio.Media.Audio;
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
        Project.SelectComposition(comp);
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
                Composition.PlayheadSeconds = Timeline.CurrentTimeSeconds;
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
                Inspector.SelectedLayer = Composition.SelectedLayer;
            }
        };
        Composition.Layers.CollectionChanged += (_, _) => Timeline.RefreshLayers();
        Timeline.LayerTimeCommitted += (_, e) =>
            _commandHistory.Execute(new LayerTimeCommand(e.Layer, e.OldStart, e.OldEnd, e.NewStart, e.NewEnd));
        Timeline.KeyframesMoveCommitted += OnKeyframesMoveCommitted;
        Timeline.KeyframesDeleteRequested += OnKeyframesDeleteRequested;
        Timeline.LayerToggleRequested += OnLayerToggleRequested;
        Timeline.AudioPlaybackRequested += OnAudioPlaybackRequested;
        _audioPlayer = new AudioPreviewPlayer();
        Timeline.SplitRequested += (_, _) => OnSplitSelectedLayer();
        Timeline.DuplicateRequested += (_, _) => OnDuplicateSelectedLayer();
        Timeline.DeleteRequested += (_, _) => OnRemoveSelectedLayer();

        // キーフレーム操作 (インスペクターのトグル / グラフエディター)
        Inspector.ToggleKeyframeRequested += (_, propertyPath) => OnToggleKeyframe(propertyPath);
        GraphEditor.KeyframeChangeRequested += (_, e) => ApplyKeyframeChange(e);

        // プロパティ編集 / ビューア操作 / エフェクト操作 (すべて Undo 履歴へ積む)
        Inspector.PropertyEditCommitted += OnInspectorPropertyCommitted;
        Inspector.NamedPropertyEditCommitted += OnNamedPropertyCommitted;
        Inspector.ImageMediaReplaceRequested += OnImageMediaReplaceRequested;
        Composition.LayerVisualCommitted += OnLayerVisualCommitted;
        Composition.EffectChangeRequested += OnEffectChangeRequested;

        // ドッキングレイアウト (ワークスペース)
        DockPanelRegistry.Register(DockPanelIds.Project, () => Project);
        DockPanelRegistry.Register(DockPanelIds.Viewer, () => Composition);
        DockPanelRegistry.Register(DockPanelIds.Timeline, () => Timeline);
        DockPanelRegistry.Register(DockPanelIds.Inspector, () => Inspector);
        DockPanelRegistry.Register(DockPanelIds.Effects, () => Composition);
        DockPanelRegistry.Register(DockPanelIds.GraphEditor, () => GraphEditor);
        _workspaceStore = new WorkspaceStore(DockPanelRegistry.Resolve);
        _dockFactory = new EditorDockFactory();
        Layout = _dockFactory.CreateLayout();
        _dockFactory.InitLayout(Layout);
        RestoreLastWorkspace();
        RequestPreview(0);

        NewCompositionCommand = new RelayCommand(OnNewComposition);
        AddImageLayerCommand = new RelayCommand(OnAddImageLayer);
        AddTextLayerCommand = new RelayCommand(OnAddTextLayer);
        AddShapeLayerCommand = new RelayCommand(OnAddShapeLayer);
        AddSolidLayerCommand = new RelayCommand(OnAddSolidLayer);
        AddNullLayerCommand = new RelayCommand(OnAddNullLayer);
        AddAdjustmentLayerCommand = new RelayCommand(OnAddAdjustmentLayer);
        BringForwardCommand = new RelayCommand(OnBringSelectedLayerForward, () => Composition.SelectedLayer != null);
        SendBackwardCommand = new RelayCommand(OnSendSelectedLayerBackward, () => Composition.SelectedLayer != null);
        RemoveSelectedLayerCommand = new RelayCommand(OnRemoveSelectedLayer, () => Composition.SelectedLayer != null);
        PlayCommand = new RelayCommand(OnPlay);
        PauseCommand = new RelayCommand(OnPause);
        StopCommand = new RelayCommand(OnStop);
        TogglePlayCommand = new RelayCommand(OnTogglePlay);
        ExportMp4Command = new AsyncRelayCommand(OnExportMp4);
        UndoCommand = new RelayCommand(OnUndo, () => _commandHistory.CanUndo);
        RedoCommand = new RelayCommand(OnRedo, () => _commandHistory.CanRedo);
        ResetWorkspaceCommand = new RelayCommand(OnResetWorkspace);
        SaveWorkspaceCommand = new RelayCommand(() => SaveWorkspaceRequested?.Invoke(this, EventArgs.Empty));
        OpenWorkspaceCommand = new RelayCommand(() => OpenWorkspaceRequested?.Invoke(this, EventArgs.Empty));
        ImportVideoCommand = new RelayCommand(() => ImportVideoRequested?.Invoke(this, EventArgs.Empty));
        ImportAudioCommand = new RelayCommand(() => ImportAudioRequested?.Invoke(this, EventArgs.Empty));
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

        // プロジェクトパネルからの要求 (パネルはドッキングレイアウト内に生成される)
        Project.NewCompositionRequested += () => NewCompositionCommand.Execute(null);
        Project.ImageImportRequested += ImportImage;
        Project.SwitchCompositionRequested += SwitchToComposition;

        // コンポジション設定 (長さ/fps) の変更をタイムラインへ反映
        Composition.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CompositionViewModel.DurationSeconds) or nameof(CompositionViewModel.FrameRate)
                && Composition.Model is { } comp)
            {
                Timeline.SetComposition(comp);
                RequestPreview(Timeline.CurrentTimeSeconds);
            }
        };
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
    public IRelayCommand BringForwardCommand { get; }
    public IRelayCommand SendBackwardCommand { get; }
    public IRelayCommand RemoveSelectedLayerCommand { get; }
    public IRelayCommand PlayCommand { get; }
    public IRelayCommand PauseCommand { get; }
    public IRelayCommand StopCommand { get; }
    public IRelayCommand TogglePlayCommand { get; }
    public IAsyncRelayCommand ExportMp4Command { get; }

    /// <summary>MP4 書き出しのダイアログ表示をビューへ依頼する。</summary>
    public event EventHandler? ExportMp4Requested;
    public IRelayCommand UndoCommand { get; }
    public IRelayCommand RedoCommand { get; }
    public IRelayCommand ResetWorkspaceCommand { get; }
    public IRelayCommand SaveWorkspaceCommand { get; }
    public IRelayCommand OpenWorkspaceCommand { get; }
    public IRelayCommand ImportVideoCommand { get; }
    public IRelayCommand ImportAudioCommand { get; }

    /// <summary>ワークスペース保存のダイアログ表示をビューへ依頼する。</summary>
    public event EventHandler? SaveWorkspaceRequested;

    /// <summary>ワークスペース読み込みのダイアログ表示をビューへ依頼する。</summary>
    public event EventHandler? OpenWorkspaceRequested;

    /// <summary>動画レイヤー追加のダイアログ表示をビューへ依頼する。</summary>
    public event EventHandler? ImportVideoRequested;

    /// <summary>音声レイヤー追加のダイアログ表示をビューへ依頼する。</summary>
    public event EventHandler? ImportAudioRequested;

    /// <summary>ドッキングレイアウト (DockControl へバインドする)。</summary>
    public IRootDock? Layout
    {
        get => _layout;
        private set => SetProperty(ref _layout, value);
    }

    private IRootDock? _layout;
    private EditorDockFactory? _dockFactory;
    private WorkspaceStore? _workspaceStore;
    private AudioPreviewPlayer? _audioPlayer;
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
        ActivateComposition(comp);
        Project.ReplaceProject(_project);
        Project.SelectComposition(comp);
    }

    /// <summary>指定コンポジションをアクティブ化して全パネルを付け替える。</summary>
    private void SwitchToComposition(Composition comp)
    {
        if (comp == _project.ActiveComposition) return;
        _project.ActiveComposition = comp;
        ActivateComposition(comp);
    }

    private void ActivateComposition(Composition comp)
    {
        Composition.SetComposition(comp);
        Timeline.SetComposition(comp);
        _timeline?.Dispose();
        _timeline = new TimelineEngine(comp);
        Timeline.BindEngine(_timeline);
        GraphEditor.BindEngine(_timeline);
        GraphEditor.BindLayer(Composition.SelectedLayer);
        Inspector.SelectedLayer = null;
        InitializeMediaCache(comp);
        RequestPreview(Timeline.CurrentTimeSeconds);
    }

    private void OnAddImageLayer()
    {
        var comp = Composition.ActiveComposition;
        if (comp == null) return;
        var layer = new ImageLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Image Layer");
        AddLayerInternal(comp, layer);
    }

    private void OnAddTextLayer()
    {
        var comp = Composition.ActiveComposition;
        if (comp == null) return;
        var layer = new TextLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Text Layer");
        AddLayerInternal(comp, layer);
    }

    private void OnAddShapeLayer()
    {
        var comp = Composition.ActiveComposition;
        if (comp == null) return;
        var layer = new ShapeLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Shape Layer");
        AddLayerInternal(comp, layer);
    }

    private void OnAddSolidLayer()
    {
        var comp = Composition.ActiveComposition;
        if (comp == null) return;
        var layer = new SolidLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Solid Layer")
        {
            Width = comp.Width,
            Height = comp.Height,
        };
        AddLayerInternal(comp, layer);
    }

    private void OnAddNullLayer()
    {
        var comp = Composition.ActiveComposition;
        if (comp == null) return;
        var layer = new NullLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Null Layer");
        AddLayerInternal(comp, layer);
    }

    private void OnAddAdjustmentLayer()
    {
        var comp = Composition.ActiveComposition;
        if (comp == null) return;
        var layer = new AdjustmentLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Adjustment Layer");
        AddLayerInternal(comp, layer);
    }

    /// <summary>レイヤーを Undo 履歴経由で追加し、画面中央付近へ配置して選択する。</summary>
    private void AddLayerInternal(Composition comp, Layer layer)
    {
        layer.EndTime = comp.Duration < layer.EndTime ? comp.Duration : layer.EndTime;
        layer.Transform.Position = ComputeNewLayerPosition(comp, layer);

        _commandHistory.Execute(new AddLayerCommand(comp, layer));
        RefreshAfterModelChange(layer);
    }

    /// <summary>新規レイヤーの内容がコンポジション中央に来るような位置を求める。</summary>
    private static Vector2 ComputeNewLayerPosition(Composition comp, Layer layer)
    {
        var bounds = CompositionViewModel.GetLocalBounds(layer);
        var contentWidth = (float)(bounds.Width > 0 ? bounds.Width : comp.Width);
        var contentHeight = (float)(bounds.Height > 0 ? bounds.Height : comp.Height);
        return new Vector2(
            System.MathF.Max(0, (comp.Width - contentWidth) / 2f),
            System.MathF.Max(0, (comp.Height - contentHeight) / 2f));
    }

    private void OnRemoveSelectedLayer()
    {
        var comp = Composition.ActiveComposition;
        var selected = Composition.SelectedLayer;
        if (comp == null || selected == null) return;
        var index = comp.Layers.IndexOf(selected.Model);
        _commandHistory.Execute(new RemoveLayerCommand(comp, selected.Model, index));
        RefreshAfterModelChange();
    }

    /// <summary>タイムライン上でのキーフレーム移動確定 (同一時刻の全キーをまとめて移動)。</summary>
    private void OnKeyframesMoveCommitted(object? sender, KeyframesMoveEventArgs e)
    {
        var commands = new List<IUndoCommand>();
        foreach (var curve in e.Layer.Animation.Curves.Values)
        {
            if (!curve.Keys.Any(k => k.Time == e.OldTime)) continue;
            var key = curve.Keys.First(k => k.Time == e.OldTime);
            commands.Add(KeyframeCommand.Move(curve, key, key with { Time = e.NewTime }));
        }

        if (e.Layer is ShapeLayer shape)
        {
            var pathKey = shape.PathKeyframes.FirstOrDefault(k => k.Time == e.OldTime);
            if (pathKey != null)
            {
                commands.Add(PathDataKeyframeCommand.Remove(shape, pathKey));
                commands.Add(PathDataKeyframeCommand.Add(shape, new PathDataKeyframe(e.NewTime, pathKey.PathData)));
            }
        }

        if (commands.Count == 0) return;
        _commandHistory.Execute(new BatchCommand("キーフレームを移動", commands));
        RefreshAfterModelChange();
    }

    /// <summary>タイムライン上でのキーフレーム削除要求 (同一時刻の全キーをまとめて削除)。</summary>
    private void OnKeyframesDeleteRequested(object? sender, KeyframesDeleteEventArgs e)
    {
        var commands = new List<IUndoCommand>();
        foreach (var curve in e.Layer.Animation.Curves.Values)
        {
            if (!curve.Keys.Any(k => k.Time == e.Time)) continue;
            var key = curve.Keys.First(k => k.Time == e.Time);
            commands.Add(KeyframeCommand.Remove(curve, key));
        }

        if (e.Layer is ShapeLayer shape)
        {
            var pathKey = shape.PathKeyframes.FirstOrDefault(k => k.Time == e.Time);
            if (pathKey != null)
            {
                commands.Add(PathDataKeyframeCommand.Remove(shape, pathKey));
            }
        }

        if (commands.Count == 0) return;
        _commandHistory.Execute(new BatchCommand("キーフレームを削除", commands));
        RefreshAfterModelChange();
    }

    /// <summary>タイムライン行頭チップからのレイヤー状態 (表示/ロック) トグル。</summary>
    private void OnLayerToggleRequested(object? sender, LayerToggleEventArgs e)
    {
        var layerVm = Composition.Layers.FirstOrDefault(l => l.Model == e.Layer);
        if (layerVm == null) return;

        if (e.ToggleVisibility)
        {
            layerVm.Enabled = !layerVm.Enabled;
        }
        else
        {
            layerVm.IsLocked = !layerVm.IsLocked;
        }

        RefreshAfterModelChange();
    }

    /// <summary>プレビュー音声の開始/停止要求。</summary>
    private void OnAudioPlaybackRequested(object? sender, AudioPlaybackRequestEventArgs e)
    {
        if (_audioPlayer == null) return;

        if (e.FilePath == null)
        {
            _audioPlayer.Stop();
            return;
        }

        _audioPlayer.Play(e.FilePath, e.MediaStart, e.Volume);
    }

    // ---- ワークスペース (ドッキングレイアウト) ----

    /// <summary>レイアウトを既定の状態へ戻す。</summary>
    private void OnResetWorkspace()
    {
        if (Layout is IDock { } currentDock && currentDock.Close.CanExecute(null))
        {
            currentDock.Close.Execute(null);
        }

        var layout = _dockFactory?.CreateLayout();
        if (layout == null) return;
        _dockFactory?.InitLayout(layout);
        Layout = layout;
    }

    /// <summary>ワークスペースをファイルへ保存する。</summary>
    public void SaveWorkspaceTo(string filePath)
    {
        if (_workspaceStore == null || string.IsNullOrWhiteSpace(filePath)) return;
        var json = _workspaceStore.SerializeLayout(Layout);
        if (json == null) return;

        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(filePath, json);
    }

    /// <summary>ワークスペースをファイルから読み込む。</summary>
    public void OpenWorkspaceFrom(string filePath)
    {
        if (_workspaceStore == null || _dockFactory == null || string.IsNullOrWhiteSpace(filePath)) return;
        if (!File.Exists(filePath)) throw new FileNotFoundException("ワークスペースファイルが見つかりません。", filePath);

        var json = File.ReadAllText(filePath);
        var root = _workspaceStore.DeserializeLayout(json)
            ?? throw new InvalidOperationException("ワークスペースファイルの形式が不正です。");

        if (Layout is IDock { } currentDock && currentDock.Close.CanExecute(null))
        {
            currentDock.Close.Execute(null);
        }

        _dockFactory.InitLayout(root);
        Layout = root;
    }

    /// <summary>既定の場所へ現在のレイアウトを自動保存する (終了時)。</summary>
    public void SaveLastWorkspace()
    {
        var path = GetDefaultWorkspacePath();
        if (path == null) return;
        try
        {
            SaveWorkspaceTo(path);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ワークスペースの自動保存に失敗しました: {ex.Message}");
        }
    }

    private void RestoreLastWorkspace()
    {
        var path = GetDefaultWorkspacePath();
        if (path == null || !File.Exists(path)) return;
        try
        {
            OpenWorkspaceFrom(path);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ワークスペースの復元に失敗しました: {ex.Message}");
        }
    }

    private static string? GetDefaultWorkspacePath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrEmpty(appData)) return null; // 永続化できない環境 (Android 等)
        return Path.Combine(appData, "OverAffects", "workspace.json");
    }

    // ---- モデル変更後の UI 再同期 ----

    /// <summary>
    /// レイヤー一覧などのモデル変更を全パネルへ反映し直す。
    /// 選択は <paramref name="select"/> (null なら現在の選択) を Model 側で突き合わせて保持する。
    /// </summary>
    private void RefreshAfterModelChange(Layer? select = null)
    {
        var previous = select ?? Composition.SelectedLayer?.Model;

        Composition.RefreshLayers();

        if (previous != null)
        {
            var vm = Composition.Layers.FirstOrDefault(l => l.Model == previous);
            Composition.SelectedLayer = vm;
        }

        // Composition.SelectedLayer の変更ハンドラが Timeline / GraphEditor を更新する。
        // Inspector は Composition 側の変更を購読していないのでここで同期する。
        Inspector.SelectedLayer = Composition.SelectedLayer;

        Timeline.RefreshLayers();
        Inspector.RefreshKeyStates();
        GraphEditor.RefreshDisplay();
        RequestPreview(Timeline.CurrentTimeSeconds);
    }

    // ---- キーフレーム操作 ----

    /// <summary>レイヤー種別ごとのプロパティ (テキスト内容/色/図形種別など) の変更確定。</summary>
    private void OnNamedPropertyCommitted(object? sender, NamedPropertyEditEventArgs e)
    {
        var layerVm = Composition.SelectedLayer;
        if (layerVm == null || layerVm.Model.IsLocked) return;

        var layerVmForCommand = layerVm;
        _commandHistory.Execute(new PropertyChangeCommand(
            $"プロパティを変更: {e.PropertyKey}",
            () => layerVmForCommand.ApplyNamedProperty(e.PropertyKey, e.NewValue),
            () => layerVmForCommand.ApplyNamedProperty(e.PropertyKey, e.OldValue)));
        RequestPreview(Timeline.CurrentTimeSeconds);
    }

    /// <summary>画像レイヤーの素材を差し替える (Undo で元の素材に戻る)。</summary>
    private void OnImageMediaReplaceRequested(object? sender, string filePath)
    {
        var layerVm = Composition.SelectedLayer;
        if (layerVm == null || layerVm.Model is not ImageLayer imageLayer || layerVm.Model.IsLocked) return;
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;

        try
        {
            using var bitmap = SkiaSharp.SKBitmap.Decode(filePath);
            if (bitmap == null) return;

            var media = new ImageMediaSource(
                id: "media_" + System.Guid.NewGuid().ToString("N").Substring(0, 8),
                name: System.IO.Path.GetFileName(filePath),
                filePath: filePath,
                pixelWidth: bitmap.Width,
                pixelHeight: bitmap.Height,
                duration: Time.FromSeconds(5));
            _project.AddMedia(media);

            var oldMediaId = imageLayer.MediaId;
            var oldMedia = imageLayer.Media;
            _commandHistory.Execute(new PropertyChangeCommand(
                $"画像を差し替え: {layerVm.Name}",
                () => { imageLayer.MediaId = media.Id; imageLayer.Media = media; },
                () => { imageLayer.MediaId = oldMediaId; imageLayer.Media = oldMedia; }));

            // レイヤーのサイズが変わるのでプレビューと表示を更新。
            RefreshAfterModelChange(layerVm.Model);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"画像の差し替えに失敗しました: {ex.Message}");
        }
    }

    /// <summary>インスペクターでの編集確定。カーブがあるプロパティは再生ヘッド位置のキーを更新する。</summary>
    private void OnInspectorPropertyCommitted(object? sender, PropertyEditEventArgs e)
    {
        var layerVm = Composition.SelectedLayer;
        if (layerVm == null || layerVm.Model.IsLocked) return;
        if (!AnimatedProperties.IsSupported(e.PropertyPath)) return;

        var time = Time.FromSeconds(Timeline.CurrentTimeSeconds);
        _commandHistory.Execute(AnimatedPropertyCommand.Create(layerVm.Model, e.PropertyPath, e.Before, e.NewValue, time));
        RefreshAfterModelChange(layerVm.Model);
    }

    /// <summary>ビューアでのドラッグ移動確定 (X/Y を 1 ステップの Undo としてまとめる)。</summary>
    private void OnLayerVisualCommitted(object? sender, LayerVisualChangeEventArgs e)
    {
        if (e.Layer.IsLocked) return;

        var moveX = AnimatedPropertyCommand.Create(e.Layer, "Transform.Position.X", e.BeforeX, e.NewPosition.X, e.Time, "レイヤーを移動");
        var moveY = AnimatedPropertyCommand.Create(e.Layer, "Transform.Position.Y", e.BeforeY, e.NewPosition.Y, e.Time, "レイヤーを移動");
        _commandHistory.Execute(new BatchCommand("レイヤーを移動", moveX, moveY));
        RefreshAfterModelChange(e.Layer);
    }

    /// <summary>エフェクトパネルからの追加/削除/有効トグル。</summary>
    private void OnEffectChangeRequested(object? sender, EffectChangeEventArgs e)
    {
        var layerVm = Composition.SelectedLayer;
        if (layerVm == null) return;
        var layer = layerVm.Model;

        switch (e.Kind)
        {
            case EffectChangeKind.Add:
            {
                var effect = EffectRegistry.Create(e.EffectType, "fx_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), e.EffectType.ToString());
                _commandHistory.Execute(new PropertyChangeCommand(
                    $"エフェクトを追加: {effect.Name}",
                    () => layer.Effects.Add(effect),
                    () => layer.Effects.Remove(effect)));
                break;
            }
            case EffectChangeKind.Remove:
            {
                var effectForRemove = e.Effect;
                _commandHistory.Execute(new PropertyChangeCommand(
                    $"エフェクトを削除: {effectForRemove.Name}",
                    () => layer.Effects.Remove(effectForRemove),
                    () => layer.Effects.Add(effectForRemove)));
                break;
            }
            case EffectChangeKind.SetEnabled:
            {
                var effectForToggle = e.Effect;
                var newEnabled = effectForToggle.Enabled;
                var oldEnabled = e.OldEnabled;
                if (newEnabled == oldEnabled) return;
                _commandHistory.Execute(new PropertyChangeCommand(
                    $"エフェクトを{(newEnabled ? "有効" : "無効")}化: {effectForToggle.Name}",
                    () => effectForToggle.Enabled = newEnabled,
                    () => effectForToggle.Enabled = oldEnabled));
                break;
            }
        }

        RefreshAfterModelChange();
    }

    private void OnToggleKeyframe(string propertyPath)
    {
        var layerVm = Composition.SelectedLayer;
        if (layerVm == null) return;

        // シェイプのパスモーフィングキー (プロパティカーブではなくパスデータのキー)
        if (propertyPath == "Shape.PathData")
        {
            TogglePathKeyframe(layerVm.Model as ShapeLayer);
            return;
        }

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
                : AnimatedProperties.GetStatic(layer, propertyPath);
            _commandHistory.Execute(KeyframeCommand.Add(curve, new Keyframe(time, value, Interpolation.Linear)));
        }

        GraphEditor.BindLayer(layerVm);
        GraphEditor.RefreshDisplay();
        RequestPreview(Timeline.CurrentTimeSeconds);
        Timeline.RefreshLayers();
        Inspector.RefreshKeyStates();
    }

    /// <summary>再生ヘッド位置でパス (SVG) キーフレームを追加/削除する。</summary>
    private void TogglePathKeyframe(ShapeLayer? shape)
    {
        if (shape == null) return;

        var time = Time.FromSeconds(Timeline.CurrentTimeSeconds);
        var existing = shape.PathKeyframes.FirstOrDefault(k => k.Time == time);

        if (existing != null)
        {
            _commandHistory.Execute(PathDataKeyframeCommand.Remove(shape, existing));
        }
        else
        {
            // 現在の (静的な) パスデータをキーにする。
            _commandHistory.Execute(PathDataKeyframeCommand.Add(shape, new PathDataKeyframe(time, shape.PathData)));
        }

        RefreshAfterModelChange(shape);
    }

    private static AnimationCurve CreateCurve(PropertyAnimation animation, string propertyPath)
    {
        var curve = new AnimationCurve();
        animation.SetCurve(propertyPath, curve);
        return curve;
    }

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
        RefreshAfterModelChange();
    }

    private void OnDuplicateSelectedLayer()
    {
        var comp = Composition.ActiveComposition;
        var selected = Composition.SelectedLayer;
        if (comp == null || selected == null) return;

        var command = new DuplicateLayerCommand(comp, selected.Model);
        _commandHistory.Execute(command);
        RefreshAfterModelChange(command.Clone);
    }

    private void OnBringSelectedLayerForward()
    {
        var comp = Composition.ActiveComposition;
        var selected = Composition.SelectedLayer?.Model;
        if (comp == null || selected == null) return;

        var index = comp.Layers.IndexOf(selected);
        if (index < 0 || index >= comp.Layers.Count - 1) return;

        _commandHistory.Execute(new MoveLayerCommand(comp, selected.Id, index + 1));
        RefreshAfterModelChange();
    }

    private void OnSendSelectedLayerBackward()
    {
        var comp = Composition.ActiveComposition;
        var selected = Composition.SelectedLayer?.Model;
        if (comp == null || selected == null) return;

        var index = comp.Layers.IndexOf(selected);
        if (index <= 0) return;

        _commandHistory.Execute(new MoveLayerCommand(comp, selected.Id, index - 1));
        RefreshAfterModelChange();
    }

    private void OnPlay() => Timeline.Play();
    private void OnPause() => Timeline.Pause();
    private void OnStop() => Timeline.Stop();
    private void OnTogglePlay() => Timeline.TogglePlay();

    private void OnUndo()
    {
        _commandHistory.Undo();
        ((RelayCommand)UndoCommand).NotifyCanExecuteChanged();
        ((RelayCommand)RedoCommand).NotifyCanExecuteChanged();
        RefreshAfterModelChange();
    }

    private void OnRedo()
    {
        _commandHistory.Redo();
        ((RelayCommand)UndoCommand).NotifyCanExecuteChanged();
        ((RelayCommand)RedoCommand).NotifyCanExecuteChanged();
        RefreshAfterModelChange();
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
    // ---- MP4 書き出し ----

    /// <summary>書き出し中か (UI は進捗表示とボタン無効化に使用する)。</summary>
    [ObservableProperty]
    private bool _isExporting;

    /// <summary>書き出し進捗 (0..1)。</summary>
    [ObservableProperty]
    private double _exportProgress;

    /// <summary>書き出し状態メッセージ。</summary>
    [ObservableProperty]
    private string _exportStatus = string.Empty;

    private CancellationTokenSource? _exportCts;

    private async Task OnExportMp4()
    {
        if (IsExporting) return;
        ExportMp4Requested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>指定パスへ MP4 を書き出す (進捗表示とキャンセル付き)。</summary>
    public async Task ExportMp4ToAsync(string outputPath)
    {
        var comp = Composition.ActiveComposition;
        if (comp == null || IsExporting || string.IsNullOrWhiteSpace(outputPath)) return;

        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        IsExporting = true;
        ExportProgress = 0;
        ExportStatus = "書き出しを準備しています...";
        _exportCts = new CancellationTokenSource();

        try
        {
            var frameRate = comp.FrameRate.Value;
            var durationSec = comp.Duration.ToSeconds();
            var totalFrames = (int)Math.Ceiling(durationSec * frameRate);
            if (totalFrames <= 0) totalFrames = 1;

            // 音声レイヤーを検出。
            var audioLayer = comp.Layers.OfType<AudioLayer>().FirstOrDefault(l => l.Media is AudioMediaSource);

            var waveformData = _waveformData;
            var progress = new Progress<double>(p => ExportProgress = p);
            var token = _exportCts.Token;
            // UI スレッドのオブジェクト (_waveformData 等) を UI スレッドで読み込んでから渡す。
            var audioLayerPath = (audioLayer?.Media as AudioMediaSource)?.FilePath;
            var videoLayerPath = (comp.Layers.OfType<VideoLayer>().FirstOrDefault(l => l.Media is VideoMediaSource)?.Media as VideoMediaSource)?.FilePath;

            var result = await Task.Run(() =>
            {
                // 書き出し専用デコーダー (プレビューと競合しない。ファイルは 1 回だけ開く)。
                FFmpegDecoder? exportVideoDecoder = null;
                try
                {
                    if (videoLayerPath != null)
                    {
                        exportVideoDecoder = new FFmpegDecoder(videoLayerPath);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"動画デコーダーの初期化に失敗: {ex.Message}");
                }

                using var renderer = new CompositionRenderer(
                    videoFrameResolver: (media, t) =>
                    {
                        if (media is VideoMediaSource && exportVideoDecoder != null)
                        {
                            try
                            {
                                var frame = exportVideoDecoder.DecodeFrame(t);
                                if (frame == null || frame.Value.Data.Length == 0) return null;
                                return Rgb24ToSkImage(frame.Value.Data, frame.Value.Width, frame.Value.Height);
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"動画フレームのデコードに失敗: {ex.Message}");
                                return null;
                            }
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
                if (audioLayerPath != null)
                {
                    audioDecoder = new FFmpegDecoder(audioLayerPath);
                }

                var audioBuffer = new float[8192];
                var audioSamplesWritten = 0L;
                var renderedFrames = 0;

                try
                {
                for (var i = 0; i < totalFrames; i++)
                {
                    token.ThrowIfCancellationRequested();

                    using var frameImage = renderer.RenderComposition(comp, frameTime, comp.Width, comp.Height, waveformData);
                    if (frameImage != null)
                    {
                        using var pixmap = frameImage.PeekPixels();
                        if (pixmap != null)
                        {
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
                            renderedFrames++;
                        }
                    }

                    // 音声：このフレーム時間に対応する PCM をデコードしてエンコード。
                    if (audioDecoder != null)
                    {
                        var samplesPerFrame = 44100.0 / frameRate;
                        var samplesToRead = (int)(samplesPerFrame * 2); // stereo
                        if (samplesToRead <= 0) samplesToRead = 1;

                        var read = audioDecoder.DecodeAudio(Time.FromSeconds(audioSamplesWritten / 44100.0), audioBuffer);
                        if (read > 0)
                        {
                            var toEncode = new float[read];
                            audioBuffer.AsSpan(0, read).CopyTo(toEncode);
                            encoder.EncodeAudio(toEncode);
                            audioSamplesWritten += read;
                        }
                    }

                    var progressValue = (i + 1) / (double)totalFrames;
                    ((IProgress<double>)progress).Report(progressValue);
                    frameTime += frameInterval;
                }
                }
                finally
                {
                    // キャンセル時も Flush して途中までの有効な MP4 を残す。
                    audioDecoder?.Dispose();
                    encoder.Flush();
                }

                return renderedFrames;
            });

            ExportStatus = $"書き出し完了: {outputPath} ({result} フレーム)";
            System.Diagnostics.Debug.WriteLine($"MP4 書き出し完了: {outputPath} ({result} フレーム)");
        }
        catch (OperationCanceledException)
        {
            // キャンセル時も Flush 済みの動画は途中まで有効なのでファイルは残す。
            ExportStatus = "書き出しを中止しました";
            System.Diagnostics.Debug.WriteLine("MP4 書き出しを中止しました");
        }
        catch (Exception ex)
        {
            ExportStatus = $"書き出しに失敗しました: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"MP4 書き出しに失敗しました: {ex.Message}");
            try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { /* 無視 */ }
        }
        finally
        {
            _exportCts?.Dispose();
            _exportCts = null;
            ExportProgress = 1;
            IsExporting = false;
        }
    }

    /// <summary>書き出しを中止する。</summary>
    public void CancelExport() => _exportCts?.Cancel();

    /// <summary>動画ファイルをインポートして新しい VideoLayer を作成する。</summary>
    public void ImportVideo(string filePath)
    {
        var comp = Composition.ActiveComposition;
        if (comp == null || string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;

        try
        {
            using var decoder = new FFmpegDecoder(filePath);
            var info = decoder.GetInfo();

            var media = new VideoMediaSource(
                id: "media_" + System.Guid.NewGuid().ToString("N").Substring(0, 8),
                name: System.IO.Path.GetFileName(filePath),
                filePath: filePath,
                pixelWidth: info.Width,
                pixelHeight: info.Height,
                frameRate: info.FrameRate,
                duration: info.Duration);
            _project.AddMedia(media);

            var layer = new VideoLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), System.IO.Path.GetFileNameWithoutExtension(filePath))
            {
                MediaId = media.Id,
                Media = media,
                EndTime = comp.Duration < info.Duration ? comp.Duration : info.Duration,
            };
            layer.Transform.Position = ComputeNewLayerPosition(comp, layer);

            _commandHistory.Execute(new AddLayerCommand(comp, layer));
            RefreshAfterModelChange(layer);
            InitializeMediaCache(comp);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"動画の読み込みに失敗しました: {ex.Message}");
        }
    }

    /// <summary>音声ファイルをインポートして新しい AudioLayer を作成する。</summary>
    public void ImportAudio(string filePath)
    {
        var comp = Composition.ActiveComposition;
        if (comp == null || string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;

        try
        {
            using var decoder = new FFmpegDecoder(filePath);
            var info = decoder.GetInfo();

            var media = new AudioMediaSource(
                id: "media_" + System.Guid.NewGuid().ToString("N").Substring(0, 8),
                name: System.IO.Path.GetFileName(filePath),
                filePath: filePath,
                sampleRate: info.SampleRate > 0 ? info.SampleRate : 44100,
                channels: info.Channels > 0 ? info.Channels : 2,
                duration: info.Duration);
            _project.AddMedia(media);

            var layer = new AudioLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), System.IO.Path.GetFileNameWithoutExtension(filePath))
            {
                MediaId = media.Id,
                Media = media,
                EndTime = comp.Duration < info.Duration ? comp.Duration : info.Duration,
            };

            _commandHistory.Execute(new AddLayerCommand(comp, layer));
            RefreshAfterModelChange(layer);
            InitializeMediaCache(comp);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"音声の読み込みに失敗しました: {ex.Message}");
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
            layer.Transform.Position = ComputeNewLayerPosition(comp, layer);

            _commandHistory.Execute(new AddLayerCommand(comp, layer));
            RefreshAfterModelChange(layer);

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

        // アクティブコンポジションを選択状態へ反映 (切替イベントは発火させない)。
        var active = project.ActiveComposition;
        _selectedComposition = Compositions.FirstOrDefault(c => c.Model == active);
        OnPropertyChanged(nameof(SelectedComposition));
    }

    /// <summary>プロジェクトパネルからの新規コンポジション要求 (MainViewModel が処理する)。</summary>
    public event Action? NewCompositionRequested;

    /// <summary>プロジェクトパネルからの画像読み込み要求 (MainViewModel が処理する)。</summary>
    public event Action<string>? ImageImportRequested;

    public void RaiseNewCompositionRequested() => NewCompositionRequested?.Invoke();

    public void RaiseImageImported(string filePath) => ImageImportRequested?.Invoke(filePath);

    /// <summary>アクティブコンポジションの切替要求 (MainViewModel が処理する)。</summary>
    public event Action<MotionStudio.Core.Composition>? SwitchCompositionRequested;

    private CompositionViewModelWrapper? _selectedComposition;

    /// <summary>選択中のコンポジション (プロジェクトパネルのセレクター)。</summary>
    public CompositionViewModelWrapper? SelectedComposition
    {
        get => _selectedComposition;
        set
        {
            if (SetProperty(ref _selectedComposition, value) && value != null)
            {
                SwitchCompositionRequested?.Invoke(value.Model);
            }
        }
    }

    /// <summary>イベントを発火せずに選択状態だけを更新する。</summary>
    public void SelectComposition(MotionStudio.Core.Composition composition)
    {
        _selectedComposition = Compositions.FirstOrDefault(c => c.Model == composition);
        OnPropertyChanged(nameof(SelectedComposition));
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
