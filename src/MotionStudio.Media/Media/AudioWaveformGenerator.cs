namespace MotionStudio.Media.Media;

using MotionStudio.Core;

/// <summary>
/// Generates waveform data (peak values per time segment) from decoded audio for timeline display.
/// </summary>
public sealed class AudioWaveformGenerator
{
    private readonly IMediaDecoder _decoder;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudioWaveformGenerator"/> class.
    /// </summary>
    /// <param name="decoder">The media decoder to read audio from.</param>
    public AudioWaveformGenerator(IMediaDecoder decoder)
    {
        _decoder = decoder ?? throw new ArgumentNullException(nameof(decoder));
    }

    /// <summary>
    /// Generates peak values for each time segment of the audio.
    /// </summary>
    /// <param name="segmentDuration">Duration of each segment.</param>
    /// <param name="totalDuration">Total duration to generate peaks for.</param>
    /// <returns>An array of peak amplitude values (0.0 to 1.0), one per segment.</returns>
    public float[] GeneratePeaks(Time segmentDuration, Time totalDuration)
    {
        if (segmentDuration.Ticks <= 0) throw new ArgumentOutOfRangeException(nameof(segmentDuration));
        if (totalDuration.Ticks <= 0) throw new ArgumentOutOfRangeException(nameof(totalDuration));

        var segmentCount = (int)Math.Ceiling((double)totalDuration.Ticks / segmentDuration.Ticks);
        var peaks = new float[segmentCount];

        var samplesPerSegment = segmentDuration.Ticks / (double)Time.TicksPerSecond;
        var sampleBuffer = new float[4096];
        var currentTime = Time.Zero;

        for (var i = 0; i < segmentCount; i++)
        {
            var segmentEnd = currentTime + segmentDuration;
            var segmentMax = 0f;

            // Decode audio in chunks until we pass the segment end.
            while (currentTime < segmentEnd)
            {
                var read = _decoder.DecodeAudio(currentTime, sampleBuffer);
                if (read == 0) break;

                for (var s = 0; s < read; s++)
                {
                    var abs = MathF.Abs(sampleBuffer[s]);
                    if (abs > segmentMax) segmentMax = abs;
                }

                currentTime = currentTime + Time.FromSeconds(read / 48000.0);
                if (currentTime >= segmentEnd) break;
            }

            peaks[i] = MathF.Min(segmentMax, 1.0f);
            currentTime = segmentEnd;
        }

        return peaks;
    }

    /// <summary>
    /// Generates peak values with a fixed number of segments across the whole duration.
    /// </summary>
    /// <param name="segmentCount">Number of segments.</param>
    /// <param name="totalDuration">Total duration.</param>
    /// <returns>An array of peak amplitude values (0.0 to 1.0).</returns>
    public float[] GeneratePeaks(int segmentCount, Time totalDuration)
    {
        if (segmentCount <= 0) throw new ArgumentOutOfRangeException(nameof(segmentCount));
        var segmentDuration = new Time(totalDuration.Ticks / segmentCount);
        return GeneratePeaks(segmentDuration, totalDuration);
    }
}
