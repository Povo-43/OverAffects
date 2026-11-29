using Avalonia.Controls;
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

    private void HookViewModel(MainViewModel viewModel)
    {
        // ドッキングパネルのビュー解決 (Id → パネルビュー)
        this.DataTemplates.Add(new DockPanelLocator());

        viewModel.SaveWorkspaceRequested += async (_, _) => await SaveWorkspaceAsync(viewModel);
        viewModel.OpenWorkspaceRequested += async (_, _) => await OpenWorkspaceAsync(viewModel);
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
