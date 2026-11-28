namespace MotionStudio.Storage;

using Microsoft.Data.Sqlite;

/// <summary>
/// キャッシュエントリの種類。
/// </summary>
public enum CacheEntryType
{
    /// <summary>レンダリング済みフレームのキャッシュメタデータ。</summary>
    RenderedFrame,
    /// <summary>メディアキャッシュ。</summary>
    Media,
}

/// <summary>
/// キャッシュエントリの情報。
/// </summary>
public sealed class CacheEntry
{
    public string Key { get; set; } = string.Empty;
    public CacheEntryType Type { get; set; }
    public byte[] Value { get; set; } = Array.Empty<byte>();
    public string? ContentType { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAt { get; set; }
    public long SizeBytes => Value.LongLength;
}

/// <summary>
/// SQLite をベースとしたキャッシュマネージャ。
/// レンダリング済みフレームのキャッシュメタデータとメディアキャッシュを保持する。
/// </summary>
public sealed class CacheManager : IDisposable
{
    private readonly string _connectionString;
    private readonly IStorageLogger _logger;
    private bool _disposed;

    /// <summary>
    /// 既定のキャッシュデータベースパス。
    /// </summary>
    public static string DefaultDatabasePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MotionStudio", "cache.db");

    public CacheManager(string? databasePath = null, IStorageLogger? logger = null)
    {
        _logger = logger ?? new NullStorageLogger();
        _connectionString = $"Data Source={databasePath ?? DefaultDatabasePath}";
        Initialize();
    }

    /// <summary>
    /// キャッシュエントリを保存する (既に存在する場合は upsert)。
    /// </summary>
    public void SaveCacheEntry(CacheEntry entry)
    {
        if (entry == null) throw new ArgumentNullException(nameof(entry));
        if (string.IsNullOrWhiteSpace(entry.Key)) throw new ArgumentException("キーが必要です。", nameof(entry.Key));

        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
INSERT INTO cache_entries (key, type, value, content_type, created_at, expires_at)
VALUES (@key, @type, @value, @contentType, @createdAt, @expiresAt)
ON CONFLICT(key) DO UPDATE SET
    type=excluded.type,
    value=excluded.value,
    content_type=excluded.content_type,
    created_at=excluded.created_at,
    expires_at=excluded.expires_at;";
            cmd.Parameters.AddWithValue("@key", entry.Key);
            cmd.Parameters.AddWithValue("@type", entry.Type.ToString());
            cmd.Parameters.AddWithValue("@value", entry.Value);
            cmd.Parameters.AddWithValue("@contentType", (object?)entry.ContentType ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@createdAt", entry.CreatedAt.ToString("o"));
            cmd.Parameters.AddWithValue("@expiresAt", (object?)entry.ExpiresAt?.ToString("o") ?? DBNull.Value);
            cmd.ExecuteNonQuery();

            _logger.Debug($"キャッシュエントリを保存しました: key={entry.Key}, type={entry.Type}, size={entry.SizeBytes} bytes");
        }
        catch (SqliteException ex)
        {
            _logger.Error("キャッシュエントリの保存に失敗しました。", ex);
            throw new StorageException("SaveCacheEntry", $"キャッシュの保存に失敗しました: {entry.Key}", ex);
        }
    }

    /// <summary>
    /// キャッシュエントリを取得する。存在しない、または有効期限切れの場合は null。
    /// </summary>
    public CacheEntry? GetCacheEntry(string key, CacheEntryType? type = null)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("キーが必要です。", nameof(key));

        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            if (type.HasValue)
            {
                cmd.CommandText = @"
SELECT key, type, value, content_type, created_at, expires_at
FROM cache_entries
WHERE key = @key AND type = @type;";
                cmd.Parameters.AddWithValue("@type", type.Value.ToString());
            }
            else
            {
                cmd.CommandText = @"
SELECT key, type, value, content_type, created_at, expires_at
FROM cache_entries
WHERE key = @key;";
            }
            cmd.Parameters.AddWithValue("@key", key);

            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;

            var typeValue = reader.GetString(reader.GetOrdinal("type"));
            var expiresAtValue = reader.IsDBNull(reader.GetOrdinal("expires_at"))
                ? (DateTime?)null
                : DateTime.Parse(reader.GetString(reader.GetOrdinal("expires_at")), null, System.Globalization.DateTimeStyles.RoundtripKind);

            // 有効期限チェック
            if (expiresAtValue.HasValue && expiresAtValue.Value <= DateTime.UtcNow)
            {
                // 期限切れエントリを削除
                RemoveCacheEntry(key);
                return null;
            }

            var value = (byte[])reader["value"]!;

            return new CacheEntry
            {
                Key = reader.GetString(reader.GetOrdinal("key")),
                Type = Enum.Parse<CacheEntryType>(typeValue),
                Value = value,
                ContentType = reader.IsDBNull(reader.GetOrdinal("content_type")) ? null : reader.GetString(reader.GetOrdinal("content_type")),
                CreatedAt = DateTime.Parse(reader.GetString(reader.GetOrdinal("created_at")), null, System.Globalization.DateTimeStyles.RoundtripKind),
                ExpiresAt = expiresAtValue,
            };
        }
        catch (SqliteException ex)
        {
            _logger.Error("キャッシュエントリの取得に失敗しました。", ex);
            throw new StorageException("GetCacheEntry", $"キャッシュの取得に失敗しました: {key}", ex);
        }
    }

    /// <summary>
    /// 指定キーのキャッシュエントリを削除する。
    /// </summary>
    public void RemoveCacheEntry(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return;

        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = "DELETE FROM cache_entries WHERE key = @key;";
            cmd.Parameters.AddWithValue("@key", key);
            cmd.ExecuteNonQuery();
        }
        catch (SqliteException ex)
        {
            _logger.Error("キャッシュエントリの削除に失敗しました。", ex);
            throw new StorageException("RemoveCacheEntry", $"キャッシュの削除に失敗しました: {key}", ex);
        }
    }

    /// <summary>
    /// キャッシュをクリアする。type を指定するとその種類のみクリアする。
    /// </summary>
    public void ClearCache(CacheEntryType? type = null)
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            if (type.HasValue)
            {
                cmd.CommandText = "DELETE FROM cache_entries WHERE type = @type;";
                cmd.Parameters.AddWithValue("@type", type.Value.ToString());
            }
            else
            {
                cmd.CommandText = "DELETE FROM cache_entries;";
            }
            var deleted = cmd.ExecuteNonQuery();

            _logger.Information($"キャッシュをクリアしました: type={type?.ToString() ?? "all"}, deleted={deleted} rows");
        }
        catch (SqliteException ex)
        {
            _logger.Error("キャッシュのクリアに失敗しました。", ex);
            throw new StorageException("ClearCache", "キャッシュのクリアに失敗しました。", ex);
        }
    }

    /// <summary>
    /// 有効期限が切れたエントリをすべて削除する。
    /// </summary>
    public int ExpireExpiredEntries()
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
DELETE FROM cache_entries
WHERE expires_at IS NOT NULL AND expires_at <= @now;";
            cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("o"));
            var deleted = cmd.ExecuteNonQuery();

            _logger.Debug($"期限切れキャッシュを削除しました: {deleted} rows");
            return (int)deleted;
        }
        catch (SqliteException ex)
        {
            _logger.Error("期限切れキャッシュの削除に失敗しました。", ex);
            throw new StorageException("ExpireExpiredEntries", "期限切れキャッシュの削除に失敗しました。", ex);
        }
    }

    /// <summary>
    /// データベースとテーブルを初期化する。
    /// </summary>
    private void Initialize()
    {
        var dbPath = _connectionString.Split('=', 2)[1];
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS cache_entries (
    key           TEXT PRIMARY KEY,
    type          TEXT NOT NULL,
    value         BLOB NOT NULL,
    content_type  TEXT,
    created_at    TEXT NOT NULL,
    expires_at    TEXT
);
CREATE INDEX IF NOT EXISTS idx_cache_entries_type ON cache_entries(type);
CREATE INDEX IF NOT EXISTS idx_cache_entries_expires_at ON cache_entries(expires_at);";
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
        }
    }
}
