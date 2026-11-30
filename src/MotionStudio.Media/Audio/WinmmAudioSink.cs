namespace MotionStudio.Media.Audio;

using System;
using System.Runtime.InteropServices;
using System.Threading;

/// <summary>
/// Windows (winmm waveOut) 音声出力。16bit PCM ストリーミング再生。
/// </summary>
public sealed class WinmmAudioSink : IAudioSink
{
    private const int WaveMapper = -1;
    private const short FormatPcm = 1;
    private const int BufferFrames = 4096;
    private const int BufferCount = 4;

    private IntPtr _waveOut;
    private WAVEFORMATEX _format;
    private readonly WAVEHDR[] _headers = new WAVEHDR[BufferCount];
    private readonly IntPtr[] _bufferPtrs = new IntPtr[BufferCount];
    private bool _open;
    private bool _disposed;

    public bool IsAvailable => true;

    public void Start(int sampleRate, int channels)
    {
        Stop();

        _format = new WAVEFORMATEX
        {
            wFormatTag = FormatPcm,
            nChannels = (short)channels,
            nSamplesPerSec = sampleRate,
            wBitsPerSample = 16,
            nBlockAlign = (short)(channels * 2),
            nAvgBytesPerSec = sampleRate * channels * 2,
            cbSize = 0,
        };

        var result = waveOutOpen(out _waveOut, WaveMapper, ref _format, IntPtr.Zero, IntPtr.Zero, 0);
        if (result != 0)
        {
            throw new InvalidOperationException($"waveOutOpen に失敗しました (error {result})。");
        }
        _open = true;

        // 出力バッファを確保してヘッダを準備する。
        var bytesPerBuffer = BufferFrames * channels * 2;
        for (var i = 0; i < BufferCount; i++)
        {
            _bufferPtrs[i] = Marshal.AllocHGlobal(bytesPerBuffer);
            _headers[i].dwBufferLength = bytesPerBuffer;
            _headers[i].lpData = _bufferPtrs[i];
            _ = waveOutPrepareHeader(_waveOut, ref _headers[i], Marshal.SizeOf<WAVEHDR>());
        }
    }

    public unsafe void Write(float[] samples, int frameCount)
    {
        if (!_open) return;
        var channels = _format.nChannels;

        // バッファサイズ (BufferFrames) 単位に分割して書き込む。
        var offsetFrames = 0;
        while (offsetFrames < frameCount)
        {
            var chunkFrames = Math.Min(BufferFrames, frameCount - offsetFrames);
            var sampleCount = chunkFrames * channels;
            var byteCount = sampleCount * 2;

            // 空きバッファ (再生完了済み) を待つ。
            var headerIndex = -1;
            while (true)
            {
                for (var i = 0; i < BufferCount; i++)
                {
                    if ((_headers[i].dwFlags & WHDR_DONE) != 0)
                    {
                        headerIndex = i;
                        break;
                    }
                }
                if (headerIndex >= 0) break;
                Thread.Sleep(4);
            }

            ref var header = ref _headers[headerIndex];
            _ = waveOutUnprepareHeader(_waveOut, ref header, Marshal.SizeOf<WAVEHDR>());

            var pcm = PcmConverter.ToInt16(samples, offsetFrames * channels, sampleCount);
            fixed (short* pcmPtr = pcm)
            {
                Buffer.MemoryCopy(pcmPtr, (void*)header.lpData, header.dwBufferLength, byteCount);
            }
            header.dwBufferLength = byteCount;
            header.dwFlags = 0;

            _ = waveOutPrepareHeader(_waveOut, ref header, Marshal.SizeOf<WAVEHDR>());
            _ = waveOutWrite(_waveOut, ref header, Marshal.SizeOf<WAVEHDR>());
            offsetFrames += chunkFrames;
        }
    }

    public void Stop()
    {
        if (!_open) return;
        _open = false;

        _ = waveOutReset(_waveOut);
        for (var i = 0; i < BufferCount; i++)
        {
            if (_bufferPtrs[i] != IntPtr.Zero)
            {
                _ = waveOutUnprepareHeader(_waveOut, ref _headers[i], Marshal.SizeOf<WAVEHDR>());
                Marshal.FreeHGlobal(_bufferPtrs[i]);
                _bufferPtrs[i] = IntPtr.Zero;
            }
        }
        _ = waveOutClose(_waveOut);
        _waveOut = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public short wFormatTag;
        public short nChannels;
        public int nSamplesPerSec;
        public int nAvgBytesPerSec;
        public short nBlockAlign;
        public short wBitsPerSample;
        public short cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public IntPtr lpData;
        public int dwBufferLength;
        public int dwBytesRecorded;
        public IntPtr dwUser;
        public int dwFlags;
        public int dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    private const int WHDR_DONE = 0x1;

    [DllImport("winmm.dll", SetLastError = false)]
    private static extern int waveOutOpen(out IntPtr hWaveOut, int uDeviceID, ref WAVEFORMATEX lpFormat, IntPtr dwCallback, IntPtr dwInstance, int dwFlags);

    [DllImport("winmm.dll")]
    private static extern int waveOutPrepareHeader(IntPtr hWaveOut, ref WAVEHDR lpWaveOutHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveOutUnprepareHeader(IntPtr hWaveOut, ref WAVEHDR lpWaveOutHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveOutWrite(IntPtr hWaveOut, ref WAVEHDR lpWaveOutHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveOutReset(IntPtr hWaveOut);

    [DllImport("winmm.dll")]
    private static extern int waveOutClose(IntPtr hWaveOut);
}
