namespace MotionStudio.Rendering.Rendering;

using MotionStudio.Rendering.Abstractions;

using SkiaSharp;

/// <summary>レンダー結果を保持するシンプルなフレームキャッシュ。</summary>
/// <remarks>
/// キーは (compositionId, timeTicks)。サイズ上限を超えると古いエントリから eviction する。
/// GPU リソース（SKImage）を直接保持し、CPU へコピーしない。
/// </remarks>
public sealed class RenderCache : IRenderCache
{
    private sealed class CacheEntry
    {
        public required string CompositionId { get; init; }
        public required long TimeTicks { get; init; }
        public required SKImage Image { get; init; }
        public long LastAccessedTicks { get; set; }
    }

    private readonly Dictionary<(string CompositionId, long TimeTicks), CacheEntry> _entries = new();
    private readonly object _lock = new();
    private long _accessCounter;

    /// <summary>キャッシュ最大エントリ数。</summary>
    public int MaxEntries { get; }

    /// <summary>キャッシュエントリ数。</summary>
    public int Count
    {
        get
        {
            lock (_lock) return _entries.Count;
        }
    }

    /// <summary>コンストラクタ。</summary>
    public RenderCache(int maxEntries = 64)
    {
        if (maxEntries <= 0) throw new ArgumentOutOfRangeException(nameof(maxEntries));
        MaxEntries = maxEntries;
    }

    /// <summary>キャッシュされたフレームを取得する。ヒットしなければ null。</summary>
    public SKImage? Get(string compositionId, long timeTicks)
    {
        if (string.IsNullOrWhiteSpace(compositionId)) throw new ArgumentException("値を指定してください。", nameof(compositionId));

        var key = (compositionId, timeTicks);
        lock (_lock)
        {
            if (!_entries.TryGetValue(key, out var entry)) return null;

            entry.LastAccessedTicks = ++_accessCounter;
            return entry.Image;
        }
    }

    /// <summary>フレームをキャッシュに保存する。</summary>
    public void Put(string compositionId, long timeTicks, SKImage image)
    {
        if (string.IsNullOrWhiteSpace(compositionId)) throw new ArgumentException("値を指定してください。", nameof(compositionId));
        if (image == null) throw new ArgumentNullException(nameof(image));

        var key = (compositionId, timeTicks);
        lock (_lock)
        {
            // 既存エントリがあれば更新（古い画像を破棄）
            if (_entries.TryGetValue(key, out var existing))
            {
                existing.Image.Dispose();
                _entries[key] = new CacheEntry
                {
                    CompositionId = compositionId,
                    TimeTicks = timeTicks,
                    Image = image,
                    LastAccessedTicks = ++_accessCounter,
                };
                return;
            }

            // 上限を超えると最古のエントリを eviction
            if (_entries.Count >= MaxEntries)
            {
                var oldest = _entries.Values.OrderBy(e => e.LastAccessedTicks).First();
                oldest.Image.Dispose();
                _entries.Remove((oldest.CompositionId, oldest.TimeTicks));
            }

            _entries[key] = new CacheEntry
            {
                CompositionId = compositionId,
                TimeTicks = timeTicks,
                Image = image,
                LastAccessedTicks = ++_accessCounter,
            };
        }
    }

    /// <summary>指定コンポジションのキャッシュをすべてクリアする。</summary>
    public void Clear(string? compositionId = null)
    {
        lock (_lock)
        {
            if (compositionId == null)
            {
                foreach (var entry in _entries.Values) entry.Image.Dispose();
                _entries.Clear();
            }
            else
            {
                var toRemove = _entries.Where(kvp => kvp.Value.CompositionId == compositionId).ToList();
                foreach (var kvp in toRemove)
                {
                    kvp.Value.Image.Dispose();
                    _entries.Remove(kvp.Key);
                }
            }
        }
    }

    /// <summary>リソースを解放する。</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var entry in _entries.Values) entry.Image.Dispose();
            _entries.Clear();
        }
        GC.SuppressFinalize(this);
    }
}
