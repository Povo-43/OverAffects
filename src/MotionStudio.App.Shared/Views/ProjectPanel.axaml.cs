using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MotionStudio.App.Views;

public partial class ProjectPanel : UserControl
{
    public event Action? NewCompositionRequested;
    public event Action<string>? ImageImported;

    public ProjectPanel()
    {
        InitializeComponent();
    }

    private void OnNewComposition(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        NewCompositionRequested?.Invoke();
        (DataContext as ViewModels.ProjectViewModel)?.RaiseNewCompositionRequested();
    }

    private async void OnImportImage(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } provider) return;

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "画像を選択",
            FileTypeFilter = new[]
            {
                new FilePickerFileType("画像ファイル")
                {
                    Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp" }
                }
            },
            AllowMultiple = false
        });

        if (files.Count >= 1)
        {
            ImageImported?.Invoke(files[0].Path.LocalPath);
            (DataContext as ViewModels.ProjectViewModel)?.RaiseImageImported(files[0].Path.LocalPath);
        }
    }
}
