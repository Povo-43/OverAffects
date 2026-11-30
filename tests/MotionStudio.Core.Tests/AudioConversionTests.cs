using MotionStudio.Media.Audio;
using Xunit;

namespace MotionStudio.Core.Tests;

/// <summary>float PCM → 16bit PCM 変換のテスト。</summary>
public class AudioConversionTests
{
    [Fact]
    public void ToInt16_ClampsAndScales()
    {
        var pcm = PcmConverter.ToInt16(new[] { 1f, 0f, -1f, 0.5f, -0.5f, 2f, -2f }, 7);

        Assert.Equal(32767, pcm[0]);
        Assert.Equal(0, pcm[1]);
        Assert.Equal(-32767, pcm[2]);
        Assert.InRange(pcm[3], 16382, 16384);
        Assert.InRange(pcm[4], -16384, -16382);
        Assert.Equal(32767, pcm[5]); // 2.0 → クランプ
        Assert.Equal(-32767, pcm[6]);
    }

    [Fact]
    public void ToInt16_RespectsOffset()
    {
        var samples = new[] { 99f, 0.25f, 0.5f, 0.75f };
        var pcm = PcmConverter.ToInt16(samples, 1, 3);

        Assert.Equal(3, pcm.Length);
        Assert.InRange(pcm[0], 8191, 8193);
        Assert.InRange(pcm[1], 16382, 16384);
        Assert.InRange(pcm[2], 24575, 24577);
    }
}
