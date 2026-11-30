namespace MotionStudio.Media.Audio;

/// <summary>float PCM → 16bit PCM 変換。</summary>
public static class PcmConverter
{
    /// <summary>インターリーブ float サンプル (-1..1) をインターリーブ 16bit PCM へ変換する。</summary>
    /// <param name="samples">インターリーブ float サンプル。</param>
    /// <param name="sampleCount">変換するサンプル数 (samples.Length 以下)。</param>
    public static short[] ToInt16(float[] samples, int sampleCount)
        => ToInt16(samples, 0, sampleCount);

    /// <summary>インターリーブ float サンプル (-1..1) を 16bit PCM へ変換する (開始オフセット指定)。</summary>
    public static short[] ToInt16(float[] samples, int offset, int sampleCount)
    {
        var output = new short[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            var value = samples[offset + i];
            if (value > 1f) value = 1f;
            else if (value < -1f) value = -1f;
            output[i] = (short)(value * 32767f);
        }
        return output;
    }
}
