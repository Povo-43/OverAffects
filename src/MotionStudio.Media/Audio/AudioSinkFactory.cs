namespace MotionStudio.Media.Audio;

using System;

/// <summary>環境に応じた音声出力の選択。</summary>
public static class AudioSinkFactory
{
    /// <summary>既定の選択を差し替える (Android 等プラットフォーム固有シンクの登録用)。</summary>
    public static Func<IAudioSink?>? Override { get; set; }

    /// <summary>現在の環境で利用できる音声出力を返す。利用できない場合は null。</summary>
    public static IAudioSink? CreateDefault()
    {
        if (Override != null)
        {
            return Override();
        }

        if (OperatingSystem.IsWindows())
        {
            return new WinmmAudioSink();
        }

        if (OperatingSystem.IsLinux())
        {
            return new AlsaAudioSink();
        }

        return null; // macOS など: プレビュー音声なし (書き出しには音声が入る)
    }
}
