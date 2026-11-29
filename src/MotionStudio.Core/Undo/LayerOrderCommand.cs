namespace MotionStudio.Core.Undo;

using MotionStudio.Core;

/// <summary>レイヤーの重ね順 (z-order) 変更を Undo 可能にするコマンド。</summary>
public sealed class MoveLayerCommand : IUndoCommand
{
    private readonly Composition _composition;
    private readonly string _layerId;
    private readonly int _oldIndex;
    private readonly int _newIndex;
    private readonly string _layerName;

    /// <summary>コンストラクタ。現在のインデックスを変更前スナップショットとして保持する。</summary>
    public MoveLayerCommand(Composition composition, string layerId, int newIndex)
    {
        _composition = composition ?? throw new ArgumentNullException(nameof(composition));
        _layerId = layerId ?? throw new ArgumentNullException(nameof(layerId));

        var layer = composition.GetLayer(layerId) ?? throw new KeyNotFoundException($"レイヤー '{layerId}' が見つかりません。");
        _layerName = layer.Name;
        _oldIndex = composition.Layers.IndexOf(layer);
        _newIndex = newIndex;
    }

    public string Name => _newIndex > _oldIndex ? $"レイヤーを前へ: {_layerName}" : $"レイヤーを後ろへ: {_layerName}";

    public void Execute() => _composition.MoveLayer(_layerId, _newIndex);

    public void Unexecute() => _composition.MoveLayer(_layerId, _oldIndex);
}
