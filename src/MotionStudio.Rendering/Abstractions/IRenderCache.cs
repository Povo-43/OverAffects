using MotionStudio.Core;

using SkiaSharp;

namespace MotionStudio.Rendering.Abstractions;

/// <summary>レンダー結果のフレームキャッシュ抽象。</summary>
public interface IRenderCache : IDisposable
{
    /// <summary>キャッシュされたフレームを取得する。ヒットしなければ null。</summary>
    /// <param name="compositionId">コンポジション ID。</param>
    /// <param name="timeTicks">ティック単位の時刻。</param>
    SKImage? Get(string compositionId, long timeTicks);

    /// <summary>フレームをキャッシュに保存する。</summary>
    /// <param name="compositionId">コンポジション ID。</param>
    /// <param name="timeTicks">ティック単位の時刻。</param>
    /// <param name="image">保存する画像。</param>
    void Put(string compositionId, long timeTicks, SKImage image);

    /// <summary>指定コンポジションのキャッシュをすべてクリアする。</summary>
    void Clear(string? compositionId = null);

    /// <summary>キャッシュエントリ数。</summary>
    int Count { get; }

    /// <summary>キャッシュ最大エントリ数（サイズ上限）。</summary>
    int MaxEntries { get; }
}
