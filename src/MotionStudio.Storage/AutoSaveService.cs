namespace MotionStudio.Storage;

using MotionStudio.Core.Project;
using System.Threading;

/// <summary>
/// タイマーベースの自動保存サービス。
/// 指定間隔ごとにプロジェクトをバックアップファイルへ保存し、古いバックアップをローテーションする。
/// Core のみに依存し、UI (Avalonia) に依存しない。
/// </summary>
public sealed class AutoSaveService : IAutoSave
{
    private readonly IStorageLogger _logger;
    private readonly IProjectSerializer _serializer;
    private Timer? _timer;
    private int _backupSequence;
    private bool _disposed;

    public bool IsEnabled { get; private set; }
    public int IntervalSeconds { get; set; } = 300;
    public int MaxBackups { get; set; } = 10;
    public Project? Project { get; set; }
    public string BackupDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MotionStudio", "Autosave");

    public event EventHandler<AutoSaveEventArgs>? Saved;
    public event EventHandler<AutoSaveErrorEventArgs>? Failed;

    public AutoSaveService() : this(new ConsoleStorageLogger(), new ProjectSerializer()) { }

    public AutoSaveService(IStorageLogger logger, IProjectSerializer serializer)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
    }

    public void Start()
    {
        if (IsEnabled) return;
        if (Project == null)
            throw new InvalidOperationException("自動保存対象のプロジェクトが設定されていません。Project プロパティを設定してください。");

        Directory.CreateDirectory(BackupDirectory);
        _backupSequence = GetNextBackupSequence();

        // 初回は間隔後、その後は繰り返し
        _timer = new Timer(OnTimerTick, null, TimeSpan.FromSeconds(IntervalSeconds), TimeSpan.FromSeconds(IntervalSeconds));
        IsEnabled = true;
        _logger.Information($"自動保存を開始しました: 間隔={IntervalSeconds}秒, ディレクトリ={BackupDirectory}");
    }

    public void Stop()
    {
        if (!IsEnabled) return;
        _timer?.Change(Timeout.Infinite, 0);
        _timer?.Dispose();
        _timer = null;
        IsEnabled = false;
        _logger.Information("自動保存を停止しました。");
    }

    public void SaveNow()
    {
        if (Project == null)
            throw new InvalidOperationException("自動保存対象のプロジェクトが設定されていません。");

        try
        {
            Directory.CreateDirectory(BackupDirectory);
            var filePath = GetNextBackupPath();
            _serializer.Save(Project, filePath);
            RotateBackups();

            _logger.Information($"手動自動保存を実行しました: {filePath}");
            Saved?.Invoke(this, new AutoSaveEventArgs(filePath));
        }
        catch (Exception ex)
        {
            _logger.Error("自動保存に失敗しました。", ex);
            Failed?.Invoke(this, new AutoSaveErrorEventArgs(ex));
        }
    }

    private void OnTimerTick(object? state)
    {
        try
        {
            SaveNow();
        }
        catch (Exception ex)
        {
            _logger.Error("自動保存タイマーでエラーが発生しました。", ex);
            Failed?.Invoke(this, new AutoSaveErrorEventArgs(ex));
        }
    }

    private string GetNextBackupPath()
    {
        var projectName = string.IsNullOrWhiteSpace(Project?.Name) ? "untitled" : Project.Name;
        var safeName = string.Join("_", projectName.Split(Path.GetInvalidFileNameChars()));
        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
        var path = Path.Combine(BackupDirectory, $"{safeName}_{timestamp}.autosave.json");
        return path;
    }

    private int GetNextBackupSequence()
    {
        try
        {
            if (!Directory.Exists(BackupDirectory)) return 0;
            var files = Directory.GetFiles(BackupDirectory, "*.autosave.json");
            return files.Length;
        }
        catch
        {
            return 0;
        }
    }

    private void RotateBackups()
    {
        if (MaxBackups <= 0) return;
        try
        {
            var files = Directory.GetFiles(BackupDirectory, "*.autosave.json")
                .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
                .ToList();

            for (var i = MaxBackups; i < files.Count; i++)
            {
                try
                {
                    File.Delete(files[i]);
                    _logger.Debug($"古いバックアップを削除しました: {files[i]}");
                }
                catch (Exception ex)
                {
                    _logger.Warning($"バックアップの削除に失敗しました: {files[i]}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warning($"バックアップローテーションに失敗しました: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            Stop();
            _disposed = true;
        }
    }
}
