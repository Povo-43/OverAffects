using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MotionStudio.App.Views;

public partial class CompositionViewer : UserControl
{
    public CompositionViewer()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
