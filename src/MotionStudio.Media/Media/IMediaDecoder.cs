namespace MotionStudio.Media.Media;

using MotionStudio.Core;
using MotionStudio.Media.Abstractions;

/// <summary>
/// Interface for decoding media frames and audio samples from a media file.
/// </summary>
public interface IMediaDecoder : IDisposable
{
    /// <summary>
    /// Gets information about the decoded media.
    /// </summary>
    /// <returns>Media info describing width, height, duration, frame rate, codecs, etc.</returns>
    IMediaSourceInfo GetInfo();

    /// <summary>
    /// Decodes a single video frame at the specified time.
    /// </summary>
    /// <param name="time">Presentation time to decode at.</param>
    /// <returns>
    /// A <see cref="DecodedVideoFrame"/> containing the raw RGB24 pixel data,
    /// width, height, and presentation time; or <c>null</c> if no frame exists at the time.
    /// </returns>
    DecodedVideoFrame? DecodeFrame(Time time);

    /// <summary>
    /// Decodes PCM audio samples starting at the specified time.
    /// </summary>
    /// <param name="time">Start time to decode from.</param>
    /// <param name="samples">Destination buffer for interleaved float PCM samples (one span per channel when planar, interleaved otherwise).</param>
    /// <returns>The number of samples written per channel.</returns>
    int DecodeAudio(Time time, Span<float> samples);
}

/// <summary>
/// A decoded video frame containing raw pixel data.
/// </summary>
public readonly record struct DecodedVideoFrame
{
    /// <summary>Width in pixels.</summary>
    public int Width { get; init; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; init; }

    /// <summary>Raw RGB24 pixel data (3 bytes per pixel, row-major, top-to-bottom).</summary>
    public byte[] Data { get; init; }

    /// <summary>Presentation time of the frame.</summary>
    public Time Time { get; init; }
}
