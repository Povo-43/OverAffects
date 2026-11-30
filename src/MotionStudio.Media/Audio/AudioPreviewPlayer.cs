namespace MotionStudio.Media.Audio;

using System;
using System.Threading;
using MotionStudio.Core;
using MotionStudio.Media.Media;

/// <summary>
/// プレビュー用の音声再生。FFmpegDecoder で PCM をデコードし、
/// 環境に応じた IAudioSink へストリーミングする。
/// </summary>
public sealed class AudioPreviewPlayer : IDisposable
{
    private readonly Func<IAudioSink?> _sinkFactory;
    private CancellationTokenSource? _cts;
    private Thread? _feedThread;
    private readonly object _gate = new();

    /// <summary>コンストラクタ。</summary>
    /// <param name="sinkFactory">音声出力の生成関数 (未指定なら環境既定)。</param>
    public AudioPreviewPlayer(Func<IAudioSink?>? sinkFactory = null)
    {
        _sinkFactory = sinkFactory ?? AudioSinkFactory.CreateDefault;
    }

    /// <summary>指定メディアの指定メディア時刻から再生を開始する (既存の再生は停止)。</summary>
    public void Play(string filePath, Time mediaStart, float volume)
    {
        lock (_gate)
        {
            StopInternal();

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _feedThread = new Thread(() => FeedLoop(filePath, mediaStart, volume, token))
            {
                IsBackground = true,
                Name = "AudioPreviewPlayer",
            };
            _feedThread.Start();
        }
    }

    /// <summary>再生を停止する。</summary>
    public void Stop()
    {
        lock (_gate)
        {
            StopInternal();
        }
    }

    private void StopInternal()
    {
        _cts?.Cancel();
        // デコード/書き込み 1 回分のブロック時間内で終了するのを待つ。
        _feedThread?.Join(300);
        _feedThread = null;
        _cts?.Dispose();
        _cts = null;
    }

    private static void FeedLoop(string filePath, Time mediaStart, float volume, CancellationToken token)
    {
        IAudioSink? sink = null;
        try
        {
            sink = AudioSinkFactory.CreateDefault();
            if (sink is not { IsAvailable: true }) return;

            using var decoder = new FFmpegDecoder(filePath);

            // 最初のチャンクをデコードしてフォーマットを確定する。
            var chunk = new float[8192 * 2];
            var read = decoder.DecodeAudio(mediaStart, chunk);
            if (read <= 0) return;

            var sampleRate = decoder.AudioSampleRate;
            var channels = decoder.AudioChannels;
            if (sampleRate <= 0 || channels <= 0) return;

            sink.Start(sampleRate, channels);

            var mediaSeconds = mediaStart.ToSeconds();
            while (!token.IsCancellationRequested && read > 0)
            {
                ApplyVolume(chunk, read, volume);
                sink.Write(chunk, read / channels);

                mediaSeconds += read / (double)channels / sampleRate;
                read = decoder.DecodeAudio(Time.FromSeconds(mediaSeconds), chunk);
            }
        }
        catch (OperationCanceledException)
        {
            // 通常の停止。
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"音声再生に失敗しました: {ex.Message}");
        }
        finally
        {
            sink?.Dispose();
        }
    }

    private static void ApplyVolume(float[] samples, int count, float volume)
    {
        if (volume >= 0.999f && volume <= 1.001f) return;
        for (var i = 0; i < count; i++)
        {
            samples[i] *= volume;
        }
    }

    public void Dispose()
    {
        Stop();
    }
}
