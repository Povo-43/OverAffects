using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;

namespace MotionStudio.App.Android;

[Application]
public sealed class Application : AvaloniaAndroidApplication<App>
{
    public Application(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        return base.CustomizeAppBuilder(builder);
    }
}
