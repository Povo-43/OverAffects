using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MotionStudio.App.Views;

public partial class InspectorPanel : UserControl
{
    public InspectorPanel()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
