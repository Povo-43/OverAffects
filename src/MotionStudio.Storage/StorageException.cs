namespace MotionStudio.Storage;

using System;

/// <summary>
/// MotionStudio.Storage 固有の例外。
/// 保存・読み込み・アーカイブ操作中に発生したエラーを表す。
/// </summary>
[Serializable]
public sealed class StorageException : Exception
{
    /// <summary>エラーが発生した操作名。</summary>
    public string? Operation { get; }

    public StorageException() { }

    public StorageException(string? message) : base(message) { }

    public StorageException(string? message, Exception? innerException) : base(message, innerException) { }

    public StorageException(string? operation, string? message, Exception? innerException = null)
        : base(message ?? $"'{operation}' 操作中にエラーが発生しました。", innerException)
    {
        Operation = operation;
    }
}
