namespace MotionStudio.Core.Media;

using MotionStudio.Core;

/// <summary>メディア素材の抽象。Core における素材参照の共通インターフェイス。</summary>
public interface IMediaSource
{
    string Id { get; }
    string Name { get; }
    MediaType Type { get; }
    Time Duration { get; }
}

/// <summary>静止画メディア。</summary>
public sealed class ImageMediaSource : IMediaSource
{
    public string Id { get; }
    public string Name { get; }
    public MediaType Type => MediaType.Image;
    public Time Duration { get; }
    public string FilePath { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }

    public ImageMediaSource(string id, string name, string filePath, int pixelWidth, int pixelHeight, Time duration)
    {
        Id = id; Name = name; FilePath = filePath; PixelWidth = pixelWidth; PixelHeight = pixelHeight; Duration = duration;
    }
}

/// <summary>動画メディア。</summary>
public sealed class VideoMediaSource : IMediaSource
{
    public string Id { get; }
    public string Name { get; }
    public MediaType Type => MediaType.Video;
    public Time Duration { get; }
    public string FilePath { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    public double FrameRate { get; }

    public VideoMediaSource(string id, string name, string filePath, int pixelWidth, int pixelHeight, double frameRate, Time duration)
    {
        Id = id; Name = name; FilePath = filePath; PixelWidth = pixelWidth; PixelHeight = pixelHeight; FrameRate = frameRate; Duration = duration;
    }
}

/// <summary>音声メディア。</summary>
public sealed class AudioMediaSource : IMediaSource
{
    public string Id { get; }
    public string Name { get; }
    public MediaType Type => MediaType.Audio;
    public Time Duration { get; }
    public string FilePath { get; }
    public int SampleRate { get; }
    public int Channels { get; }

    public AudioMediaSource(string id, string name, string filePath, int sampleRate, int channels, Time duration)
    {
        Id = id; Name = name; FilePath = filePath; SampleRate = sampleRate; Channels = channels; Duration = duration;
    }
}

public enum MediaType { Image, Video, Audio }
