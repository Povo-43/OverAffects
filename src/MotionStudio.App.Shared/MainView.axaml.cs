using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using MotionStudio.App.ViewModels;
using MotionStudio.App.Views;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace MotionStudio.App;

/// <summary>
/// エディタ本体。デスクトップ (MainWindow) と Android の両方からホストされる。
/// </summary>
public partial class MainView : UserControl
{
    public MainView()
    {
        AvaloniaXamlLoader.Load(this);

        if (this.Find<ProjectPanel>("ProjectPanel") is { } projectPanel)
        {
            projectPanel.NewCompositionRequested += () =>
            {
                if (DataContext is MainViewModel vm)
                    vm.NewCompositionCommand.Execute(null);
            };
            projectPanel.ImageImported += path =>
            {
                if (DataContext is MainViewModel vm)
                    vm.ImportImage(path);
            };
        }

        if (DataContext is MainViewModel viewModel)
        {
            viewModel.SaveProjectRequested += async (_, _) => await SaveProjectAsAsync(viewModel);
            viewModel.OpenProjectRequested += async (_, _) => await OpenProjectAsync(viewModel);
        }
    }

    private async Task SaveProjectAsAsync(MainViewModel viewModel)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage) return;

        try
        {
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "プロジェクトを保存",
                SuggestedFileName = string.IsNullOrWhiteSpace(viewModel.ProjectDisplayName)
                    ? "project"
                    : viewModel.ProjectDisplayName,
                DefaultExtension = "oaffects",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("OverAffects プロジェクト") { Patterns = new[] { "*.oaffects" } },
                },
            });

            if (file is null) return;
            viewModel.SaveProjectTo(file.Path.LocalPath);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"プロジェクト保存に失敗: {ex}");
        }
    }

    private async Task OpenProjectAsync(MainViewModel viewModel)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage) return;

        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "プロジェクトを開く",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("OverAffects プロジェクト") { Patterns = new[] { "*.oaffects" } },
                    FilePickerFileTypes.All,
                },
            });

            if (files.Count == 0) return;
            viewModel.OpenProjectFrom(files[0].Path.LocalPath);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"プロジェクト読み込みに失敗: {ex}");
        }
    }
}
