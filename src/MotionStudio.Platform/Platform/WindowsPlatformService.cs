using System.Diagnostics;

namespace MotionStudio.Platform;

/// <summary>
/// Windows 向け <see cref="PlatformService"/> 実装。
/// </summary>
public sealed class WindowsPlatformService : PlatformService
{
    /// <inheritdoc cref="PlatformService.GetPlatformId"/>
    public override PlatformId GetPlatformId() => PlatformId.Windows;

    /// <inheritdoc cref="PlatformService.GetSpecialFolder"/>
    public override string GetSpecialFolder(Folder folder)
    {
        return folder switch
        {
            Folder.Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Folder.Temp => Path.GetTempPath(),
            Folder.Cache => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            _ => throw new ArgumentOutOfRangeException(nameof(folder), folder, null),
        };
    }

    /// <inheritdoc cref="IPlatformService.OpenFilePicker"/>
    public override string? OpenFilePicker()
    {
        // Windows 固有実装の候補:
        //   - COM インターフェイス IFileOpenDialog (Shell32) を P/Invoke で呼び出す (モダンなファイル選択ダイアログ)。
        //   - System.Windows.Forms.OpenFileDialog / WPF Microsoft.Win32.OpenFileDialog (UI フレームワーク参照 + STA スレッドが必要)。
        // 本プロジェクトは Avalonia 等の UI フレームワークに依存せず、クラス ライブラリから
        // UI スレッドを確保できないため、現時点では利用不可として例外をスローする。
        throw new PlatformNotSupportedException(
            "OpenFilePicker is not implemented on Windows yet. Use IFileOpenDialog (P/Invoke) or OpenFileDialog with a UI message loop.");
    }

    /// <inheritdoc cref="IPlatformService.SaveFilePicker"/>
    public override string? SaveFilePicker()
    {
        // Windows 固有実装の候補:
        //   - COM インターフェイス IFileSaveDialog (Shell32) を P/Invoke で呼び出す。
        //   - System.Windows.Forms.SaveFileDialog / WPF Microsoft.Win32.SaveFileDialog。
        throw new PlatformNotSupportedException(
            "SaveFilePicker is not implemented on Windows yet. Use IFileSaveDialog (P/Invoke) or SaveFileDialog with a UI message loop.");
    }

    /// <inheritdoc cref="IPlatformService.ClipboardGet"/>
    public override string? ClipboardGet()
    {
        // Windows 固有実装の候補:
        //   - Win32 OpenClipboard / GetClipboardData (CF_UNICODETEXT) を P/Invoke で呼び出す。
        //   - System.Windows.Forms.Clipboard / WPF Clipboard (WinForms/WPF 参照 + STA スレッドが必要)。
        throw new PlatformNotSupportedException(
            "ClipboardGet is not implemented on Windows yet. Use Win32 clipboard APIs (P/Invoke) or Clipboard class with STA thread.");
    }

    /// <inheritdoc cref="IPlatformService.ClipboardSet"/>
    public override void ClipboardSet(string text)
    {
        // Windows 固有実装の候補:
        //   - Win32 OpenClipboard / EmptyClipboard / SetClipboardData を P/Invoke で呼び出す。
        //   - System.Windows.Forms.Clipboard.SetText / WPF Clipboard.SetText。
        throw new PlatformNotSupportedException(
            "ClipboardSet is not implemented on Windows yet. Use Win32 clipboard APIs (P/Invoke) or Clipboard class with STA thread.");
    }

    /// <inheritdoc cref="IPlatformService.OpenUrl"/>
    public override void OpenUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);

        // ShellExecute 相当。既定ブラウザで URL を開く。
        // net10.0 + Windows では Process.Start(UseShellExecute = true) で動作する。
        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true,
        });
    }
}
