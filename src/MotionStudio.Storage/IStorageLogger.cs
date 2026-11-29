namespace MotionStudio.Storage;

/// <summary>
/// Storage プロジェクト用の簡易ロギングインターフェイス。
/// Avalonia や UI に依存せず、コンソールまたは外部ロガーに委譲できる。
/// </summary>
public interface IStorageLogger
{
    /// <summary>デバッグ情報を出力する。</summary>
    void Debug(string message);

    /// <summary>情報を出力する。</summary>
    void Information(string message);

    /// <summary>警告を出力する。</summary>
    void Warning(string message);

    /// <summary>エラーを出力する。</summary>
    void Error(string message, Exception? exception = null);
}

/// <summary>コンソールへ出力する既定のロガー実装。</summary>
public sealed class ConsoleStorageLogger : IStorageLogger
{
    public void Debug(string message) => WriteLine("DEBUG", message, ConsoleColor.Gray);
    public void Information(string message) => WriteLine("INFO ", message, ConsoleColor.White);
    public void Warning(string message) => WriteLine("WARN ", message, ConsoleColor.Yellow);
    public void Error(string message, Exception? exception = null)
    {
        WriteLine("ERROR", message, ConsoleColor.Red);
        if (exception != null) WriteLine("       ", exception.ToString(), ConsoleColor.Red);
    }

    private static void WriteLine(string level, string message, ConsoleColor color)
    {
        // Console の色 API は Android / iOS / ブラウザでは
        // PlatformNotSupportedException を投げる。色付けは対応プラットフォームだけに限定する。
        if (!SupportsConsoleColor)
        {
            Console.WriteLine($"[{level}] {message}");
            return;
        }

        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        try
        {
            Console.WriteLine($"[{level}] {message}");
        }
        finally
        {
            Console.ForegroundColor = previous;
        }
    }

    private static bool SupportsConsoleColor =>
        !OperatingSystem.IsAndroid() &&
        !OperatingSystem.IsIOS() &&
        !OperatingSystem.IsBrowser();
}

/// <summary>何もしないロガー実装 (テスト用など)。</summary>
public sealed class NullStorageLogger : IStorageLogger
{
    public void Debug(string message) { }
    public void Information(string message) { }
    public void Warning(string message) { }
    public void Error(string message, Exception? exception = null) { }
}
