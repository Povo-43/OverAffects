namespace MotionStudio.Storage;

using MotionStudio.Core.Project;

/// <summary>
/// 自動保存サービスのインターフェイス。
/// タイマーベースで定期的にプロジェクトを保存し、バックアップローテーションを行う。
/// </summary>
public interface IAutoSave : IDisposable
{
    /// <summary>自動保存が有効か。</summary>
    bool IsEnabled { get; }

    /// <summary>自動保存間隔 (秒)。既定 300 秒。</summary>
    int IntervalSeconds { get; set; }

    /// <summary>保持するバックアップの最大個数。</summary>
    int MaxBackups { get; set; }

    /// <summary>自動保存対象のプロジェクト。</summary>
    Project? Project { get; set; }

    /// <summary>自動保存先ディレクトリ。</summary>
    string BackupDirectory { get; set; }

    /// <summary>自動保存を開始する。</summary>
    void Start();

    /// <summary>自動保存を停止する。</summary>
    void Stop();

    /// <summary>即座に手動保存を実行する。</summary>
    void SaveNow();

    /// <summary>保存完了イベント。</summary>
    event EventHandler<AutoSaveEventArgs>? Saved;

    /// <summary>保存失敗イベント。</summary>
    event EventHandler<AutoSaveErrorEventArgs>? Failed;
}

/// <summary>自動保存完了イベントの引数。</summary>
public sealed class AutoSaveEventArgs : EventArgs
{
    public string FilePath { get; }
    public DateTime SavedAt { get; } = DateTime.UtcNow;

    public AutoSaveEventArgs(string filePath)
    {
        FilePath = filePath;
    }
}

/// <summary>自動保存失敗イベントの引数。</summary>
public sealed class AutoSaveErrorEventArgs : EventArgs
{
    public Exception Exception { get; }
    public DateTime OccurredAt { get; } = DateTime.UtcNow;

    public AutoSaveErrorEventArgs(Exception exception)
    {
        Exception = exception;
    }
}
