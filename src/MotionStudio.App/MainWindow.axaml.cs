using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MotionStudio.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);

        if (this.Find<MainView>("Editor") is { } editor && editor.DataContext is ViewModels.MainViewModel vm)
        {
            UpdateTitle(vm);
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ViewModels.MainViewModel.ProjectDisplayName))
                    UpdateTitle(vm);
            };
        }
    }

    private void UpdateTitle(ViewModels.MainViewModel vm)
        => Title = $"OverAffects — {vm.ProjectDisplayName}";
}
