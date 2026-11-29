using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using MotionStudio.App.ViewModels;

namespace MotionStudio.App.Views;

/// <summary>エフェクトパネル。選択レイヤーへのエフェクト追加/削除/有効化を行う。</summary>
public partial class EffectsPanel : UserControl
{
    private CompositionViewModel? _vm;

    public EffectsPanel()
    {
        AvaloniaXamlLoader.Load(this);
        DataContextChanged += (_, _) => _vm = DataContext as CompositionViewModel;
    }

    private void OnEffectEnabledChanged(object? sender, RoutedEventArgs e)
    {
        if (_vm == null || sender is not CheckBox { DataContext: EffectViewModel effectVm } box) return;
        if (_vm.SelectedLayer == null) return;
        _vm.SetEffectEnabled(effectVm, box.IsChecked == true);
    }

    private void OnRemoveEffect(object? sender, RoutedEventArgs e)
    {
        if (_vm == null || sender is not Button { DataContext: EffectViewModel effectVm }) return;
        _vm.RequestRemoveEffect(effectVm);
    }
}
