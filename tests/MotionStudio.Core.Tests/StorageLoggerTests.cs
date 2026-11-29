using MotionStudio.Storage;

namespace MotionStudio.Core.Tests;

/// <summary>
/// ConsoleStorageLogger のスモークテスト。
/// Android 等のコンソール色非対応環境では Console.ForegroundColor が
/// PlatformNotSupportedException を投げて起動時に落ちたため、
/// 全レベルのログ出力が例外なく完了することを確認する。
/// </summary>
public class StorageLoggerTests
{
    [Fact]
    public void AllLogLevels_WriteWithoutThrowing()
    {
        var logger = new ConsoleStorageLogger();

        logger.Debug("debug message");
        logger.Information("information message");
        logger.Warning("warning message");
        logger.Error("error message");
        logger.Error("error message", new InvalidOperationException("boom"));
    }
}
