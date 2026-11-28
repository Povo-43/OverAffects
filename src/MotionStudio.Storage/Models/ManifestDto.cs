namespace MotionStudio.Storage.Models;

using System.Text.Json.Serialization;

/// <summary>
/// manifest.json のデータ転送オブジェクト。
/// プロジェクトパッケージ (.oaffects ZIP) のマニフェストとして使用される。
/// 将来のマイグレーション対応のため、フォーマットバージョンを含む。
/// </summary>
public sealed class ManifestDto
{
    /// <summary>プロジェクトフォーマットバージョン。</summary>
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    /// <summary>プロジェクト識別子。</summary>
    [JsonPropertyName("projectId")]
    public string ProjectId { get; set; } = string.Empty;

    /// <summary>プロジェクト名。</summary>
    [JsonPropertyName("projectName")]
    public string ProjectName { get; set; } = "Untitled";

    /// <summary>作成日時 (ISO 8601 UTC)。</summary>
    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    /// <summary>最終更新日時 (ISO 8601 UTC)。</summary>
    [JsonPropertyName("modifiedAt")]
    public string ModifiedAt { get; set; } = string.Empty;

    /// <summary>使用した Storage ライブラリのバージョン。</summary>
    [JsonPropertyName("storageVersion")]
    public string StorageVersion { get; set; } = "1.0.0";

    /// <summary>ジェネレータ名。</summary>
    [JsonPropertyName("generator")]
    public string Generator { get; set; } = "MotionStudio.Storage";

    /// <summary>アセット数。</summary>
    [JsonPropertyName("assetCount")]
    public int AssetCount { get; set; }

    /// <summary>カスタムメタデータ。</summary>
    [JsonPropertyName("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new(StringComparer.Ordinal);
}
