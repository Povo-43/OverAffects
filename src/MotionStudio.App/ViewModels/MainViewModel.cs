namespace MotionStudio.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotionStudio.Core;
using MotionStudio.Core.Layers;
using MotionStudio.Core.Media;
using MotionStudio.Core.Project;
using MotionStudio.Core.Timeline;
using MotionStudio.Core.Animation;
using MotionStudio.Media.Media;
using MotionStudio.Media.Abstractions;
using MotionStudio.Rendering.Rendering;
using MotionStudio.Rendering.Abstractions;
using SkiaSharp;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

/// <summary>アプリケーションのシェルViewModel。</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly Project _project = new() { Name = "Untitled Project" };
    private TimelineEngine? _timeline;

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
    }

    public ProjectViewModel Project { get; }
    public CompositionViewModel Composition { get; }
    public TimelineViewModel Timeline { get; }
    public InspectorViewModel Inspector { get; }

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

    private Composition CreateDefaultComposition()
    {
        var comp = new Composition("comp_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Composition 1");
        _project.AddComposition(comp);
        return comp;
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
        Inspector.SelectedLayer = null;
    }

    private void OnAddImageLayer()
    {
        var layer = new ImageLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Image Layer");
        Composition.ActiveComposition.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddTextLayer()
    {
        var layer = new TextLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Text Layer");
        Composition.ActiveComposition.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddShapeLayer()
    {
        var layer = new ShapeLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Shape Layer");
        Composition.ActiveComposition.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddSolidLayer()
    {
        var layer = new SolidLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Solid Layer");
        Composition.ActiveComposition.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddNullLayer()
    {
        var layer = new NullLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Null Layer");
        Composition.ActiveComposition.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnAddAdjustmentLayer()
    {
        var layer = new AdjustmentLayer("layer_" + System.Guid.NewGuid().ToString("N").Substring(0, 8), "Adjustment Layer");
        Composition.ActiveComposition.AddLayer(layer);
        Composition.RefreshLayers();
    }

    private void OnRemoveSelectedLayer()
    {
        var selected = Composition.SelectedLayer;
        if (selected == null) return;
        Composition.ActiveComposition.RemoveLayer(selected.Model.Id);
        Composition.RefreshLayers();
        if (Composition.SelectedLayer?.Model.Id == selected.Model.Id) Inspector.SelectedLayer = null;
    }

    private void OnPlay() => Timeline.Play();
    private void OnPause() => Timeline.Pause();
    private void OnStop() => Timeline.Stop();
    private void OnTogglePlay() => Timeline.TogglePlay();

    /// <summary>アクティブコンポジションを MP4 として書き出す。</summary>
    private async Task OnExportMp4()
    {
        var comp = Composition.ActiveComposition;
        if (comp == null) return;

        var outputPath = Path.GetTempFileName();
        try
        {
            // 拡張子を .mp4 に変更。
            outputPath = Path.ChangeExtension(outputPath, ".mp4");

            var frameRate = comp.FrameRate.Value;
            var durationSec = comp.Duration.ToSeconds();
            var totalFrames = (int)Math.Ceiling(durationSec * frameRate);
            if (totalFrames <= 0) totalFrames = 1;

            using var renderer = new CompositionRenderer();
            using var encoder = new FFmpegEncoder(
                outputPath,
                comp.Width,
                comp.Height,
                frameRate,
                audioSampleRate: 44100,
                audioChannels: 2);

            var frameInterval = Time.FromSeconds(1.0 / frameRate);
            var frameTime = Time.Zero;

            for (var i = 0; i < totalFrames; i++)
            {
                using var frameImage = renderer.RenderComposition(comp, frameTime, comp.Width, comp.Height);
                if (frameImage == null) continue;

                // SKImage -> RGB24 バイト配列に変換してエンコード。
                using var pixmap = frameImage.PeekPixels();
                if (pixmap == null) continue;

                var width = pixmap.Width;
                var height = pixmap.Height;
                var data = new byte[width * height * 3];

                // BGRA8888 (Premul) -> RGB24 変換（unsafe を使わずにスパン経由でアクセス）。
                var srcSpan = pixmap.GetPixelSpan<byte>();
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var srcIndex = (y * pixmap.RowBytes) + (x * 4);
                        var dstIndex = (y * width + x) * 3;
                        // BGRA -> RGB (B,G,R をスワップ)。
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

                frameTime += frameInterval;
            }

            encoder.Flush();

            // 書き出し完了通知（ここではログ出力のみ。実際にはファイル保存ダイアログで指定パスにコピー）。
            System.Diagnostics.Debug.WriteLine($"MP4 書き出し完了: {outputPath} ({totalFrames} フレーム)");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MP4 書き出しに失敗しました: {ex.Message}");
            throw;
        }
    }
}

public partial class ProjectViewModel : ObservableObject
{
    private readonly Project _project;

    public ProjectViewModel(Project project)
    {
        _project = project;
        Name = project.Name;
        Compositions = new ObservableCollection<CompositionViewModelWrapper>();
        foreach (var c in _project.Compositions) Compositions.Add(new CompositionViewModelWrapper(c));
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
