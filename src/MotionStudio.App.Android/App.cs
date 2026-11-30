using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MotionStudio.Media.Audio;

namespace MotionStudio.App.Android;

public sealed class App : Avalonia.Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // プレビュー音声は Android の AudioTrack を使う。
        AudioSinkFactory.Override = () => new AudioTrackAudioSink();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // デスクトップと同じエディタ (MotionStudio.App.MainView) をそのままホストする。
        // Android 専用の簡易 UI は作らない。
        if (ApplicationLifetime is IActivityApplicationLifetime activityLifetime)
        {
            activityLifetime.MainViewFactory = () => new MainView();
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewLifetime)
        {
            singleViewLifetime.MainView = new MainView();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
