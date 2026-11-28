namespace MotionStudio.Media.Abstractions;

using MotionStudio.Core;

/// <summary>
/// Information about a media source (dimensions, duration, frame rate, codec).
/// </summary>
public interface IMediaSourceInfo
{
    /// <summary>Media type.</summary>
    MotionStudio.Core.Media.MediaType Type { get; }

    /// <summary>Unique identifier.</summary>
    string Id { get; }

    /// <summary>Human-readable name.</summary>
    string Name { get; }

    /// <summary>Source file path.</summary>
    string FilePath { get; }

    /// <summary>Duration of the media.</summary>
    Time Duration { get; }

    /// <summary>Video width in pixels (0 for audio-only media).</summary>
    int Width { get; }

    /// <summary>Video height in pixels (0 for audio-only media).</summary>
    int Height { get; }

    /// <summary>Video frame rate in frames per second (0 for non-video media).</summary>
    double FrameRate { get; }

    /// <summary>Audio sample rate in Hz (0 for non-audio media).</summary>
    int SampleRate { get; }

    /// <summary>Number of audio channels (0 for non-audio media).</summary>
    int Channels { get; }

    /// <summary>Video codec name (e.g. "h264", "hevc", "vp9"). Empty for non-video media.</summary>
    string VideoCodec { get; }

    /// <summary>Audio codec name (e.g. "aac", "mp3", "opus"). Empty for non-audio media.</summary>
    string AudioCodec { get; }
}
