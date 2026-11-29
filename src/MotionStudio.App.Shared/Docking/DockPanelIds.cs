namespace MotionStudio.App.Docking;

/// <summary>ドッキングパネルの識別子。</summary>
public static class DockPanelIds
{
    public const string Project = "Panel.Project";
    public const string Viewer = "Panel.Viewer";
    public const string Timeline = "Panel.Timeline";
    public const string Inspector = "Panel.Inspector";
    public const string Effects = "Panel.Effects";
    public const string GraphEditor = "Panel.GraphEditor";

    public static readonly string[] All =
    {
        Project,
        Viewer,
        Timeline,
        Inspector,
        Effects,
        GraphEditor,
    };

    /// <summary>エディター管理下のパネル Id か。</summary>
    public static bool IsKnown(string? id)
        => !string.IsNullOrEmpty(id) && Array.IndexOf(All, id) >= 0;
}

/// <summary>
/// パネル Id と表示用 ViewModel の結び付け。MainViewModel が登録し、
/// Dock の ViewLocator とワークスペース復元時に参照される。
/// </summary>
public static class DockPanelRegistry
{
    private static readonly Dictionary<string, Func<object?>> Panels = new(StringComparer.Ordinal);

    public static void Register(string id, Func<object?> resolver)
        => Panels[id] = resolver;

    public static object? Resolve(string? id)
        => id is not null && Panels.TryGetValue(id, out var resolver) ? resolver() : null;
}
