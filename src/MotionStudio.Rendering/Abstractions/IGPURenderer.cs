namespace MotionStudio.Rendering.Abstractions;

using MotionStudio.Core;

/// <summary>GPU レンダリング抽象化。
/// GPU リソースを CPU メモリへ不用意にコピーせず、GPU 上で直接処理する。
/// </summary>
public interface IGPURenderer : IDisposable
{
    /// <summary>GPU が利用可能か。</summary>
    bool IsGpuAvailable { get; }

    /// <summary>GPU 上のレンダーターゲットを作成する。</summary>
    IRenderTarget? CreateRenderTarget(int width, int height);

    /// <summary>指定したコンポジションを GPU 上でレンダリングする。</summary>
    /// <param name="composition">描画対象。</param>
    /// <param name="time">描画時刻。</param>
    /// <param name="width">出力幅。</param>
    /// <param name="height">出力高さ。</param>
    /// <returns>GPU 上のレンダーターゲット（CPU へコピーしない）。</returns>
    IRenderTarget? RenderToGpu(Composition composition, Time time, int width, int height);

    /// <summary>GPU レンダーターゲットからピクセルデータを読み戻す（書き出し用、必要時のみ）。</summary>
    /// <param name="target">GPU レンダーターゲット。</param>
    /// <returns>BGRA8888 バイト配列。</returns>
    byte[]? ReadPixels(IRenderTarget target);
}
