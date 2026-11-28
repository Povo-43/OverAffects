namespace MotionStudio.Rendering.Rendering;

using MotionStudio.Core;
using MotionStudio.Rendering.Abstractions;

using SkiaSharp;

/// <summary>フレームの描画ライフサイクルを制御するレンダリングコンテキスト。</summary>
public interface IRenderContext : IDisposable
{
    /// <summary>レンダー出力先。</summary>
    IRenderTarget Target { get; }

    /// <summary>スキャンバ。描画コマンドをここに発行する。</summary>
    SKCanvas Canvas { get; }

    /// <summary>現在のコンポジション。</summary>
    Composition Composition { get; }

    /// <summary>現在の時刻。</summary>
    Time Time { get; }

    /// <summary>フレームを開始する（クリア済みキャンバスを返す）。</summary>
    void BeginFrame();

    /// <summary>フレームを終了する（描画を確定）。</summary>
    void EndFrame();
}

/// <summary>レンダラーの抽象インターフェイス。</summary>
public interface IRenderer : IDisposable
{
    /// <summary>レンダーコンテキストを開始する。</summary>
    /// <param name="target">描画先。</param>
    /// <param name="composition">描画対象のコンポジション。</param>
    /// <param name="time">描画時刻。</param>
    IRenderContext BeginFrame(IRenderTarget target, Composition composition, Time time);

    /// <summary>コンポジションをレンダーして出力画像を取得する。</summary>
    /// <param name="composition">描画対象のコンポジション。</param>
    /// <param name="time">描画時刻。</param>
    /// <param name="width">出力幅（未指定時はコンポジション幅）。</param>
    /// <param name="height">出力高さ（未指定時はコンポジション高さ）。</param>
    SKImage RenderComposition(Composition composition, Time time, int? width = null, int? height = null);

    /// <summary>レンダー用リソースを解放する。</summary>
    new void Dispose();
}
