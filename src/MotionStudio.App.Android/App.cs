using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;

namespace MotionStudio.App.Android;

public sealed class App : Avalonia.Application
{
    public override void Initialize()
    {
        // This Android project does not contain App.axaml.
        // Do not call AvaloniaXamlLoader.Load(this) without a compiled XAML resource.
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IActivityApplicationLifetime activityLifetime)
        {
            activityLifetime.MainViewFactory = CreateMainView;
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewLifetime)
        {
            singleViewLifetime.MainView = CreateMainView();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Control CreateMainView() => new TextBlock
    {
        Text = "OverAffects",
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
}
