namespace MotionStudio.Storage;

using MotionStudio.Core.Project;
using MotionStudio.Storage.Models;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// .oaffects プロジェクトパッケージ (ZIP アーカイブ) の保存・読み込みを担当する。
///
/// アーカイブ構成:
///   manifest.json      - プロジェクトのマニフェスト (バージョン、メタデータ等)
///   project.json       - プロジェクト本体の JSON シリアライズデータ
///   assets/            - 組み込みメディアファイル (相対パスで manifest から参照)
///   thumbnails/        - サムネイル画像
///   preview/           - プレビュー動画/画像
/// </summary>
public sealed class ProjectArchive : IDisposable
{
    private const string ManifestEntry = "manifest.json";
    private const string ProjectEntry = "project.json";
    private const string AssetsDir = "assets/";
    private const string ThumbnailsDir = "thumbnails/";
    private const string PreviewDir = "preview/";

    private readonly IStorageLogger _logger;
    private readonly ProjectSerializer _serializer;

    public ProjectArchive() : this(new ConsoleStorageLogger(), new ProjectSerializer()) { }

    public ProjectArchive(IStorageLogger logger, IProjectSerializer serializer)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _serializer = serializer as ProjectSerializer
            ?? throw new ArgumentException("ProjectSerializer インスタンスが必要です。", nameof(serializer));
    }

    /// <summary>
    /// プロジェクトを .oaffects パッケージとして保存する。
    /// </summary>
    /// <param name="project">保存対象のプロジェクト。</param>
    /// <param name="filePath">保存先 .oaffects ファイルパス。</param>
    /// <param name="assetFiles">アーカイブに含めるアセットファイル (キー: アーカイブ内相対パス, 値: 実ファイルパス)。</param>
    /// <param name="thumbnailFiles">サムネイルファイル。</param>
    /// <param name="previewFiles">プレビューファイル。</param>
    public void SavePackage(Project project, string filePath,
        IDictionary<string, string>? assetFiles = null,
        IDictionary<string, string>? thumbnailFiles = null,
        IDictionary<string, string>? previewFiles = null)
    {
        if (project == null) throw new ArgumentNullException(nameof(project));
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException(nameof(filePath));

        try
        {
            _logger.Information($"プロジェクトパッケージを保存します: {filePath}");
            Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? string.Empty);

            // 一時的にメモリストリームへ ZIP を構築し、最後にファイルへコピー (アトミックに近い)。
            using var memoryStream = new MemoryStream();
            using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
            {
                // project.json
                var projectDto = _serializer.ToDto(project);
                var projectJson = _serializer.SerializeDto(projectDto);
                AddEntry(archive, ProjectEntry, projectJson);

                // manifest.json
                var manifest = new ManifestDto
                {
                    Version = project.Version,
                    ProjectId = project.Id,
                    ProjectName = project.Name,
                    CreatedAt = DateTime.UtcNow.ToString("o"),
                    ModifiedAt = DateTime.UtcNow.ToString("o"),
                    AssetCount = assetFiles?.Count ?? 0,
                };
                var manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                });
                AddEntry(archive, ManifestEntry, manifestJson);

                // アセット / サムネイル / プレビュー
                AddFiles(archive, assetFiles, AssetsDir);
                AddFiles(archive, thumbnailFiles, ThumbnailsDir);
                AddFiles(archive, previewFiles, PreviewDir);
            }

            File.WriteAllBytes(filePath, memoryStream.ToArray());
            _logger.Information($"パッケージの保存が完了しました: {filePath}");
        }
        catch (Exception ex) when (!(ex is StorageException))
        {
            _logger.Error("プロジェクトパッケージの保存に失敗しました。", ex);
            throw new StorageException("SavePackage", $"パッケージの保存に失敗しました: {filePath}", ex);
        }
    }

    /// <summary>
    /// .oaffects パッケージからプロジェクトを読み込む。
    /// </summary>
    /// <param name="filePath">読み込み元 .oaffects ファイルパス。</param>
    /// <param name="extractTo">アセット等の展開先ディレクトリ (省略時は一時ディレクトリ)。</param>
    /// <returns>読み込まれたプロジェクト。</returns>
    public Project LoadPackage(string filePath, string? extractTo = null)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException(nameof(filePath));
        if (!File.Exists(filePath)) throw new FileNotFoundException("パッケージファイルが見つかりません。", filePath);

        var tempDir = extractTo ?? Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            _logger.Information($"プロジェクトパッケージを読み込みます: {filePath}");
            Directory.CreateDirectory(tempDir);
            ZipFile.ExtractToDirectory(filePath, tempDir, overwriteFiles: true);

            var manifestPath = Path.Combine(tempDir, ManifestEntry);
            var projectPath = Path.Combine(tempDir, ProjectEntry);

            ManifestDto? manifest = null;
            if (File.Exists(manifestPath))
            {
                var manifestJson = File.ReadAllText(manifestPath);
                manifest = JsonSerializer.Deserialize<ManifestDto>(manifestJson, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                });
                _logger.Information($"マニフェストを読み込みました: version={manifest?.Version}, project={manifest?.ProjectName}");
            }

            if (!File.Exists(projectPath))
                throw new StorageException("LoadPackage", $"パッケージに {ProjectEntry} が含まれていません。");

            var project = _serializer.Load(projectPath);
            project.FilePath = filePath;

            // マニフェストのプロジェクト名/バージョンを反映 (ID は不変更)
            if (manifest != null)
            {
                project.Name = manifest.ProjectName;
                project.Version = manifest.Version;
            }

            _logger.Information($"パッケージの読み込みが完了しました: {project.Id}");
            return project;
        }
        catch (Exception ex) when (!(ex is StorageException && !(ex is FileNotFoundException)))
        {
            _logger.Error("プロジェクトパッケージの読み込みに失敗しました。", ex);
            throw new StorageException("LoadPackage", $"パッケージの読み込みに失敗しました: {filePath}", ex);
        }
    }

    /// <summary>
    /// アーカイブ内のアセットファイルを指定ディレクトリへ抽出する。
    /// </summary>
    public void ExtractAssets(string filePath, string outputDirectory)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException(nameof(filePath));
        if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentNullException(nameof(outputDirectory));
        if (!File.Exists(filePath)) throw new FileNotFoundException("パッケージファイルが見つかりません。", filePath);

        Directory.CreateDirectory(outputDirectory);
        ZipFile.ExtractToDirectory(filePath, outputDirectory, overwriteFiles: true);
        _logger.Information($"アセットを抽出しました: {outputDirectory}");
    }

    private static void AddEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(content);
    }

    private static void AddFiles(ZipArchive archive, IDictionary<string, string>? files, string dirPrefix)
    {
        if (files == null) return;
        foreach (var kv in files)
        {
            var archivePath = dirPrefix + kv.Key.Replace('\\', '/');
            if (!File.Exists(kv.Value))
            {
                // 存在しないファイルはスキップ (警告は caller 側で)
                continue;
            }
            archive.CreateEntryFromFile(kv.Value, archivePath, CompressionLevel.Optimal);
        }
    }

    public void Dispose()
    {
        // 現在保持するリソースはない。
    }
}
