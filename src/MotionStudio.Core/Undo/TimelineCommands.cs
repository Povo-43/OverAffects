namespace MotionStudio.Core.Undo;

using MotionStudio.Core.Layers;

/// <summary>
/// レイヤーの開始/終了時間を変更するコマンド (移動・トリム両方に使う)。
/// </summary>
public sealed class LayerTimeCommand : IUndoCommand
{
    private readonly Layer _layer;
    private readonly Time _oldStart;
    private readonly Time _oldEnd;
    private readonly Time _newStart;
    private readonly Time _newEnd;

    public string Name => "レイヤー時間を変更";

    public LayerTimeCommand(Layer layer, Time oldStart, Time oldEnd, Time newStart, Time newEnd)
    {
        _layer = layer ?? throw new ArgumentNullException(nameof(layer));
        _oldStart = oldStart;
        _oldEnd = oldEnd;
        _newStart = newStart;
        _newEnd = newEnd;
    }

    public void Execute()
    {
        _layer.StartTime = _newStart;
        _layer.EndTime = _newEnd;
    }

    public void Unexecute()
    {
        _layer.StartTime = _oldStart;
        _layer.EndTime = _oldEnd;
    }
}

/// <summary>レイヤーを複製して直後に挿入するコマンド。</summary>
public sealed class DuplicateLayerCommand : IUndoCommand
{
    private readonly Composition _composition;
    private readonly Layer _source;
    private readonly Layer _clone;
    private readonly int _insertIndex;

    public string Name => $"レイヤーを複製: {_source.Name}";
    public Layer Clone => _clone;

    public DuplicateLayerCommand(Composition composition, Layer source)
    {
        _composition = composition ?? throw new ArgumentNullException(nameof(composition));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _clone = LayerCloner.Clone(source, LayerCloner.NewId(), source.Name + " copy");
        _insertIndex = _composition.Layers.IndexOf(source) + 1;
    }

    public void Execute()
    {
        if (!_composition.Layers.Contains(_clone))
            _composition.Layers.Insert(Math.Clamp(_insertIndex, 0, _composition.Layers.Count), _clone);
    }

    public void Unexecute()
    {
        _composition.Layers.Remove(_clone);
    }
}

/// <summary>レイヤーを指定時刻で分割するコマンド。</summary>
public sealed class SplitLayerCommand : IUndoCommand
{
    private readonly Composition _composition;
    private readonly Layer _source;
    private readonly Layer _right;
    private readonly Time _splitTime;
    private readonly Time _originalEnd;
    private readonly int _insertIndex;

    public string Name => $"レイヤーを分割: {_source.Name}";
    public Layer Right => _right;

    public SplitLayerCommand(Composition composition, Layer source, Time splitTime)
    {
        _composition = composition ?? throw new ArgumentNullException(nameof(composition));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _splitTime = splitTime;
        _originalEnd = source.EndTime;
        _right = LayerCloner.Clone(source, LayerCloner.NewId(), source.Name);
        _insertIndex = _composition.Layers.IndexOf(source) + 1;
    }

    public void Execute()
    {
        _source.EndTime = _splitTime;
        _right.StartTime = _splitTime;
        _right.EndTime = _originalEnd;
        if (!_composition.Layers.Contains(_right))
            _composition.Layers.Insert(Math.Clamp(_insertIndex, 0, _composition.Layers.Count), _right);
    }

    public void Unexecute()
    {
        _composition.Layers.Remove(_right);
        _source.EndTime = _originalEnd;
    }
}
