using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using MotionStudio.App.ViewModels;

namespace MotionStudio.App.Views;

public partial class GraphEditorView : UserControl
{
    public GraphEditorView()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnKeyframePointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (sender is Avalonia.Controls.Shapes.Ellipse ellipse && ellipse.DataContext is MotionStudio.App.ViewModels.KeyframeViewModel kf)
        {
            if (DataContext is MotionStudio.App.ViewModels.GraphEditorViewModel vm)
            {
                foreach (var curve in vm.Curves)
                {
                    if (curve.Keyframes.Contains(kf))
                    {
                        curve.SelectedKeyframe = kf;
                        break;
                    }
                }
            }
        }
    }
}
