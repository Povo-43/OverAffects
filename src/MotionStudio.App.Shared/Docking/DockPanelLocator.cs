namespace MotionStudio.App.Docking;

using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Dock.Model.Core;
using MotionStudio.App.Views;

/// <summary>
/// ドッキングパネル (Tool dockable) の Id からビューを解決する DataTemplate。
/// パネルの DataContext には DockPanelRegistry に登録された ViewModel を設定する。
/// </summary>
public sealed class DockPanelLocator : IDataTemplate
{
    /// <inheritdoc />
    public bool Match(object? data)
        => data is IDockable { Id: { } id } && DockPanelIds.IsKnown(id);

    /// <inheritdoc />
    public Control? Build(object? data)
    {
        if (data is not IDockable { Id: { } id }) return null;
        var context = DockPanelRegistry.Resolve(id);

        return id switch
        {
            DockPanelIds.Project => new ProjectPanel { DataContext = context },
            DockPanelIds.Viewer => new CompositionViewer { DataContext = context },
            DockPanelIds.Timeline => new TimelinePanel { DataContext = context },
            DockPanelIds.Inspector => new InspectorPanel { DataContext = context },
            DockPanelIds.Effects => new EffectsPanel { DataContext = context },
            DockPanelIds.GraphEditor => new GraphEditorView { DataContext = context },
            _ => null,
        };
    }
}
