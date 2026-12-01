namespace MotionStudio.App.Android;

using MotionStudio.Media.Audio;

/// <summary>
/// Android (AudioTrack) 音声出力。16bit PCM ストリーミング再生。
/// </summary>
public sealed class AudioTrackAudioSink : IAudioSink
{
    private global::Android.Media.AudioTrack? _track;
    private int _channels;
    private bool _disposed;

    public bool IsAvailable => true;

    public void Start(int sampleRate, int channels)
    {
        Stop();
        _channels = channels;

        var channelMask = channels >= 2
            ? global::Android.Media.ChannelOut.Stereo
            : global::Android.Media.ChannelOut.Mono;
        var minBuffer = global::Android.Media.AudioTrack.GetMinBufferSize(
            sampleRate, channelMask, global::Android.Media.Encoding.Pcm16bit);

        _track = new global::Android.Media.AudioTrack.Builder()
            .SetAudioAttributes(new global::Android.Media.AudioAttributes.Builder()
                .SetUsage(global::Android.Media.AudioUsageKind.Media)
                .SetContentType(global::Android.Media.AudioContentType.Music)
                .Build())
            .SetAudioFormat(new global::Android.Media.AudioFormat.Builder()
                .SetEncoding(global::Android.Media.Encoding.Pcm16bit)
                .SetSampleRate(sampleRate)
                .SetChannelMask(channelMask)
                .Build())
            .SetTransferMode(global::Android.Media.AudioTrackMode.Stream)
            .SetBufferSizeInBytes(Math.Max(minBuffer * 4, 16384))
            .Build();
        _track.Play();
    }

    public void Write(float[] samples, int frameCount)
    {
        var track = _track;
        if (track == null) return;

        var pcm = PcmConverter.ToInt16(samples, frameCount * _channels);
        track.Write(pcm, 0, pcm.Length, global::Android.Media.WriteMode.Blocking);
    }

    public void Stop()
    {
        if (_track == null) return;
        try
        {
            _track.Stop();
            _track.Release();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"AudioTrack の停止に失敗しました: {ex.Message}");
        }
        _track = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}
