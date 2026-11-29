using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MotionStudio.App.Android;

public partial class AndroidMainView : UserControl
{
    public AndroidMainView()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
