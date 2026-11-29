namespace MotionStudio.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotionStudio.Core;
using MotionStudio.Core.Timeline;
using System.Collections.Generic;
using System.Collections.ObjectModel;

/// <summary>タイムライン・再生ヘッドのViewModel。</summary>
public partial class TimelineViewModel : ObservableObject
{
    private TimelineEngine? _engine;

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

    private readonly double _pixelsPerSecond = 100.0;

    public double PixelsPerSecond => _pixelsPerSecond;

    public ObservableCollection<TimelineLayerViewModel> TimelineLayers { get; } = new();
    public List<TimeRulerMark> TimeRulerMarks { get; } = new();

    public double RulerWidth => _engine?.Composition.Duration.ToSeconds() * _pixelsPerSecond ?? 400;

    public IRelayCommand PlayCommand { get; }
    public IRelayCommand PauseCommand { get; }
    public IRelayCommand StopCommand { get; }
    public IRelayCommand TogglePlayCommand { get; }
    public IRelayCommand NextFrameCommand { get; }
    public IRelayCommand PreviousFrameCommand { get; }
    public IRelayCommand<double> SeekCommand { get; }

    public TimelineViewModel()
    {
        PlayCommand = new RelayCommand(OnPlay);
        PauseCommand = new RelayCommand(OnPause);
        StopCommand = new RelayCommand(OnStop);
        TogglePlayCommand = new RelayCommand(OnTogglePlay);
        NextFrameCommand = new RelayCommand(OnNextFrame);
        PreviousFrameCommand = new RelayCommand(OnPreviousFrame);
        SeekCommand = new RelayCommand<double>(OnSeek);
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
        engine.CurrentTimeChanged += (_, t) =>
        {
            CurrentTimeSeconds = t.ToSeconds();
            UpdatePlayheadX();
        };
        engine.StateChanged += (_, state) => IsPlaying = state == PlaybackState.Playing;
        DurationSeconds = engine.Composition.Duration.ToSeconds();
        OnPropertyChanged(nameof(DurationSeconds));
        IsPlaying = engine.State == PlaybackState.Playing;
        BuildRulerMarks(engine.Composition);

        TimelineLayers.Clear();
        var index = 0;
        foreach (var layer in engine.Composition.Layers)
        {
            var tlv = new TimelineLayerViewModel(layer)
            {
                LeftPx = layer.StartTime.ToSeconds() * _pixelsPerSecond,
                WidthPx = (layer.EndTime.ToSeconds() - layer.StartTime.ToSeconds()) * _pixelsPerSecond,
                TopPx = index * 34
            };
            TimelineLayers.Add(tlv);
            index++;
        }
    }

    private void BuildRulerMarks(MotionStudio.Core.Composition comp)
    {
        TimeRulerMarks.Clear();
        var fps = comp.FrameRate.Value;
        var totalSec = comp.Duration.ToSeconds();
        var step = 1.0 / fps; // 1フレームごと
        for (double t = 0; t <= totalSec; t += step)
        {
            TimeRulerMarks.Add(new TimeRulerMark(t, t * _pixelsPerSecond, t % 1 < 0.001));
        }
    }

    private void UpdatePlayheadX()
    {
        if (_engine == null) return;
        PlayheadX = _engine.CurrentTime.ToSeconds() * _pixelsPerSecond;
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
        _engine.Seek(Time.FromSeconds(seconds));
        CurrentTimeSeconds = seconds;
        UpdatePlayheadX();
    }

    public double FrameWidthPixels(double secondsPerPixel) => 1;
}

/// <summary>タイムライン上の1レイヤー表示。</summary>
public sealed class TimelineLayerViewModel
{
    public TimelineLayerViewModel(MotionStudio.Core.Layers.Layer layer)
    {
        Layer = layer;
        Name = layer.Name;
        StartSeconds = layer.StartTime.ToSeconds();
        EndSeconds = layer.EndTime.ToSeconds();
    }

    public MotionStudio.Core.Layers.Layer Layer { get; }
    public string Name { get; }
    public double StartSeconds { get; }
    public double EndSeconds { get; }
    public double DurationSeconds => EndSeconds - StartSeconds;
    public double LeftPx { get; set; }
    public double WidthPx { get; set; }
    public double TopPx { get; set; }
    public bool IsSelected { get; set; }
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

public partial class InspectorViewModel : ObservableObject
{
    private LayerViewModel? _selectedLayer;

    public LayerViewModel? SelectedLayer
    {
        get => _selectedLayer;
        set { SetProperty(ref _selectedLayer, value); OnPropertyChanged(nameof(HasSelection)); }
    }

    public bool HasSelection => SelectedLayer != null;

    public string? SelectedLayerName => SelectedLayer?.Name;
}
