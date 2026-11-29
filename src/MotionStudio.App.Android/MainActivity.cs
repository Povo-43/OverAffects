using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace MotionStudio.App.Android;

[Activity(
    Label = "OverAffects",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@mipmap/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode,
    Exported = true)]
public sealed class MainActivity : AvaloniaMainActivity
{
}
