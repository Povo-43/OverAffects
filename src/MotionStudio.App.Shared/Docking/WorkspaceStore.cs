namespace MotionStudio.App.Docking;

using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm.Controls;
using Dock.Serializer.SystemTextJson;

/// <summary>
/// ドッキングレイアウト (ワークスペース) の保存と読み込み。
/// パネルの ViewModel はシリアライズ対象外 (保存時に Context を一時解除し、
/// 読み込み後にパネル Id から再接続する)。
/// </summary>
public sealed class WorkspaceStore
{
    private readonly DockSerializer _serializer = new();
    private readonly Func<string, object?> _panelResolver;

    /// <summary>コンストラクタ。</summary>
    /// <param name="panelResolver">パネル Id → 表示用 ViewModel。</param>
    public WorkspaceStore(Func<string, object?> panelResolver)
    {
        _panelResolver = panelResolver;
    }

    /// <summary>レイアウトを JSON 文字列へ保存する。</summary>
    public string? SerializeLayout(IRootDock? root)
    {
        if (root == null) return null;

        // Context には表示用 ViewModel (シリアライズ不可) が入るため保存中だけ外す。
        var contexts = new List<(IDockable Dockable, object? Context)>();
        Walk(root, dockable =>
        {
            contexts.Add((dockable, dockable.Context));
            dockable.Context = null;
        });

        try
        {
            return _serializer.Serialize(root);
        }
        finally
        {
            foreach (var (dockable, context) in contexts)
            {
                dockable.Context = context;
            }
        }
    }

    /// <summary>JSON 文字列からレイアウトを読み込み、パネル ViewModel を再接続する。</summary>
    public IRootDock? DeserializeLayout(string json)
    {
        var root = _serializer.Deserialize<RootDock>(json);
        if (root == null) return null;

        Walk(root, dockable =>
        {
            if (DockPanelIds.IsKnown(dockable.Id))
            {
                dockable.Context = _panelResolver(dockable.Id);
            }
        });
        return root;
    }

    private static void Walk(IDockable dockable, Action<IDockable> visit)
    {
        visit(dockable);

        if (dockable is IDock dock)
        {
            if (dock.VisibleDockables is { } visible)
            {
                foreach (var child in visible)
                {
                    Walk(child, visit);
                }
            }
        }

        if (dockable is IRootDock rootDock)
        {
            foreach (var pinned in rootDock.LeftPinnedDockables ?? Enumerable.Empty<IDockable>())
            {
                Walk(pinned, visit);
            }
            foreach (var pinned in rootDock.RightPinnedDockables ?? Enumerable.Empty<IDockable>())
            {
                Walk(pinned, visit);
            }
            foreach (var pinned in rootDock.TopPinnedDockables ?? Enumerable.Empty<IDockable>())
            {
                Walk(pinned, visit);
            }
            foreach (var pinned in rootDock.BottomPinnedDockables ?? Enumerable.Empty<IDockable>())
            {
                Walk(pinned, visit);
            }

            if (rootDock.Windows is { } windows)
            {
                foreach (var window in windows)
                {
                    if (window.Layout is { } windowLayout)
                    {
                        Walk(windowLayout, visit);
                    }
                }
            }
        }
    }
}
