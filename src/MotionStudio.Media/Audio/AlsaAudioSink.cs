namespace MotionStudio.Media.Audio;

using System;
using System.Runtime.InteropServices;

/// <summary>
/// Linux (ALSA libasound) 音声出力。16bit PCM インターリーブ書き込み。
/// </summary>
public sealed class AlsaAudioSink : IAudioSink
{
    private const int SndPcmStreamPlayback = 0;
    private const int SndPcmAccessRwInterleaved = 3;
    private const int SndPcmFormatS16Le = 2;

    private IntPtr _handle;
    private int _channels;
    private bool _disposed;

    public bool IsAvailable => true;

    public void Start(int sampleRate, int channels)
    {
        Stop();

        var result = snd_pcm_open(out _handle, "default", SndPcmStreamPlayback, 0);
        if (result < 0 || _handle == IntPtr.Zero)
        {
            throw new InvalidOperationException($"ALSA デバイスを開けませんでした (error {result})。");
        }
        _channels = channels;

        // ソフトリサンプル有効、遅延 0.1 秒。
        result = snd_pcm_set_params(_handle, SndPcmFormatS16Le, SndPcmAccessRwInterleaved,
            channels, (uint)sampleRate, 1, 100_000u);
        if (result < 0)
        {
            _ = snd_pcm_close(_handle);
            _handle = IntPtr.Zero;
            throw new InvalidOperationException($"ALSA パラメータ設定に失敗しました (error {result})。");
        }
    }

    public unsafe void Write(float[] samples, int frameCount)
    {
        if (_handle == IntPtr.Zero) return;
        var sampleCount = frameCount * _channels;
        var pcm = PcmConverter.ToInt16(samples, sampleCount);

        fixed (short* pcmPtr = pcm)
        {
            var written = 0;
            while (written < frameCount)
            {
                var result = snd_pcm_writei(_handle, pcmPtr + (written * _channels), frameCount - written);
                if (result == -Epipe)
                {
                    // アンダーラン: デバイスを復帰させて再試行。
                    _ = snd_pcm_prepare(_handle);
                    continue;
                }
                if (result < 0)
                {
                    return; // 復旧不能: 以降の書き込みは破棄 (次の Start で復帰)。
                }
                written += (int)result;
            }
        }
    }

    public void Stop()
    {
        if (_handle != IntPtr.Zero)
        {
            _ = snd_pcm_drop(_handle);
            _ = snd_pcm_close(_handle);
            _handle = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }

    private const int Epipe = -32; // -EPIPE (ALSA はエラーを負値で返す)

    [DllImport("libasound.so.2", SetLastError = false)]
    private static extern int snd_pcm_open(out IntPtr handle, string name, int stream, int mode);

    [DllImport("libasound.so.2")]
    private static extern int snd_pcm_set_params(IntPtr handle, int format, int access, int channels, uint rate, int softResample, uint latencyUs);

    [DllImport("libasound.so.2")]
    private static extern unsafe long snd_pcm_writei(IntPtr handle, short* buffer, long frames);

    [DllImport("libasound.so.2")]
    private static extern int snd_pcm_prepare(IntPtr handle);

    [DllImport("libasound.so.2")]
    private static extern int snd_pcm_drop(IntPtr handle);

    [DllImport("libasound.so.2")]
    private static extern int snd_pcm_close(IntPtr handle);
}
