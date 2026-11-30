namespace MotionStudio.Media.Media;

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using Microsoft.Extensions.Logging;
using MotionStudio.Core;
using MotionStudio.Core.Media;
using MotionStudio.Media.Abstractions;
using static FFmpeg.AutoGen.ffmpeg;

/// <summary>
/// FFmpeg-based implementation of <see cref="IMediaDecoder"/> using FFmpeg.AutoGen P/Invoke bindings.
/// </summary>
/// <remarks>
/// Supports MP4, MOV, WebM and other containers/codecs registered in FFmpeg.
/// Video frames are converted to RGB24 via <c>sws_scale</c>. Audio is decoded to interleaved float PCM.
///
/// Platform notes:
///   - Windows/Linux: FFmpeg shared libraries (avformat, avcodec, avutil, swscale, swresample) must be
///     discoverable at runtime (PATH on Windows, LD_LIBRARY_PATH on Linux).
///   - Android: FFmpeg native libraries must be bundled with the app and loaded before any P/Invoke call
///     (e.g. via System.LoadLibrary or the FFmpeg Android build). FFmpeg.AutoGen only declares P/Invoke
///     methods; it does not ship native binaries.
/// </remarks>
public unsafe sealed class FFmpegDecoder : IMediaDecoder, IDisposable
{
    private readonly string _filePath;
    private readonly ILogger? _logger;
    private bool _disposed;

    // FFmpeg native handles
    private AVFormatContext* _formatContext;
    private AVCodecContext* _videoCodecContext;
    private AVCodecContext* _audioCodecContext;
    private int _videoStreamIndex = -1;
    private int _audioStreamIndex = -1;
    private SwsContext* _swsContext;
    private int _swsSrcWidth;
    private int _swsSrcHeight;
    private SwrContext* _swrContext;
    private AVFrame* _frame;
    private AVPacket* _packet;

    // Cached stream info
    private int _videoWidth;
    private int _videoHeight;
    private double _videoFrameRate;
    private long _durationTicks;
    private int _audioSampleRate;
    private int _audioChannels;

    /// <summary>
    /// Initializes a new instance of the <see cref="FFmpegDecoder"/> class.
    /// </summary>
    /// <param name="filePath">Path to the media file.</param>
    /// <param name="logger">Optional logger.</param>
    public FFmpegDecoder(string filePath, ILogger? logger = null)
    {
        _filePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
        _logger = logger;

        _formatContext = null;
        _videoCodecContext = null;
        _audioCodecContext = null;
        _swsContext = null;
        _swrContext = null;
        _frame = null;
        _packet = null;

        OpenInput();
        FindStreams();
    }

    /// <summary>Gets information about the decoded media.</summary>
    public IMediaSourceInfo GetInfo()
    {
        EnsureNotDisposed();
        var id = System.IO.Path.GetFileNameWithoutExtension(_filePath);
        var name = System.IO.Path.GetFileName(_filePath);
        return new MediaSourceInfo(
            id,
            name,
            _filePath,
            _videoStreamIndex >= 0 ? MediaType.Video :
            _audioStreamIndex >= 0 ? MediaType.Audio :
            MediaType.Image,
            Time.FromSeconds(_durationTicks / (double)AV_TIME_BASE),
            _videoWidth,
            _videoHeight,
            _videoFrameRate,
            _audioSampleRate,
            _audioChannels,
            GetCodecName(_videoCodecContext),
            GetCodecName(_audioCodecContext));
    }

    /// <summary>Decodes a single video frame at the specified time.</summary>
    public DecodedVideoFrame? DecodeFrame(Time time)
    {
        EnsureNotDisposed();
        if (_videoStreamIndex < 0 || _videoCodecContext == null) return null;

        var targetSeconds = time.ToSeconds();
        var seekTarget = (long)(targetSeconds * AV_TIME_BASE);

        // Seek to the nearest keyframe before the requested time.
        if (av_seek_frame(_formatContext, _videoStreamIndex, seekTarget, AVSEEK_FLAG_BACKWARD) < 0)
        {
            _logger?.LogWarning("Failed to seek to {Seconds}s in {File}", targetSeconds, _filePath);
            return null;
        }

        // Flush buffered packets/frames after seek.
        avcodec_flush_buffers(_videoCodecContext);

        // Read packets until we get a decoded frame at or after the target time.
        while (av_read_frame(_formatContext, _packet) >= 0)
        {
            if (_packet->stream_index == _videoStreamIndex)
            {
                if (DecodeVideoPacket(out var frame)) return frame;
            }
            av_packet_unref(_packet);
        }

        // Try flushing the decoder (frames buffered internally).
        if (DecodeVideoPacket(out var flushedFrame, flush: true)) return flushedFrame;

        return null;
    }

    /// <summary>最後にデコードした音声のサンプルレート (デコード前に参照した場合は 0)。</summary>
    public int AudioSampleRate => _audioSampleRate;

    /// <summary>最後にデコードした音声のチャンネル数 (デコード前に参照した場合は 0)。</summary>
    public int AudioChannels => _audioChannels;

    /// <summary>Decodes PCM audio samples starting at the specified time.</summary>
    public int DecodeAudio(Time time, Span<float> samples)
    {
        EnsureNotDisposed();
        if (_audioStreamIndex < 0 || _audioCodecContext == null || samples.IsEmpty) return 0;

        var seekTarget = (long)(time.ToSeconds() * AV_TIME_BASE);
        if (av_seek_frame(_formatContext, _audioStreamIndex, seekTarget, AVSEEK_FLAG_BACKWARD) < 0)
        {
            _logger?.LogWarning("Failed to seek audio to {Seconds}s in {File}", time.ToSeconds(), _filePath);
            return 0;
        }
        avcodec_flush_buffers(_audioCodecContext);

        var totalWritten = 0;
        while (totalWritten < samples.Length)
        {
            var remaining = samples.Slice(totalWritten);
            if (DecodeAudioPacket(remaining, out var written)) return totalWritten + written;
            totalWritten += written;

            if (av_read_frame(_formatContext, _packet) < 0) break;
            if (_packet->stream_index == _audioStreamIndex)
            {
                if (!DecodeAudioPacket(samples.Slice(totalWritten), out var written2)) break;
                totalWritten += written2;
            }
            av_packet_unref(_packet);
        }

        return totalWritten;
    }

    private bool DecodeVideoPacket(out DecodedVideoFrame frame, bool flush = false)
    {
        frame = default;
        var ret = flush ? avcodec_send_packet(_videoCodecContext, null) : avcodec_send_packet(_videoCodecContext, _packet);
        if (ret < 0 && ret != AVERROR_EOF) return false;

        while (true)
        {
            var recv = avcodec_receive_frame(_videoCodecContext, _frame);
            if (recv == AVERROR_EOF || recv == EAGAIN) return false;
            if (recv < 0) return false;

            // Convert to RGB24.
            if (!ConvertFrameToRgb24(_frame, out var data, out var width, out var height)) continue;

            var pts = _frame->pts != AV_NOPTS_VALUE ? _frame->pts : _frame->pkt_dts;
            var seconds = pts / (double)AV_TIME_BASE;
            frame = new DecodedVideoFrame
            {
                Width = width,
                Height = height,
                Data = data,
                Time = Time.FromSeconds(seconds),
            };
            return true;
        }
    }

    private bool ConvertFrameToRgb24(AVFrame* frame, out byte[] data, out int width, out int height)
    {
        data = Array.Empty<byte>();
        width = frame->width;
        height = frame->height;

        // Recreate the scaling context if dimensions changed.
        if (_swsContext == null || _swsSrcWidth != width || _swsSrcHeight != height)
        {
            if (_swsContext != null) sws_freeContext(_swsContext);
            _swsContext = sws_getContext(
                width, height, (AVPixelFormat)frame->format,
                width, height, AVPixelFormat.AV_PIX_FMT_RGB24,
                SWS_BILINEAR, null, null, null);
            if (_swsContext == null)
            {
                _logger?.LogError("Failed to create sws context for {0}x{1}", width, height);
                return false;
            }
            _swsSrcWidth = width;
            _swsSrcHeight = height;
        }

        var srcData = new byte*[8];
        var srcStride = new int[8];
        var dataPtr = (byte**)&frame->data;
        var linesizePtr = (int*)&frame->linesize;
        for (var i = 0; i < 8; i++)
        {
            srcData[i] = dataPtr[i];
            srcStride[i] = linesizePtr[i];
        }

        var dstData = new byte*[1];
        var dstLinesize = new int[1];
        var rgbBuffer = Marshal.AllocHGlobal(width * height * 3);
        try
        {
            dstData[0] = (byte*)rgbBuffer.ToPointer();
            dstLinesize[0] = width * 3;

            var h = sws_scale(_swsContext, srcData, srcStride, 0, height, dstData, dstLinesize);
            if (h <= 0) return false;

            data = new byte[width * height * 3];
            Marshal.Copy(rgbBuffer, data, 0, data.Length);
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(rgbBuffer);
        }
    }

    private bool DecodeAudioPacket(Span<float> output, out int written)
    {
        written = 0;
        var ret = avcodec_send_packet(_audioCodecContext, _packet);
        if (ret < 0 && ret != AVERROR_EOF) return false;

        while (true)
        {
            var recv = avcodec_receive_frame(_audioCodecContext, _frame);
            if (recv == AVERROR_EOF || recv == EAGAIN) return true;
            if (recv < 0) return false;

            if (!ConvertFrameToInterleavedFloat(_frame, output, out var produced)) continue;
            written += produced;
            if (written >= output.Length) return true;
        }
    }

    private bool ConvertFrameToInterleavedFloat(AVFrame* frame, Span<float> output, out int written)
    {
        written = 0;
        _audioSampleRate = frame->sample_rate;
        _audioChannels = frame->ch_layout.nb_channels;
        if (_audioChannels <= 0) _audioChannels = 1;

        if (_swrContext == null)
        {
            SwrContext* swr = null;
            // Output layout matches input; output is interleaved float.
            var res = swr_alloc_set_opts2(
                &swr,
                &frame->ch_layout, AVSampleFormat.AV_SAMPLE_FMT_FLT, frame->sample_rate,
                &frame->ch_layout, (AVSampleFormat)frame->format, frame->sample_rate,
                0, null);
            if (res < 0 || swr == null || swr_init(swr) < 0)
            {
                _logger?.LogError("Failed to initialize swr resampler");
                return false;
            }
            _swrContext = swr;
        }

        // Allocate output buffer for interleaved float.
        var maxSamples = output.Length / _audioChannels;
        if (maxSamples == 0) return false;
        var outBuffer = Marshal.AllocHGlobal(maxSamples * _audioChannels * 4);
        try
        {
            var outData = stackalloc byte*[1];
            outData[0] = (byte*)outBuffer.ToPointer();

            var inData = new byte*[8];
            var inDataPtr = (byte**)&frame->data;
            for (var i = 0; i < 8; i++) inData[i] = inDataPtr[i];

            int samples;
            fixed (byte** inPtr = inData)
            {
                samples = swr_convert(_swrContext, (Byte**)outData, maxSamples, inPtr, frame->nb_samples);
            }
            if (samples <= 0) return false;

            var total = samples * _audioChannels;
            var toCopy = (int)Math.Min(total, output.Length);
            var temp = new float[toCopy];
            Marshal.Copy(outBuffer, temp, 0, toCopy);
            temp.CopyTo(output);
            written = toCopy;
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(outBuffer);
        }
    }

    private void OpenInput()
    {
        AVFormatContext* fmt = avformat_alloc_context();
        if (fmt == null) throw new FFmpegException("Failed to allocate format context.");

        var result = avformat_open_input(&fmt, _filePath, null, null);
        if (result < 0) throw new FFmpegException($"Failed to open input '{_filePath}'. Error: {result}");
        _formatContext = fmt;

        if (avformat_find_stream_info(_formatContext, null) < 0)
        {
            _logger?.LogWarning("Could not find stream info for '{File}'.", _filePath);
        }
    }

    private void FindStreams()
    {
        _durationTicks = _formatContext->duration != AV_NOPTS_VALUE ? _formatContext->duration : 0;

        for (var i = 0; i < _formatContext->nb_streams; i++)
        {
            var stream = _formatContext->streams[i];
            var codecPar = stream->codecpar;
            var codec = avcodec_find_decoder(codecPar->codec_id);
            if (codec == null) continue;

            AVCodecContext* codecCtx = avcodec_alloc_context3(codec);
            if (codecCtx == null) continue;
            avcodec_parameters_to_context(codecCtx, codecPar);

            if (avcodec_open2(codecCtx, codec, null) < 0)
            {
                avcodec_free_context(&codecCtx);
                continue;
            }

            if (codecPar->codec_type == AVMediaType.AVMEDIA_TYPE_VIDEO)
            {
                _videoStreamIndex = i;
                _videoCodecContext = codecCtx;
                _videoWidth = codecPar->width;
                _videoHeight = codecPar->height;
                _videoFrameRate = av_q2d(stream->r_frame_rate) > 0 ? av_q2d(stream->r_frame_rate) : av_q2d(stream->avg_frame_rate);
            }
            else if (codecPar->codec_type == AVMediaType.AVMEDIA_TYPE_AUDIO)
            {
                _audioStreamIndex = i;
                _audioCodecContext = codecCtx;
                _audioSampleRate = codecPar->sample_rate;
                _audioChannels = codecPar->ch_layout.nb_channels;
                if (_audioChannels <= 0) _audioChannels = 1;
            }
        }

        _frame = av_frame_alloc();
        _packet = av_packet_alloc();
    }

    private static string GetCodecName(AVCodecContext* ctx)
    {
        if (ctx == null) return string.Empty;
        return avcodec_get_name(ctx->codec_id) ?? string.Empty;
    }

    private void EnsureNotDisposed()
    {
        if (_disposed) ThrowObjectDisposed();
    }

    private static void ThrowObjectDisposed()
    {
        throw new ObjectDisposedException(nameof(FFmpegDecoder));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        var sws = _swsContext;
        if (sws != null) { sws_freeContext(sws); _swsContext = null; }

        var swr = _swrContext;
        if (swr != null) { swr_free(&swr); _swrContext = null; }

        var frame = _frame;
        if (frame != null) { av_frame_free(&frame); _frame = null; }

        var packet = _packet;
        if (packet != null) { av_packet_free(&packet); _packet = null; }

        var videoCtx = _videoCodecContext;
        if (videoCtx != null) { avcodec_free_context(&videoCtx); _videoCodecContext = null; }

        var audioCtx = _audioCodecContext;
        if (audioCtx != null) { avcodec_free_context(&audioCtx); _audioCodecContext = null; }

        var fmt = _formatContext;
        if (fmt != null) { avformat_close_input(&fmt); _formatContext = null; }
    }

    ~FFmpegDecoder() => Dispose();
}

/// <summary>
/// Immutable media source info implementation.
/// </summary>
internal sealed class MediaSourceInfo : IMediaSourceInfo
{
    public MediaSourceInfo(
        string id,
        string name,
        string filePath,
        MediaType type,
        Time duration,
        int width,
        int height,
        double frameRate,
        int sampleRate,
        int channels,
        string videoCodec,
        string audioCodec)
    {
        Id = id;
        Name = name;
        FilePath = filePath;
        Type = type;
        Duration = duration;
        Width = width;
        Height = height;
        FrameRate = frameRate;
        SampleRate = sampleRate;
        Channels = channels;
        VideoCodec = videoCodec;
        AudioCodec = audioCodec;
    }

    public MediaType Type { get; }
    public string Id { get; }
    public string Name { get; }
    public string FilePath { get; }
    public Time Duration { get; }
    public int Width { get; }
    public int Height { get; }
    public double FrameRate { get; }
    public int SampleRate { get; }
    public int Channels { get; }
    public string VideoCodec { get; }
    public string AudioCodec { get; }
}

/// <summary>FFmpeg-specific exception.</summary>
public sealed class FFmpegException : Exception
{
    public FFmpegException(string message) : base(message) { }
}
