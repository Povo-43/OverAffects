namespace MotionStudio.Rendering.Abstractions;

using SkiaSharp;
using System;

/// <summary>レンダリング出力先の抽象。 SkiaSharp の描画リソースを保持する。</summary>
public interface IRenderTarget : IDisposable
{
    /// <summary>幅（ピクセル）。</summary>
    int Width { get; }

    /// <summary>高さ（ピクセル）。</summary>
    int Height { get; }

    /// <summary>このターゲットに紐づく Skia 画像（GPU 上に留める）。</summary>
    SKImage? Image { get; }

    /// <summary>このターゲットに紐づく Skia 画面。</summary>
    SKSurface? Surface { get; }

    /// <summary>このターゲットに紐づく Skia キャンバス。</summary>
    SKCanvas? Canvas { get; }

    /// <summary>ネイティブ GPU ハンドル（プラットフォーム固有）。</summary>
    IntPtr NativeHandle { get; }
}
