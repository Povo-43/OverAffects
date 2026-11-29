using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using MotionStudio.App.ViewModels;
using MotionStudio.App.Views;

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
    }
}
