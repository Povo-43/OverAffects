namespace MotionStudio.Media.Media;

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using Microsoft.Extensions.Logging;
using MotionStudio.Core;
using MotionStudio.Media.Abstractions;
using static FFmpeg.AutoGen.ffmpeg;

/// <summary>
/// FFmpeg-based H.264/AAC MP4 encoder using FFmpeg.AutoGen P/Invoke bindings.
/// </summary>
/// <remarks>
/// Encodes raw RGB24 video frames and interleaved float PCM audio into an MP4 container
/// using libavcodec (H.264) and libavformat (MP4 muxer).
///
/// Platform notes:
///   - Windows/Linux: FFmpeg shared libraries (avformat, avcodec, avutil, swscale) must be
///     discoverable at runtime.
///   - Android: FFmpeg native libraries must be bundled and loaded before any P/Invoke call.
///     FFmpeg.AutoGen declares P/Invoke methods only; it does not ship native binaries.
/// </remarks>
public unsafe sealed class FFmpegEncoder : IMediaEncoder
{
    private readonly string _outputPath;
    private readonly ILogger? _logger;
    private bool _disposed;

    private AVFormatContext* _formatContext;
    private AVCodecContext* _videoCodecContext;
    private AVCodecContext* _audioCodecContext;
    private AVStream* _videoStream;
    private AVStream* _audioStream;
    private AVFrame* _videoFrame;
    private AVFrame* _audioFrame;
    private SwsContext* _swsContext;
    private int _swsSrcWidth;
    private int _swsSrcHeight;
    private AVPacket* _packet;

    private int _videoWidth;
    private int _videoHeight;
    private double _videoFrameRate;
    private int _audioSampleRate;
    private int _audioChannels;

    private long _nextVideoPts;
    private long _nextAudioPts;

    private bool _flushed;

    /// <summary>
    /// Initializes a new instance of the <see cref="FFmpegEncoder"/> class.
    /// </summary>
    /// <param name="outputPath">Output MP4 file path.</param>
    /// <param name="videoWidth">Video width in pixels.</param>
    /// <param name="videoHeight">Video height in pixels.</param>
    /// <param name="frameRate">Video frame rate in fps.</param>
    /// <param name="audioSampleRate">Audio sample rate in Hz (0 to disable audio).</param>
    /// <param name="audioChannels">Number of audio channels.</param>
    /// <param name="logger">Optional logger.</param>
    public FFmpegEncoder(
        string outputPath,
        int videoWidth,
        int videoHeight,
        double frameRate = 30.0,
        int audioSampleRate = 48000,
        int audioChannels = 2,
        ILogger? logger = null)
    {
        _outputPath = outputPath ?? throw new ArgumentNullException(nameof(outputPath));
        _videoWidth = videoWidth;
        _videoHeight = videoHeight;
        _videoFrameRate = frameRate > 0 ? frameRate : 30.0;
        _audioSampleRate = audioSampleRate;
        _audioChannels = audioChannels;
        _logger = logger;

        _formatContext = null;
        _videoCodecContext = null;
        _audioCodecContext = null;
        _videoStream = null;
        _audioStream = null;
        _videoFrame = null;
        _audioFrame = null;
        _swsContext = null;
        _packet = null;

        Initialize();
    }

    /// <summary>Encodes a single video frame.</summary>
    public void EncodeVideoFrame(VideoFrameInput frame)
    {
        EnsureNotDisposed();
        if (_videoCodecContext == null) return;

        var inputWidth = frame.Width;
        var inputHeight = frame.Height;
        var data = frame.Data.Span;

        // Convert RGB24 input to the encoder's pixel format (YUV420P) if needed.
        if (_videoCodecContext->pix_fmt != AVPixelFormat.AV_PIX_FMT_RGB24)
        {
            if (_swsContext == null ||
                _swsSrcWidth != inputWidth || _swsSrcHeight != inputHeight)
            {
                if (_swsContext != null) sws_freeContext(_swsContext);
                _swsContext = sws_getContext(
                    inputWidth, inputHeight, AVPixelFormat.AV_PIX_FMT_RGB24,
                    _videoWidth, _videoHeight, (AVPixelFormat)_videoCodecContext->pix_fmt,
                    SWS_BILINEAR, null, null, null);
                if (_swsContext == null)
                {
                    throw new FFmpegException("Failed to create video scaling context.");
                }
                _swsSrcWidth = inputWidth;
                _swsSrcHeight = inputHeight;
            }

            if (av_frame_get_buffer(_videoFrame, 0) < 0)
            {
                throw new FFmpegException("Failed to allocate video frame buffer.");
            }

            var rgbBuffer = Marshal.AllocHGlobal(inputWidth * inputHeight * 3);
            try
            {
                data.CopyTo(new Span<byte>((byte*)rgbBuffer.ToPointer(), data.Length));

                var srcData = new byte*[8];
                var srcStride = new int[8];
                srcData[0] = (byte*)rgbBuffer.ToPointer();
                srcStride[0] = inputWidth * 3;

                var dstData = new byte*[1];
                var dstLinesize = new int[1];
                dstData[0] = _videoFrame->extended_data[0];
                var dstLinesizePtr = (int*)&_videoFrame->linesize;
                dstLinesize[0] = dstLinesizePtr[0];

                sws_scale(_swsContext, srcData, srcStride, 0, inputHeight,
                    dstData, dstLinesize);
            }
            finally
            {
                Marshal.FreeHGlobal(rgbBuffer);
            }
        }
        else
        {
            if (av_frame_make_writable(_videoFrame) < 0)
            {
                throw new FFmpegException("Failed to make video frame writable.");
            }
            data.CopyTo(new Span<byte>((byte*)_videoFrame->extended_data[0], data.Length));
        }

        _videoFrame->pts = _nextVideoPts++;
        SendVideoFrame();
    }

    /// <summary>Encodes PCM audio samples.</summary>
    public void EncodeAudio(ReadOnlySpan<float> samples)
    {
        EnsureNotDisposed();
        if (_audioCodecContext == null || samples.IsEmpty) return;

        var frameSize = _audioCodecContext->frame_size;
        var offset = 0;

        while (offset < samples.Length)
        {
            var remainingSamples = (samples.Length - offset) / _audioChannels;
            if (remainingSamples <= 0) break;
            var toEncode = Math.Min(frameSize, remainingSamples);

            if (_audioFrame == null || _audioFrame->nb_samples < toEncode)
            {
                if (_audioFrame != null)
                {
                    var af = _audioFrame;
                    av_frame_free(&af);
                    _audioFrame = null;
                }
                _audioFrame = av_frame_alloc();
                _audioFrame->sample_rate = _audioSampleRate;
                _audioFrame->format = (int)_audioCodecContext->sample_fmt;
                _audioFrame->nb_samples = toEncode;
                AVChannelLayout chLayout;
                var chLayoutPtr = Marshal.AllocHGlobal(Marshal.SizeOf<AVChannelLayout>());
                try
                {
                    av_channel_layout_default((AVChannelLayout*)chLayoutPtr.ToPointer(), _audioChannels);
                    chLayout = *(AVChannelLayout*)chLayoutPtr.ToPointer();
                }
                finally
                {
                    Marshal.FreeHGlobal(chLayoutPtr);
                }
                _audioFrame->ch_layout = chLayout;
                if (av_frame_get_buffer(_audioFrame, 0) < 0)
                {
                    throw new FFmpegException("Failed to allocate audio frame buffer.");
                }
            }

            // Deinterleave: FFmpeg float planar expects per-channel planes.
            var dataPtr = (byte**)&_audioFrame->data;
            for (var ch = 0; ch < _audioChannels; ch++)
            {
                var dst = (float*)dataPtr[ch];
                for (var s = 0; s < toEncode; s++)
                {
                    dst[s] = samples[offset + s * _audioChannels + ch];
                }
            }
            _audioFrame->pts = _nextAudioPts;
            _nextAudioPts += toEncode;

            SendAudioFrame(toEncode);
            offset += toEncode * _audioChannels;
        }
    }

    /// <summary>Flushes the encoder and finalizes the output file.</summary>
    public void Flush()
    {
        EnsureNotDisposed();
        if (_flushed) return;
        _flushed = true;

        // Flush video encoder.
        if (_videoCodecContext != null)
        {
            SendVideoFrame(flush: true);
        }

        // Flush audio encoder.
        if (_audioCodecContext != null)
        {
            SendAudioFrame(0, flush: true);
        }

        // Write trailer.
        if (_formatContext != null)
        {
            av_write_trailer(_formatContext);
        }

        _logger?.LogInformation("Finished encoding to {OutputPath}", _outputPath);
    }

    private void Initialize()
    {
        // Allocate output context for MP4.
        AVFormatContext* fmt = null;
        if (avformat_alloc_output_context2(&fmt, null, "mp4", _outputPath) < 0 || fmt == null)
        {
            throw new FFmpegException("Failed to allocate output format context.");
        }
        _formatContext = fmt;

        // Video stream.
        if (_videoWidth > 0 && _videoHeight > 0)
        {
            AddVideoStream();
        }

        // Audio stream.
        if (_audioSampleRate > 0 && _audioChannels > 0)
        {
            AddAudioStream();
        }

        // Open output file.
        if ((_formatContext->oformat->flags & AVFMT_NOFILE) == 0)
        {
            AVIOContext* pb = null;
            if (avio_open(&pb, _outputPath, AVIO_FLAG_WRITE) < 0)
            {
                throw new FFmpegException($"Could not open output file '{_outputPath}'.");
            }
            _formatContext->pb = pb;
        }

        if (avformat_write_header(_formatContext, null) < 0)
        {
            throw new FFmpegException("Failed to write output header.");
        }

        _packet = av_packet_alloc();
    }

    private void AddVideoStream()
    {
        var codec = avcodec_find_encoder(AVCodecID.AV_CODEC_ID_H264);
        if (codec == null) throw new FFmpegException("H.264 encoder not found.");

        _videoStream = avformat_new_stream(_formatContext, null);
        if (_videoStream == null) throw new FFmpegException("Failed to create video stream.");

        _videoCodecContext = avcodec_alloc_context3(codec);
        if (_videoCodecContext == null) throw new FFmpegException("Failed to allocate video codec context.");

        var fps = _videoFrameRate > 0 ? _videoFrameRate : 30.0;
        _videoCodecContext->width = _videoWidth;
        _videoCodecContext->height = _videoHeight;
        _videoCodecContext->time_base = new AVRational { num = 1, den = (int)Math.Round(fps * 1000) };
        _videoCodecContext->framerate = new AVRational { num = (int)Math.Round(fps * 1000), den = 1000 };
        _videoCodecContext->pix_fmt = AVPixelFormat.AV_PIX_FMT_YUV420P;
        _videoCodecContext->gop_size = 12;
        _videoCodecContext->max_b_frames = 1;
        _videoCodecContext->bit_rate = 4_000_000;

        if (avcodec_open2(_videoCodecContext, codec, null) < 0)
        {
            throw new FFmpegException("Failed to open video codec.");
        }

        if (avcodec_parameters_from_context(_videoStream->codecpar, _videoCodecContext) < 0)
        {
            throw new FFmpegException("Failed to copy video codec parameters to stream.");
        }

        _videoStream->time_base = _videoCodecContext->time_base;

        _videoFrame = av_frame_alloc();
        _videoFrame->format = (int)_videoCodecContext->pix_fmt;
        _videoFrame->width = _videoWidth;
        _videoFrame->height = _videoHeight;
        if (av_frame_get_buffer(_videoFrame, 0) < 0)
        {
            throw new FFmpegException("Failed to allocate video frame buffer.");
        }
    }

    private void AddAudioStream()
    {
        var codec = avcodec_find_encoder(AVCodecID.AV_CODEC_ID_AAC);
        if (codec == null) throw new FFmpegException("AAC encoder not found.");

        _audioStream = avformat_new_stream(_formatContext, null);
        if (_audioStream == null) throw new FFmpegException("Failed to create audio stream.");

        _audioCodecContext = avcodec_alloc_context3(codec);
        if (_audioCodecContext == null) throw new FFmpegException("Failed to allocate audio codec context.");

        _audioCodecContext->sample_rate = _audioSampleRate;
        AVChannelLayout chLayout;
        var chLayoutPtr = Marshal.AllocHGlobal(Marshal.SizeOf<AVChannelLayout>());
        try
        {
            av_channel_layout_default((AVChannelLayout*)chLayoutPtr.ToPointer(), _audioChannels);
            chLayout = *(AVChannelLayout*)chLayoutPtr.ToPointer();
        }
        finally
        {
            Marshal.FreeHGlobal(chLayoutPtr);
        }
        _audioCodecContext->ch_layout = chLayout;
        _audioCodecContext->sample_fmt = AVSampleFormat.AV_SAMPLE_FMT_FLTP;
        _audioCodecContext->time_base = new AVRational { num = 1, den = _audioSampleRate };
        _audioCodecContext->bit_rate = 128_000;

        if (avcodec_open2(_audioCodecContext, codec, null) < 0)
        {
            throw new FFmpegException("Failed to open audio codec.");
        }

        if (avcodec_parameters_from_context(_audioStream->codecpar, _audioCodecContext) < 0)
        {
            throw new FFmpegException("Failed to copy audio codec parameters to stream.");
        }

        _audioStream->time_base = _audioCodecContext->time_base;

        _audioFrame = av_frame_alloc();
        _audioFrame->format = (int)_audioCodecContext->sample_fmt;
        _audioFrame->sample_rate = _audioSampleRate;
        _audioFrame->ch_layout = chLayout;
        _audioFrame->nb_samples = _audioCodecContext->frame_size;
        if (av_frame_get_buffer(_audioFrame, 0) < 0)
        {
            throw new FFmpegException("Failed to allocate audio frame buffer.");
        }
    }

    private void SendVideoFrame(bool flush = false)
    {
        var ret = flush ? avcodec_send_frame(_videoCodecContext, null) : avcodec_send_frame(_videoCodecContext, _videoFrame);
        if (ret < 0 && ret != AVERROR_EOF)
        {
            _logger?.LogError("Error sending video frame: {Error}", ret);
            return;
        }

        while (true)
        {
            var recv = avcodec_receive_packet(_videoCodecContext, _packet);
            if (recv == AVERROR_EOF || recv == EAGAIN) return;
            if (recv < 0)
            {
                _logger?.LogError("Error receiving video packet: {Error}", recv);
                return;
            }

            _packet->stream_index = _videoStream->index;
            av_packet_rescale_ts(_packet, _videoCodecContext->time_base, _videoStream->time_base);
            av_interleaved_write_frame(_formatContext, _packet);
            av_packet_unref(_packet);
        }
    }

    private void SendAudioFrame(int samplesEncoded, bool flush = false)
    {
        var ret = flush ? avcodec_send_frame(_audioCodecContext, null) : avcodec_send_frame(_audioCodecContext, _audioFrame);
        if (ret < 0 && ret != AVERROR_EOF)
        {
            _logger?.LogError("Error sending audio frame: {Error}", ret);
            return;
        }

        while (true)
        {
            var recv = avcodec_receive_packet(_audioCodecContext, _packet);
            if (recv == AVERROR_EOF || recv == EAGAIN) return;
            if (recv < 0)
            {
                _logger?.LogError("Error receiving audio packet: {Error}", recv);
                return;
            }

            _packet->stream_index = _audioStream->index;
            av_packet_rescale_ts(_packet, _audioCodecContext->time_base, _audioStream->time_base);
            av_interleaved_write_frame(_formatContext, _packet);
            av_packet_unref(_packet);
        }
    }

    private void EnsureNotDisposed()
    {
        if (_disposed) ThrowObjectDisposed();
    }

    private static void ThrowObjectDisposed()
    {
        throw new ObjectDisposedException(nameof(FFmpegEncoder));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (!_flushed) Flush();

        var sws = _swsContext;
        if (sws != null) { sws_freeContext(sws); _swsContext = null; }

        var videoFrame = _videoFrame;
        if (videoFrame != null) { av_frame_free(&videoFrame); _videoFrame = null; }

        var audioFrame = _audioFrame;
        if (audioFrame != null) { av_frame_free(&audioFrame); _audioFrame = null; }

        var packet = _packet;
        if (packet != null) { av_packet_free(&packet); _packet = null; }

        var videoCtx = _videoCodecContext;
        if (videoCtx != null) { avcodec_free_context(&videoCtx); _videoCodecContext = null; }

        var audioCtx = _audioCodecContext;
        if (audioCtx != null) { avcodec_free_context(&audioCtx); _audioCodecContext = null; }

        var fmt = _formatContext;
        if (fmt != null)
        {
            if ((fmt->oformat->flags & AVFMT_NOFILE) == 0 && fmt->pb != null)
            {
                var pb = fmt->pb;
                avio_closep(&pb);
            }
            avformat_free_context(fmt);
            _formatContext = null;
        }
    }

    ~FFmpegEncoder() => Dispose();
}
