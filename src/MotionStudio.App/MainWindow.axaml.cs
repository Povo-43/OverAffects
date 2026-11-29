using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using MotionStudio.App.ViewModels;

namespace MotionStudio.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);

        if (this.Find<MainView>("Editor") is { } editor && editor.DataContext is MainViewModel vm)
        {
            UpdateTitle(vm);
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.ProjectDisplayName))
                    UpdateTitle(vm);
            };
        }
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        // 終了時にドッキングレイアウトを既定の場所へ自動保存する。
        (this.Find<MainView>("Editor")?.DataContext as MainViewModel)?.SaveLastWorkspace();
    }

    private void UpdateTitle(MainViewModel vm)
        => Title = $"OverAffects — {vm.ProjectDisplayName}";
}
