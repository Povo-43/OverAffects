namespace MotionStudio.Platform;

/// <summary>
/// プラットフォーム固有機能の抽象化インターフェース。
/// UI フレームワーク (Avalonia 等) に依存せず、MotionStudio.Core のみに依存する。
/// 実装は各プラットフォーム (Windows/Linux/Android) の PlatformService サブクラスが担う。
/// </summary>
public interface IPlatformService
{
    /// <summary>実行中のプラットフォーム ID を取得する。</summary>
    PlatformId GetPlatformId();

    /// <summary>
    /// 指定したプラットフォームで実行中かどうかを返す。
    /// </summary>
    /// <param name="platformId">判定対象のプラットフォーム ID。</param>
    bool IsPlatform(PlatformId platformId);

    /// <summary>
    /// 特別フォルダのパスを取得する。
    /// </summary>
    /// <param name="folder">取得対象のフォルダ種別。</param>
    /// <returns>フォルダパス。</returns>
    /// <exception cref="PlatformNotSupportedException">
    /// このプラットフォームで指定フォルダが未サポートの場合。
    /// </exception>
    string GetSpecialFolder(Folder folder);

    /// <summary>
    /// ファイル選択ダイアログを開き、選択されたファイルパスを返す。
    /// </summary>
    /// <returns>選択されたファイルパス。キャンセルされた場合は null。</returns>
    /// <exception cref="PlatformNotSupportedException">
    /// このプラットフォームでファイル選択が未サポートの場合。
    /// </exception>
    string? OpenFilePicker();

    /// <summary>
    /// ファイル保存ダイアログを開き、保存先ファイルパスを返す。
    /// </summary>
    /// <returns>保存先ファイルパス。キャンセルされた場合は null。</returns>
    /// <exception cref="PlatformNotSupportedException">
    /// このプラットフォームでファイル保存が未サポートの場合。
    /// </exception>
    string? SaveFilePicker();

    /// <summary>
    /// クリップボードからテキストを取得する。
    /// </summary>
    /// <returns>クリップボードのテキスト。空またはテキスト以外の場合は null。</returns>
    /// <exception cref="PlatformNotSupportedException">
    /// このプラットフォームでクリップボードが未サポートの場合。
    /// </exception>
    string? ClipboardGet();

    /// <summary>
    /// テキストをクリップボードに設定する。
    /// </summary>
    /// <param name="text">クリップボードに設定するテキスト。</param>
    /// <exception cref="PlatformNotSupportedException">
    /// このプラットフォームでクリップボードが未サポートの場合。
    /// </exception>
    void ClipboardSet(string text);

    /// <summary>
    /// 指定 URL を既定ブラウザで開く。
    /// </summary>
    /// <param name="url">開く URL。</param>
    /// <exception cref="ArgumentNullException"><paramref name="url"/> が null の場合。</exception>
    /// <exception cref="PlatformNotSupportedException">
    /// このプラットフォームで URL 起動が未サポートの場合。
    /// </exception>
    void OpenUrl(string url);
}
