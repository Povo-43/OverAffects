namespace MotionStudio.App.Docking;

using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using Orientation = Dock.Model.Core.Orientation;

/// <summary>
/// エディターのドッキングレイアウトを構築するファクトリ。
/// 各パネルはプレーンな Tool (Id + Context) として表現し、
/// 表示は DockPanelLocator が Id から解決する。
/// </summary>
public sealed class EditorDockFactory : Factory
{
    /// <summary>既定のレイアウトを作成する。</summary>
    public override IRootDock CreateLayout()
    {
        var project = CreateTool(DockPanelIds.Project, "プロジェクト");
        var viewer = CreateTool(DockPanelIds.Viewer, "ビューア");
        var timeline = CreateTool(DockPanelIds.Timeline, "タイムライン");
        var inspector = CreateTool(DockPanelIds.Inspector, "インスペクター");
        var effects = CreateTool(DockPanelIds.Effects, "エフェクト");
        var graphEditor = CreateTool(DockPanelIds.GraphEditor, "グラフエディター");

        var centerDock = new ProportionalDock
        {
            Proportion = 0.75,
            Orientation = Orientation.Vertical,
            VisibleDockables = CreateList<IDockable>(
                new ToolDock
                {
                    Alignment = Alignment.Top,
                    VisibleDockables = CreateList<IDockable>(viewer),
                    ActiveDockable = viewer,
                },
                new ProportionalDockSplitter(),
                new ToolDock
                {
                    Alignment = Alignment.Bottom,
                    Proportion = 0.3,
                    VisibleDockables = CreateList<IDockable>(timeline),
                    ActiveDockable = timeline,
                }),
        };

        var rightDock = new ProportionalDock
        {
            Proportion = 0.25,
            Orientation = Orientation.Vertical,
            VisibleDockables = CreateList<IDockable>(
                new ToolDock
                {
                    Alignment = Alignment.Top,
                    VisibleDockables = CreateList<IDockable>(inspector),
                    ActiveDockable = inspector,
                },
                new ProportionalDockSplitter(),
                new ToolDock
                {
                    Alignment = Alignment.Bottom,
                    VisibleDockables = CreateList<IDockable>(effects, graphEditor),
                    ActiveDockable = effects,
                }),
        };

        var mainLayout = new ProportionalDock
        {
            Orientation = Orientation.Horizontal,
            VisibleDockables = CreateList<IDockable>(
                new ToolDock
                {
                    Alignment = Alignment.Left,
                    Proportion = 0.2,
                    VisibleDockables = CreateList<IDockable>(project),
                    ActiveDockable = project,
                },
                new ProportionalDockSplitter(),
                centerDock,
                new ProportionalDockSplitter(),
                rightDock),
        };

        var rootDock = CreateRootDock();
        rootDock.IsCollapsable = false;
        rootDock.VisibleDockables = CreateList<IDockable>(mainLayout);
        rootDock.ActiveDockable = mainLayout;
        return rootDock;
    }

    private static Tool CreateTool(string id, string title) => new()
    {
        Id = id,
        Title = title,
        Context = DockPanelRegistry.Resolve(id),
        CanClose = false,
    };
}
