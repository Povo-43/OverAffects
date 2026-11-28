namespace MotionStudio.Rendering.Abstractions;

/// <summary>シンプルなロギング抽象。レンダラーのエラー・警告・情報を出力する。</summary>
public interface ILogger
{
    /// <summary>情報レベルでログを出力する。</summary>
    void Info(string message);

    /// <summary>警告レベルでログを出力する。</summary>
    void Warn(string message);

    /// <summary>エラーレベルでログを出力する。</summary>
    void Error(string message, Exception? exception = null);

    /// <summary>ログ有効フラグ。</summary>
    bool IsEnabled { get; }
}

/// <summary>既定の ILogger 実装（System.Diagnostics.Debug 経由）。</summary>
public sealed class DebugLogger : ILogger
{
    public bool IsEnabled { get; set; } = true;

    public void Info(string message)
    {
        if (!IsEnabled) return;
        System.Diagnostics.Debug.WriteLine($"[INFO] {message}");
    }

    public void Warn(string message)
    {
        if (!IsEnabled) return;
        System.Diagnostics.Debug.WriteLine($"[WARN] {message}");
    }

    public void Error(string message, Exception? exception = null)
    {
        if (!IsEnabled) return;
        var ex = exception != null ? $" | {exception}" : string.Empty;
        System.Diagnostics.Debug.WriteLine($"[ERROR] {message}{ex}");
    }
}
