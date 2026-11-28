namespace MotionStudio.Core.Timeline;

using MotionStudio.Core.Animation;
using MotionStudio.Core.Layers;

/// <summary>再生ヘッドの状態。</summary>
public enum PlaybackState { Stopped, Playing, Paused }

/// <summary>タイムラインエンジン：再生ヘッド、時間管理、レイヤーアクティブ状態を管理。</summary>
public sealed class TimelineEngine : IDisposable
{
    private Time _currentTime = Time.Zero;
    private PlaybackState _state = PlaybackState.Stopped;
    private readonly Composition _composition;
    private System.Threading.Timer? _timer;

    public TimelineEngine(Composition composition)
    {
        _composition = composition ?? throw new ArgumentNullException(nameof(composition));
    }

    public Composition Composition => _composition;

    public Time CurrentTime
    {
        get => _currentTime;
        set
        {
            var clamped = System.Math.Clamp(value.Ticks, Time.Zero.Ticks, Composition.Duration.Ticks);
            _currentTime = new Time(clamped);
            CurrentTimeChanged?.Invoke(this, _currentTime);
        }
    }

    public PlaybackState State
    {
        get => _state;
        private set
        {
            if (_state == value) return;
            _state = value;
            StateChanged?.Invoke(this, _state);
        }
    }

    public bool IsPlaying => State == PlaybackState.Playing;

    public event EventHandler<Time>? CurrentTimeChanged;
    public event EventHandler<PlaybackState>? StateChanged;

    public void Play()
    {
        if (State == PlaybackState.Playing) return;
        State = PlaybackState.Playing;
        StartTimer();
    }

    public void Pause()
    {
        if (State != PlaybackState.Playing) return;
        State = PlaybackState.Paused;
        StopTimer();
    }

    public void Stop()
    {
        State = PlaybackState.Stopped;
        CurrentTime = Time.Zero;
        StopTimer();
    }

    public void Seek(Time time) => CurrentTime = time;

    /// <summary>指定フレーム番号へ移動。</summary>
    public void GoToFrame(int frame)
    {
        CurrentTime = Time.FromFrame(frame, Composition.FrameRate.Value);
    }

    /// <summary>1 フレーム進める。</summary>
    public void NextFrame()
    {
        var next = _currentTime.Ticks + Composition.FrameRate.TicksPerFrame;
        CurrentTime = new Time(next);
    }

    /// <summary>1 フレーム戻る。</summary>
    public void PreviousFrame()
    {
        var prev = _currentTime.Ticks - Composition.FrameRate.TicksPerFrame;
        CurrentTime = new Time(System.Math.Max(prev, 0));
    }

    /// <summary>指定時刻でアクティブなレイヤーを取得。</summary>
    public IEnumerable<Layer> GetActiveLayersAt(Time time)
    {
        return Composition.Layers
            .Where(l => l.Enabled && l.IsActiveAt(time))
            .OrderBy(l => Composition.Layers.IndexOf(l));
    }

    public void Dispose()
    {
        StopTimer();
        _timer?.Dispose();
    }

    private void StartTimer()
    {
        StopTimer();
        var intervalMs = (int)(1000.0 / Composition.FrameRate.Value);
        _timer = new System.Threading.Timer(_ =>
        {
            if (State != PlaybackState.Playing) return;
            CurrentTime = _currentTime + Time.FromSeconds(Composition.FrameRate.SecondsPerFrame);
            if (CurrentTime >= Composition.Duration)
            {
                State = PlaybackState.Stopped;
                StopTimer();
            }
        }, null, intervalMs, intervalMs);
    }

    private void StopTimer()
    {
        _timer?.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
    }
}
