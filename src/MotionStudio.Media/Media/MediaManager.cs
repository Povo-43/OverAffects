namespace MotionStudio.Media.Media;

using System.Diagnostics;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using MotionStudio.Core;
using MotionStudio.Core.Media;
using MotionStudio.Media.Abstractions;

/// <summary>
/// Manages loaded media sources, caches decoders, and creates <see cref="IMediaSource"/> instances.
/// </summary>
public sealed class MediaManager : IDisposable
{
    private readonly ILogger<MediaManager>? _logger;
    private readonly Dictionary<string, IMediaDecoder> _decoderCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IMediaSource> _loadedSources = new();
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaManager"/> class.
    /// </summary>
    /// <param name="logger">Optional logger.</param>
    public MediaManager(ILogger<MediaManager>? logger = null)
    {
        _logger = logger;
    }

    /// <summary>
    /// Loads a media file from the given path and creates the appropriate <see cref="IMediaSource"/>.
    /// </summary>
    /// <param name="filePath">Path to the media file.</param>
    /// <param name="id">Optional unique identifier. Defaults to the file name without extension.</param>
    /// <returns>The created media source.</returns>
    public IMediaSource Load(string filePath, string? id = null)
    {
        EnsureNotDisposed();
        if (string.IsNullOrEmpty(filePath)) throw new ArgumentNullException(nameof(filePath));
        if (!File.Exists(filePath)) throw new FileNotFoundException("Media file not found.", filePath);

        var decoder = GetOrCreateDecoder(filePath);
        var info = decoder.GetInfo();
        var sourceId = id ?? info.Id;

        return info.Type switch
        {
            MotionStudio.Core.Media.MediaType.Video => CreateVideoSource(sourceId, info, decoder),
            MotionStudio.Core.Media.MediaType.Audio => CreateAudioSource(sourceId, info, decoder),
            MotionStudio.Core.Media.MediaType.Image => CreateImageSource(sourceId, info, decoder),
            _ => throw new NotSupportedException($"Unsupported media type: {info.Type}"),
        };
    }

    /// <summary>
    /// Gets or creates a cached decoder for the given file path.
    /// </summary>
    public IMediaDecoder GetDecoder(string filePath)
    {
        EnsureNotDisposed();
        return GetOrCreateDecoder(filePath);
    }

    /// <summary>
    /// Gets all currently loaded media sources.
    /// </summary>
    public IReadOnlyList<IMediaSource> LoadedSources => _loadedSources.AsReadOnly();

    /// <summary>
    /// Clears all loaded sources and disposes cached decoders.
    /// </summary>
    public void UnloadAll()
    {
        EnsureNotDisposed();
        foreach (var decoder in _decoderCache.Values)
        {
            decoder.Dispose();
        }
        _decoderCache.Clear();
        _loadedSources.Clear();
        _logger?.LogInformation("Unloaded all media sources.");
    }

    private IMediaDecoder GetOrCreateDecoder(string filePath)
    {
        if (_decoderCache.TryGetValue(filePath, out var decoder))
        {
            return decoder;
        }

        var newDecoder = new FFmpegDecoder(filePath, _logger);
        _decoderCache[filePath] = newDecoder;
        _logger?.LogInformation("Loaded and cached decoder for {FilePath}", filePath);
        return newDecoder;
    }

    private static IMediaSource CreateVideoSource(string id, IMediaSourceInfo info, IMediaDecoder decoder)
    {
        return new VideoMediaSource(
            id,
            info.Name,
            info.FilePath,
            info.Width,
            info.Height,
            info.FrameRate,
            info.Duration);
    }

    private static IMediaSource CreateAudioSource(string id, IMediaSourceInfo info, IMediaDecoder decoder)
    {
        return new AudioMediaSource(
            id,
            info.Name,
            info.FilePath,
            info.SampleRate,
            info.Channels,
            info.Duration);
    }

    private static IMediaSource CreateImageSource(string id, IMediaSourceInfo info, IMediaDecoder decoder)
    {
        return new ImageMediaSource(
            id,
            info.Name,
            info.FilePath,
            info.Width,
            info.Height,
            info.Duration);
    }

    private void EnsureNotDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(MediaManager));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnloadAll();
    }

    ~MediaManager() => Dispose();
}
