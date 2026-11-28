namespace MotionStudio.Platform;

/// <summary>
/// Android 向け <see cref="PlatformService"/> 実装。
/// <para>
/// このアセンブリは net10.0 をターゲットとするため Android SDK API (Android.Content.Context 等)
/// は直接参照できず、実際のファイル選択/クリップボード/URL 起動は Android アプリ側
/// (.NET for Android / Xamarin.Android / MAUI) の Activity/Context 連携が必要となる。
/// 本クラスは net10.0 共通コードから参照可能なスタブ/ベースとして機能し、
/// 各メンバーは未実装の機能に対して <see cref="PlatformNotSupportedException"/> をスローする。
/// </para>
/// </summary>
public sealed class AndroidPlatformService : PlatformService
{
    /// <inheritdoc cref="PlatformService.GetPlatformId"/>
    public override PlatformId GetPlatformId() => PlatformId.Android;

    /// <inheritdoc cref="PlatformService.GetSpecialFolder"/>
    public override string GetSpecialFolder(Folder folder)
    {
        // Android では Context が必要:
        //   - Documents: Context.GetExternalFilesDir(Environment.DIRECTORY_DOCUMENTS) またはストレージアクセス枠組み (SAF)
        //   - Temp: Context.CacheDir / CodeCacheDir
        //   - Cache: Context.CacheDir
        // net10.0 クラス ライブラリ単体では Context を解決できないため未実装とする。
        throw new PlatformNotSupportedException(
            $"Special folder '{folder}' is not supported on Android in this assembly. Use Android.Content.Context (ExternalFilesDir/CacheDir) from the Android app project.");
    }

    /// <inheritdoc cref="IPlatformService.OpenFilePicker"/>
    public override string? OpenFilePicker()
    {
        // Android 固有実装の候補:
        //   - AndroidX ActivityResultContracts.OpenDocument / Intent.ACTION_OPEN_DOCUMENT。
        //   - 非同期 API なので、プラットフォーム側で TaskCompletionSource 経由の Task&lt;string?&gt; 化が必要。
        throw new PlatformNotSupportedException(
            "OpenFilePicker is not implemented on Android yet. Use ActivityResultContracts.OpenDocument / Intent.ACTION_OPEN_DOCUMENT from the host Activity.");
    }

    /// <inheritdoc cref="IPlatformService.SaveFilePicker"/>
    public override string? SaveFilePicker()
    {
        // Android 固有実装の候補:
        //   - ActivityResultContracts.CreateDocument / Intent.ACTION_CREATE_DOCUMENT。
        throw new PlatformNotSupportedException(
            "SaveFilePicker is not implemented on Android yet. Use ActivityResultContracts.CreateDocument / Intent.ACTION_CREATE_DOCUMENT from the host Activity.");
    }

    /// <inheritdoc cref="IPlatformService.ClipboardGet"/>
    public override string? ClipboardGet()
    {
        // Android 固有実装の候補:
        //   - Context.GetSystemService(Context.ClipboardService) / ClipboardManager.PrimaryClip / ClipData.Item。
        throw new PlatformNotSupportedException(
            "ClipboardGet is not implemented on Android yet. Use ClipboardManager via Android.Content.Context.");
    }

    /// <inheritdoc cref="IPlatformService.ClipboardSet"/>
    public override void ClipboardSet(string text)
    {
        // Android 固有実装の候補:
        //   - ClipboardManager.SetPrimaryClip(ClipData.NewPlainText(...))。
        throw new PlatformNotSupportedException(
            "ClipboardSet is not implemented on Android yet. Use ClipboardManager via Android.Content.Context.");
    }

    /// <inheritdoc cref="IPlatformService.OpenUrl"/>
    public override void OpenUrl(string url)
    {
        // Android 固有実装の候補:
        //   - Intent(Intent.ActionView) に Android.Net.Uri.Parse(url) を設定し、
        //     Activity.StartActivity() で既定ブラウザを開く。
        throw new PlatformNotSupportedException(
            "OpenUrl is not implemented on Android yet. Use Intent.ACTION_VIEW with Android.Net.Uri from the host Activity.");
    }

    /// <summary>
    /// Android 向けネイティブ FFmpeg ライブラリに関する検討事項。
    /// <para>
    /// MotionStudio で動画デコード/エンコードを行う場合、Android ではネイティブ FFmpeg ライブラリ
    /// (libavcodec/libavformat/libavutil 等の .so、または ffmpeg-kit-android 等の配布物) を APK に同梱し、
    /// P/Invoke で呼び出す必要がある。 ABI (armeabi-v7a/arm64-v8a/x86_64) 毎に .so を用意し、
    /// System.Runtime.Loader.NativeLibrary.Load または PlatformInvoke で解決する。
    /// これはメディア処理側の検討事項であり、本 PlatformService のファイル選択/クリップボード/URL 起動とは別の関心事である。
    /// </para>
    /// </summary>
    private static class AndroidNativeFfmpegConsiderations
    {
        // コンパイル時定数としてのみ参照。実装はプラットフォーム プロジェクト側で行う。
        internal const string FfmpegLibraryName = "libavformat.so"; // 例: arm64-v8a 等の APK 同梱 .so
    }
}
