using System.Diagnostics;

namespace MotionStudio.Platform;

/// <summary>
/// Linux 向け <see cref="PlatformService"/> 実装。
/// </summary>
public sealed class LinuxPlatformService : PlatformService
{
    /// <inheritdoc cref="PlatformService.GetPlatformId"/>
    public override PlatformId GetPlatformId() => PlatformId.Linux;

    /// <inheritdoc cref="PlatformService.GetSpecialFolder"/>
    public override string GetSpecialFolder(Folder folder)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return folder switch
        {
            Folder.Documents => Path.Combine(home, "Documents"),
            Folder.Temp => Path.GetTempPath(),
            Folder.Cache => Path.Combine(home, ".cache"),
            _ => throw new ArgumentOutOfRangeException(nameof(folder), folder, null),
        };
    }

    /// <inheritdoc cref="IPlatformService.OpenFilePicker"/>
    public override string? OpenFilePicker()
    {
        // Linux 固有実装の候補:
        //   - GTK ファイル選択ダイアログ (Gtk.FileChooserDialog) をプロセス起動またはバインディング経由で呼び出す。
        //   - zenity (--file-selection) / kdialog (--getopenfilename) などのデスクトップ固有ダイアログをプロセス起動する。
        //   - Avalonia の StorageProvider/OpenFilePicker (UI フレームワーク依存)。
        // 本プロジェクトは UI フレームワークに依存しないため、現時点では利用不可として例外をスローする。
        throw new PlatformNotSupportedException(
            "OpenFilePicker is not implemented on Linux yet. Launch a desktop file dialog (zenity/kdialog/GTK) or use a UI framework's file picker.");
    }

    /// <inheritdoc cref="IPlatformService.SaveFilePicker"/>
    public override string? SaveFilePicker()
    {
        // Linux 固有実装の候補:
        //   - zenity (--file-selection --save) / kdialog (--getsavefilename) などをプロセス起動する。
        throw new PlatformNotSupportedException(
            "SaveFilePicker is not implemented on Linux yet. Launch a desktop save dialog (zenity/kdialog/GTK) or use a UI framework's file picker.");
    }

    /// <inheritdoc cref="IPlatformService.ClipboardGet"/>
    public override string? ClipboardGet()
    {
        // Linux 固有実装の候補:
        //   - X11 なら xclip / xsel、Wayland なら wl-clipboard (wl-paste) をプロセス起動して読み出す。
        //   - GTK/Qt クリップボード API は UI スレッドを必要とする。
        throw new PlatformNotSupportedException(
            "ClipboardGet is not implemented on Linux yet. Use xclip/xsel (X11) or wl-clipboard (Wayland) via Process.");
    }

    /// <inheritdoc cref="IPlatformService.ClipboardSet"/>
    public override void ClipboardSet(string text)
    {
        // Linux 固有実装の候補:
        //   - printf '%s' "$text" | xclip -selection clipboard などをプロセス起動する。
        throw new PlatformNotSupportedException(
            "ClipboardSet is not implemented on Linux yet. Use xclip/xsel (X11) or wl-clipboard (Wayland) via Process.");
    }

    /// <inheritdoc cref="IPlatformService.OpenUrl"/>
    public override void OpenUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);

        // xdg-open で既定ブラウザを開く。xdg-open が存在しない環境では外部コマンド例外がスローされる。
        Process.Start("xdg-open", url);
    }
}
