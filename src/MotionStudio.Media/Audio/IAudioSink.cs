namespace MotionStudio.Media.Audio;

/// <summary>
/// PCM 音声の出力先。インターリーブ float 入力を受け取り、
/// 実装ごとに 16bit PCM など出力デバイスの形式へ変換する。
/// </summary>
public interface IAudioSink : IDisposable
{
    /// <summary>この環境で出力デバイスが利用できるか。</summary>
    bool IsAvailable { get; }

    /// <summary>指定フォーマットで出力を開く。</summary>
    void Start(int sampleRate, int channels);

    /// <summary>インターリーブ float サンプルを書き込む (ブロッキング)。</summary>
    /// <param name="samples">インターリーブ float サンプル。</param>
    /// <param name="frameCount">フレーム数 (= samples.Length / channels)。</param>
    void Write(float[] samples, int frameCount);

    /// <summary>出力を即座に停止して閉じる。</summary>
    void Stop();
}
