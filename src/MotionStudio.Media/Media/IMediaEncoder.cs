namespace MotionStudio.Media.Media;

using MotionStudio.Core;

/// <summary>
/// Interface for encoding video frames and audio samples into a media file.
/// </summary>
public interface IMediaEncoder : IDisposable
{
    /// <summary>
    /// Encodes a single video frame.
    /// </summary>
    /// <param name="frame">The video frame to encode.</param>
    void EncodeVideoFrame(VideoFrameInput frame);

    /// <summary>
    /// Encodes PCM audio samples.
    /// </summary>
    /// <param name="samples">Interleaved float PCM samples (left, right, ... per frame).</param>
    void EncodeAudio(ReadOnlySpan<float> samples);

    /// <summary>
    /// Flushes the encoder and writes any remaining packets, then finalizes the output file.
    /// </summary>
    void Flush();
}

/// <summary>
/// Input data for encoding a single video frame.
/// </summary>
public readonly record struct VideoFrameInput
{
    /// <summary>Width in pixels.</summary>
    public int Width { get; init; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; init; }

    /// <summary>Raw RGB24 pixel data (3 bytes per pixel, row-major, top-to-bottom).</summary>
    public ReadOnlyMemory<byte> Data { get; init; }

    /// <summary>Presentation time of the frame.</summary>
    public Time Time { get; init; }
}
