using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using MotionStudio.App.Docking;
using MotionStudio.App.ViewModels;
using MotionStudio.App.Views;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace MotionStudio.App;

/// <summary>
/// エディタ本体。デスクトップ (MainWindow) と Android の両方からホストされる。
/// パネルはドッキングレイアウト (Dock.Avalonia) で配置され、
/// ワークスペースとして保存/読み込みできる。
/// </summary>
public partial class MainView : UserControl
{
    private MainViewModel? _viewModel;

    public MainView()
    {
        AvaloniaXamlLoader.Load(this);

        if (DataContext is MainViewModel viewModel)
        {
            HookViewModel(viewModel);
        }

        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                HookViewModel(viewModel);
            }
        };
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // Ctrl+] / Ctrl+[ は KeyGesture としてパースできないためここで処理する。
        if (TopLevel.GetTopLevel(this) is { } topLevel)
        {
            topLevel.KeyDown += OnTopLevelKeyDown;
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } topLevel)
        {
            topLevel.KeyDown -= OnTopLevelKeyDown;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel == null) return;
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        if (e.Key is not (Key.OemCloseBrackets or Key.OemOpenBrackets)) return;

        // テキスト入力中の [ ] はショートカットにしない。
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox)
        {
            return;
        }

        if (e.Key == Key.OemCloseBrackets && _viewModel.BringForwardCommand.CanExecute(null))
        {
            _viewModel.BringForwardCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.OemOpenBrackets && _viewModel.SendBackwardCommand.CanExecute(null))
        {
            _viewModel.SendBackwardCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void HookViewModel(MainViewModel viewModel)
    {
        _viewModel = viewModel;

        // ドッキングパネルのビュー解決 (Id → パネルビュー)
        this.DataTemplates.Add(new DockPanelLocator());

        viewModel.SaveWorkspaceRequested += async (_, _) => await SaveWorkspaceAsync(viewModel);
        viewModel.OpenWorkspaceRequested += async (_, _) => await OpenWorkspaceAsync(viewModel);
        viewModel.ImportVideoRequested += async (_, _) => await ImportMediaAsync(viewModel, isVideo: true);
        viewModel.ImportAudioRequested += async (_, _) => await ImportMediaAsync(viewModel, isVideo: false);
        viewModel.ExportMp4Requested += async (_, _) => await ExportMp4Async(viewModel);
    }

    private async Task ExportMp4Async(MainViewModel viewModel)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage) return;

        try
        {
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "MP4 を書き出し",
                SuggestedFileName = string.IsNullOrWhiteSpace(viewModel.ProjectDisplayName)
                    ? "composition"
                    : viewModel.ProjectDisplayName,
                DefaultExtension = "mp4",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("MP4 動画") { Patterns = new[] { "*.mp4" } },
                },
            });

            if (file is null) return;
            await viewModel.ExportMp4ToAsync(file.Path.LocalPath);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MP4 書き出しに失敗: {ex}");
        }
    }

    private void OnCancelExportClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.CancelExport();
        }
    }

    private async Task ImportMediaAsync(MainViewModel viewModel, bool isVideo)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage) return;

        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = isVideo ? "動画を選択" : "音声を選択",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    isVideo
                        ? new FilePickerFileType("動画ファイル") { Patterns = new[] { "*.mp4", "*.mov", "*.mkv", "*.webm", "*.avi" } }
                        : new FilePickerFileType("音声ファイル") { Patterns = new[] { "*.mp3", "*.wav", "*.aac", "*.ogg", "*.m4a", "*.flac" } },
                    FilePickerFileTypes.All,
                },
            });

            if (files.Count == 0) return;
            var path = files[0].Path.LocalPath;
            if (isVideo)
            {
                viewModel.ImportVideo(path);
            }
            else
            {
                viewModel.ImportAudio(path);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"メディア読み込みに失敗: {ex}");
        }
    }

    private async Task SaveWorkspaceAsync(MainViewModel viewModel)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage) return;

        try
        {
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "ワークスペースを保存",
                SuggestedFileName = "workspace",
                DefaultExtension = "oaworkspace",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("OverAffects ワークスペース") { Patterns = new[] { "*.oaworkspace" } },
                },
            });

            if (file is null) return;
            viewModel.SaveWorkspaceTo(file.Path.LocalPath);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ワークスペース保存に失敗: {ex}");
        }
    }

    private async Task OpenWorkspaceAsync(MainViewModel viewModel)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage) return;

        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "ワークスペースを読み込む",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("OverAffects ワークスペース") { Patterns = new[] { "*.oaworkspace" } },
                    FilePickerFileTypes.All,
                },
            });

            if (files.Count == 0) return;
            viewModel.OpenWorkspaceFrom(files[0].Path.LocalPath);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ワークスペース読み込みに失敗: {ex}");
        }
    }
}
