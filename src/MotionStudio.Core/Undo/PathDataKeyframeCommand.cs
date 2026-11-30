namespace MotionStudio.Core.Undo;

using MotionStudio.Core.Layers;
using MotionStudio.Core.Paths;

/// <summary>シェイプレイヤーのパスデータ (SVG) キーフレーム操作を Undo 可能にするコマンド。</summary>
public sealed class PathDataKeyframeCommand : IUndoCommand
{
    private readonly ShapeLayer _layer;
    private readonly KeyframeChangeKind _kind;
    private readonly PathDataKeyframe _keyframe;
    private readonly string _name;

    private PathDataKeyframeCommand(ShapeLayer layer, KeyframeChangeKind kind, PathDataKeyframe keyframe, string name)
    {
        _layer = layer;
        _kind = kind;
        _keyframe = keyframe;
        _name = name;
    }

    /// <summary>キーを追加する (時刻順に挿入)。</summary>
    public static PathDataKeyframeCommand Add(ShapeLayer layer, PathDataKeyframe keyframe)
        => new(layer, KeyframeChangeKind.Add, keyframe, "パスキーフレームを追加");

    /// <summary>キーを削除する。</summary>
    public static PathDataKeyframeCommand Remove(ShapeLayer layer, PathDataKeyframe keyframe)
        => new(layer, KeyframeChangeKind.Remove, keyframe, "パスキーフレームを削除");

    public string Name => _name;

    public void Execute()
    {
        switch (_kind)
        {
            case KeyframeChangeKind.Add:
                InsertSorted(_layer, _keyframe);
                break;
            case KeyframeChangeKind.Remove:
                _layer.PathKeyframes.Remove(_keyframe);
                break;
        }
    }

    public void Unexecute()
    {
        switch (_kind)
        {
            case KeyframeChangeKind.Add:
                _layer.PathKeyframes.Remove(_keyframe);
                break;
            case KeyframeChangeKind.Remove:
                InsertSorted(_layer, _keyframe);
                break;
        }
    }

    private static void InsertSorted(ShapeLayer layer, PathDataKeyframe keyframe)
    {
        var index = layer.PathKeyframes.FindIndex(k => k.Time >= keyframe.Time);
        if (index < 0)
        {
            layer.PathKeyframes.Add(keyframe);
        }
        else
        {
            layer.PathKeyframes.Insert(index, keyframe);
        }
    }
}
