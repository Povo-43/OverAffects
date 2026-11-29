namespace MotionStudio.Rendering.Rendering;

using MotionStudio.Rendering.Abstractions;

using SkiaSharp;
using System;

/// <summary>フレームバッファの抽象。幅・高さとピクセルデータを保持する。</summary>
public sealed class FrameBuffer : IRenderTarget
{
    private readonly SKBitmap _bitmap;

    /// <summary>幅（ピクセル）。</summary>
    public int Width { get; }

    /// <summary>高さ（ピクセル）。</summary>
    public int Height { get; }

    /// <summary>ピクセルデータ（BGRA 形式、バイト配列）。</summary>
    public byte[] Pixels { get; }

    /// <summary>このバッファに紐づく Skia 画像。</summary>
    public SKImage? Image { get; private set; }

    /// <summary>ネイティブ GPU ハンドル（CPU ベースバッファでは常に Zero）。</summary>
    public IntPtr NativeHandle => IntPtr.Zero;

    /// <summary>このバッファに紐づく Skia 画面。</summary>
    public SKSurface? Surface { get; private set; }

    /// <summary>このバッファに紐づく Skia キャンバス。</summary>
    public SKCanvas? Canvas { get; private set; }

    /// <summary>コンストラクタ。</summary>
    public FrameBuffer(int width, int height)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));

        Width = width;
        Height = height;
        Pixels = new byte[width * height * 4];

        _bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        Image = SKImage.FromBitmap(_bitmap);
        Surface = SKSurface.Create(_bitmap.Info);
        Canvas = Surface?.Canvas;
    }

    /// <summary>ピクセルデータを最新の Skia ビットマップに反映する。</summary>
    public void RefreshFromBitmap()
    {
        Image?.Dispose();
        Image = SKImage.FromBitmap(_bitmap);
        Surface?.Dispose();
        Surface = SKSurface.Create(_bitmap.Info);
        Canvas = Surface?.Canvas;
    }

    /// <summary>ピクセルデータをクリアする。</summary>
    public void Clear()
    {
        Array.Clear(Pixels, 0, Pixels.Length);
        _bitmap.Erase(SKColors.Transparent);
        RefreshFromBitmap();
    }

    /// <summary>リソースを解放する。</summary>
    public void Dispose()
    {
        Canvas?.Dispose();
        Surface?.Dispose();
        Image?.Dispose();
        _bitmap.Dispose();
        GC.SuppressFinalize(this);
    }
}
