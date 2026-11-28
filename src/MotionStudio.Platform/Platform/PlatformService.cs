namespace MotionStudio.Platform;

/// <summary>
/// <see cref="IPlatformService"/> のベース実装。
/// サポートされていない機能は既定で <see cref="PlatformNotSupportedException"/> をスローする
/// (機能を静かに無効化せず、呼び出し側に利用不可を明確に通知する)。
/// </summary>
public abstract class PlatformService : IPlatformService
{
    /// <summary>
    /// 実行中のプラットフォーム ID。既定は <see cref="PlatformId.Unknown"/>。
    /// 派生クラスはオーバーライドして実際のプラットフォームを返す。
    /// </summary>
    public virtual PlatformId GetPlatformId() => PlatformId.Unknown;

    /// <summary>
    /// 指定したプラットフォームで実行中かどうかを返す。
    /// </summary>
    /// <param name="platformId">判定対象のプラットフォーム ID。</param>
    public virtual bool IsPlatform(PlatformId platformId) => GetPlatformId() == platformId;

    /// <inheritdoc cref="IPlatformService.GetSpecialFolder"/>
    public virtual string GetSpecialFolder(Folder folder)
    {
        throw new PlatformNotSupportedException(
            $"Special folder '{folder}' is not supported on platform '{GetPlatformId()}'.");
    }

    /// <inheritdoc cref="IPlatformService.OpenFilePicker"/>
    public virtual string? OpenFilePicker()
    {
        throw new PlatformNotSupportedException(
            $"OpenFilePicker is not supported on platform '{GetPlatformId()}'.");
    }

    /// <inheritdoc cref="IPlatformService.SaveFilePicker"/>
    public virtual string? SaveFilePicker()
    {
        throw new PlatformNotSupportedException(
            $"SaveFilePicker is not supported on platform '{GetPlatformId()}'.");
    }

    /// <inheritdoc cref="IPlatformService.ClipboardGet"/>
    public virtual string? ClipboardGet()
    {
        throw new PlatformNotSupportedException(
            $"ClipboardGet is not supported on platform '{GetPlatformId()}'.");
    }

    /// <inheritdoc cref="IPlatformService.ClipboardSet"/>
    public virtual void ClipboardSet(string text)
    {
        throw new PlatformNotSupportedException(
            $"ClipboardSet is not supported on platform '{GetPlatformId()}'.");
    }

    /// <inheritdoc cref="IPlatformService.OpenUrl"/>
    public virtual void OpenUrl(string url)
    {
        throw new PlatformNotSupportedException(
            $"OpenUrl is not supported on platform '{GetPlatformId()}'.");
    }
}
