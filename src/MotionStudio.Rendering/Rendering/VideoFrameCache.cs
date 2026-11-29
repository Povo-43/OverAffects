namespace MotionStudio.Rendering.Rendering;

using MotionStudio.Core;
using MotionStudio.Core.Media;
using MotionStudio.Rendering.Abstractions;
using SkiaSharp;
using System.Collections.Generic;

/// <summary>
/// 動画フレームのタイムベースキャッシュ。
/// 同一フレームの繰り返しデコードを避け、プレビュー応答性を向上させる。
/// Rendering は Media を参照しないため、フレーム取得関数は外部（App）から注入される。
/// </summary>
public sealed class VideoFrameCache : IVideoFrameCache, IDisposable
{
    private readonly Func<Time, SKImage?> _frameResolver;
    private readonly Dictionary<long, CachedFrame> _cache = new();
    private readonly int _maxEntries;
    private readonly LinkedList<long> _lru = new();
    private bool _disposed;

    /// <summary>コンストラクタ。</summary>
    /// <param name="frameResolver">指定時刻の動画フレームを SKImage として解決する関数。</param>
    /// <param name="maxEntries">キャッシュ最大エントリ数。</param>
    public VideoFrameCache(Func<Time, SKImage?> frameResolver, int maxEntries = 120)
    {
        _frameResolver = frameResolver ?? throw new ArgumentNullException(nameof(frameResolver));
        _maxEntries = maxEntries > 0 ? maxEntries : 120;
    }

    /// <summary>指定時刻の動画フレームを取得する（キャッシュ済みなら再利用）。</summary>
    public SKImage? GetFrame(Time time)
    {
        if (_disposed) return null;

        var key = time.Ticks;
        if (_cache.TryGetValue(key, out var cached))
        {
            // LRU 更新。
            _lru.Remove(key);
            _lru.AddLast(key);
            cached.LastAccess = System.DateTime.UtcNow;
            return cached.Image;
        }

        var image = _frameResolver(time);
        if (image == null) return null;

        // 容量オーバー時は最も古いエントリを evict。
        while (_cache.Count >= _maxEntries)
        {
            var oldest = _lru.First;
            if (oldest == null) break;
            _lru.RemoveFirst();
            if (_cache.TryGetValue(oldest.Value, out var oldEntry))
            {
                oldEntry.Image.Dispose();
                _cache.Remove(oldest.Value);
            }
        }

        var entry = new CachedFrame(image, System.DateTime.UtcNow);
        _cache[key] = entry;
        _lru.AddLast(key);
        return image;
    }

    /// <summary>キャッシュをクリアする。</summary>
    public void Clear()
    {
        foreach (var kvp in _cache) kvp.Value.Image.Dispose();
        _cache.Clear();
        _lru.Clear();
    }

    public int Count => _cache.Count;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Clear();
    }

    private sealed class CachedFrame
    {
        public CachedFrame(SKImage image, System.DateTime lastAccess)
        {
            Image = image;
            LastAccess = lastAccess;
        }

        public SKImage Image { get; }
        public System.DateTime LastAccess { get; set; }
    }
}

/// <summary>動画フレームキャッシュのインターフェース。</summary>
public interface IVideoFrameCache : IDisposable
{
    SKImage? GetFrame(Time time);
    void Clear();
    int Count { get; }
}
