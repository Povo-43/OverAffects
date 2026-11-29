using Android.App;
using Android.Content.PM;
using Android.OS;
using Avalonia;
using Avalonia.Android;
using Android.Runtime;

namespace MotionStudio.App.Android;

[Activity(
    Label = "OverAffects",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@mipmap/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode,
    Exported = true)]
[IntentFilter(new[] { global::Android.Content.Intent.ActionMain }, Categories = new[] { global::Android.Content.Intent.CategoryLauncher })]
[Preserve(AllMembers = true)]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
    }
}
