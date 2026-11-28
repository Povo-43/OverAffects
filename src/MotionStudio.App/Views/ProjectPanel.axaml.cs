using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using System;

namespace MotionStudio.App.Views;

public partial class ProjectPanel : UserControl
{
    public event Action? NewCompositionRequested;

    public ProjectPanel()
    {
        InitializeComponent();
    }

    private void OnNewComposition(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => NewCompositionRequested?.Invoke();

    private void OnImportImage(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        System.Diagnostics.Debug.WriteLine("画像インポートが選択されました。");
    }
}
